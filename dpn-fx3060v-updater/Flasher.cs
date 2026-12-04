// SPDX-License-Identifier: GPL-2.0-only

/*
 * DPN-FX3060V updater.
 * Install a DPN-FX3060V factory image over SSH from the stock shell.
 * Port of tools/ssh-flash.py.
 *
 * The stock firmware V2.0.6 and later verifies an RSA-2048 signature on the
 * image uploaded through the web GUI. The stock shell does not run that check.
 * This logs in over SSH, has the router fetch the image over HTTP, runs the
 * same "fwu.sh <bank> <image>" that the web upgrade runs, sets the trial boot
 * and reboots. The image always goes to the inactive bank; the running
 * firmware is never overwritten.
 */

using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace dpn_fx3060v_updater
{
    internal sealed class FlashOptions
    {
        public string ImagePath { get; set; }
        public string Host { get; set; }
        public int Port { get; set; }
        public string User { get; set; }
        public string Password { get; set; }    // null: derive Adm@XXXX from the MAC
        public int? Bank { get; set; }          // null: the inactive bank
        public bool NoWebEnable { get; set; }   // do not enable SSH through the web GUI
        public bool SshWan { get; set; }        // web GUI: also open SSH on the WAN
        public string WebUser { get; set; }     // web GUI login user; null: User
        public string WebPassword { get; set; } // web GUI login password; null: the SSH password

        public FlashOptions()
        {
            Host = "192.168.0.1";
            Port = 22;
            User = "tmadmin";
        }
    }

    /// <summary>The callbacks the flasher uses to talk to the user.</summary>
    internal interface IFlashUi
    {
        void Log(string message);
        /// <summary>Ask for a password; null when the user cancels.</summary>
        string AskPassword(string prompt);
        bool Confirm(string question);
        /// <summary>The password in use changed (derived or typed).</summary>
        void PasswordChanged(string password);
        /// <summary>The firmware is about to be written into the device.</summary>
        void FirmwareWriteStarting();
    }

    internal sealed class FlashException : Exception
    {
        public bool Aborted { get; private set; }
        public FlashException(string message, bool aborted = false) : base(message) { Aborted = aborted; }
    }

    internal sealed class Flasher
    {
        const string RemoteImage = "/tmp/img.tar";

        readonly FlashOptions opt;
        readonly IFlashUi ui;

        public Flasher(FlashOptions options, IFlashUi ui)
        {
            opt = options;
            this.ui = ui;
        }

        void Info(string msg) { ui.Log(msg); }

        static FlashException Die(string msg) { return new FlashException(msg); }

        string AskPassword()
        {
            var pw = ui.AskPassword("Password for " + opt.User + "@" + opt.Host + ":");
            if (pw == null)
                throw new FlashException("aborted by the user", true);
            ui.PasswordChanged(pw);
            return pw;
        }

        string DefaultPassword()
        {
            var mac = NetHelper.ReadArpMac(opt.Host);
            if (mac == null)
                throw Die("could not read the router's MAC address from the ARP table." + Environment.NewLine +
                          "  Reach the router first (open http://" + opt.Host + "/), or enter the password.");
            var pw = NetHelper.DefaultPasswordFromMac(mac);
            Info("router MAC " + mac + " -> default password " + pw);
            ui.PasswordChanged(pw);
            return pw;
        }

        /// <summary>
        /// Open and authenticate an SSH session to the stock dropbear.
        ///
        /// The stock dropbear offers only legacy algorithms (an ssh-rsa/SHA-1
        /// host key, SHA-1 key exchange, CBC ciphers). SSH.NET 2020.0.2 keeps
        /// them in its default sets (ssh-rsa, diffie-hellman-group14-sha1,
        /// diffie-hellman-group1-sha1, diffie-hellman-group-exchange-sha1,
        /// aes128-cbc, aes256-cbc, 3des-cbc, hmac-sha1), so no change to the
        /// ConnectionInfo is needed. A later SSH.NET that drops them cannot
        /// negotiate with the router: keep this version.
        /// </summary>
        SshClient Connect(string password)
        {
            var pwAuth = new PasswordAuthenticationMethod(opt.User, password);
            var kbdAuth = new KeyboardInteractiveAuthenticationMethod(opt.User);
            kbdAuth.AuthenticationPrompt += (s, e) =>
            {
                foreach (var p in e.Prompts)
                    p.Response = password;
            };
            var ci = new ConnectionInfo(opt.Host, opt.Port, opt.User, pwAuth, kbdAuth)
            {
                Timeout = TimeSpan.FromSeconds(15),
            };
            var client = new SshClient(ci);
            try
            {
                client.Connect();
                return client;
            }
            catch
            {
                client.Dispose();
                throw;
            }
        }

        /// <summary>
        /// Connection-level failures (SSH is off / unreachable): these trigger
        /// the web GUI enable. A protocol or handshake failure
        /// (SshConnectionException, other SshException) means SSH is answering
        /// but could not be negotiated: the web GUI would not help, so it is
        /// reported instead.
        /// </summary>
        static bool IsConnectError(Exception e)
        {
            return e is SocketException || e is SshOperationTimeoutException
                || e is IOException || e is TimeoutException;
        }

        public void Run()
        {
            if (!File.Exists(opt.ImagePath))
                throw Die("image not found: " + opt.ImagePath);

            var size = new FileInfo(opt.ImagePath).Length;
            var localMd5 = NetHelper.Md5File(opt.ImagePath);
            Info("image: " + opt.ImagePath + " (" + size + " bytes, md5 " + localMd5 + ")");

            // --- authentication --------------------------------------------------
            string password;
            bool asked;
            if (opt.Password != null)
            {
                password = opt.Password;
                asked = true;
            }
            else
            {
                password = DefaultPassword();
                asked = false;
            }

            // Web GUI credentials for the SSH-enable step. The web GUI account
            // can differ from the SSH account, so they are tracked separately;
            // they default to the SSH user and password.
            string webUser = string.IsNullOrEmpty(opt.WebUser) ? opt.User : opt.WebUser;
            string webPassword = opt.WebPassword ?? password;

            SshClient client = null;
            bool webEnabled = false;    // SSH was turned on through the web GUI
            int retriesLeft = 0;        // reconnect attempts left after enabling SSH
            while (client == null)
            {
                try
                {
                    Info("connecting to " + opt.User + "@" + opt.Host);
                    client = Connect(password);
                }
                catch (SshAuthenticationException)
                {
                    if (!asked)
                        Info("the \"" + opt.User + "\" login failed: the stock password has been changed.");
                    password = AskPassword();
                    asked = true;
                }
                catch (Exception e) when (IsConnectError(e))
                {
                    // SSH did not answer: the service is probably off. Enable it
                    // through the stock web GUI (same credentials), then retry.
                    if (webEnabled)
                    {
                        if (retriesLeft > 0)
                        {
                            retriesLeft--;
                            Thread.Sleep(3000);
                            continue;
                        }
                        throw Die("SSH still does not answer on " + opt.Host + ":" + opt.Port +
                                  " after the web GUI enabled it (" + e.Message + ").");
                    }
                    if (opt.NoWebEnable)
                        throw Die("could not reach SSH on " + opt.Host + ":" + opt.Port + " (" + e.Message + ")." + Environment.NewLine +
                                  "  Enable it on the stock GUI: Advance -> Remote Access -> Secure Shell(SSH)," + Environment.NewLine +
                                  "  tick the LAN box for IPv4 and IPv6, Apply Changes; then try again.");
                    Info("SSH did not answer on " + opt.Host + ":" + opt.Port + "; enabling it through the stock web GUI as " + webUser + ".");
                    var result = RouterWeb.EnableSsh(opt.Host, webUser, webPassword, opt.SshWan, Info);
                    if (result == "locked")
                        throw Die("the web GUI login is locked after three bad attempts." + Environment.NewLine +
                                  "  Wait one minute, then try again with the correct web GUI password.");
                    if (result == "auth")
                    {
                        Info("the web GUI rejected \"" + webUser + "\" (wrong password, or the web GUI account differs from SSH).");
                        webPassword = ui.AskPassword("Web GUI password for " + webUser + "@" + opt.Host + ":");
                        if (webPassword == null)
                            throw new FlashException("aborted by the user", true);
                        continue;   // retry the web GUI with the new password
                    }
                    if (result != "ok")
                        throw Die("could not enable SSH through the web GUI (" + result + ")." + Environment.NewLine +
                                  "  Enable it by hand: Advance -> Remote Access -> Secure Shell(SSH)," + Environment.NewLine +
                                  "  tick the LAN box for IPv4 and IPv6, Apply Changes.");
                    webEnabled = true;
                    retriesLeft = 4;
                    Info("SSH enabled through the web GUI; waiting for the service.");
                    Thread.Sleep(4000);
                }
                catch (SshException e)
                {
                    throw Die("SSH is answering on " + opt.Host + ":" + opt.Port + " but the handshake failed: " + e.Message + Environment.NewLine +
                              "  The stock dropbear uses legacy algorithms (ssh-rsa, SHA-1 key exchange, CBC ciphers);" + Environment.NewLine +
                              "  this is most likely an SSH library version mismatch.");
                }
            }

            try
            {
                Info("logged in");
                RunSession(client, localMd5);
            }
            finally
            {
                CloseQuietly(client);
            }
        }

        /// <summary>
        /// Disconnect and dispose the client without blocking the caller for
        /// long: after "reboot" the router drops the link without a goodbye.
        /// </summary>
        static void CloseQuietly(SshClient client)
        {
            var t = new Thread(() =>
            {
                try { client.Disconnect(); } catch { }
                try { client.Dispose(); } catch { }
            }) { IsBackground = true };
            t.Start();
            t.Join(5000);
        }

        void RunSession(SshClient client, string localMd5)
        {
            // --- enter the stock shell ----------------------------------------------
            var shell = new StockShell(client);
            if (!shell.EnterShell())
                throw Die("could not reach a shell from the D-Link CLI (sent \"sh\").");
            Info("stock shell ready");

            // --- target bank ---------------------------------------------------------
            var cmdline = shell.Run("cat /proc/cmdline").Output;
            int? running = null;
            if (cmdline.Contains("root=31:8"))
                running = 0;
            else if (cmdline.Contains("root=31:11"))
                running = 1;

            int bank;
            if (opt.Bank.HasValue)
                bank = opt.Bank.Value;
            else if (running.HasValue)
                bank = 1 - running.Value;
            else
                throw Die("could not read the running bank from /proc/cmdline.");
            if (running.HasValue && bank == running.Value)
                throw Die("bank " + bank + " is the running bank; refusing to overwrite it.");
            string runningText = running.HasValue ? running.Value.ToString() : "?";
            Info("running bank: " + runningText + ", target bank: " + bank);

            if (!ui.Confirm("Write " + Path.GetFileName(opt.ImagePath) + " to bank " + bank + " and reboot?"))
                throw new FlashException("aborted by the user", true);

            // --- copy the image over HTTP -------------------------------------------
            var hostIp = NetHelper.ResolveIPv4(opt.Host);
            if (hostIp == null)
                throw Die("could not resolve " + opt.Host + " to an IPv4 address.");
            var bindIp = NetHelper.LanIpTowards(hostIp);
            using (var httpd = new ImageServer(opt.ImagePath, bindIp))
            {
                httpd.Served += bytes => Info("router fetched " + bytes + " bytes");
                var url = "http://" + bindIp + ":" + httpd.Port + "/" + Uri.EscapeDataString(Path.GetFileName(opt.ImagePath));
                Info("serving the image at " + url);
                shell.Run("rm -f " + RemoteImage);
                var r = shell.Run("curl -s -o " + RemoteImage + " '" + url + "' && echo done", 600);
                if (r.ExitCode != 0 || !r.Output.Contains("done"))
                    throw Die("the router could not fetch the image (curl rc=" + r.ExitCode + ")." + Environment.NewLine +
                              "  Check that the router reaches " + bindIp + " (PC firewall)." + Environment.NewLine + r.Output);
            }

            var md5Out = shell.Run("md5sum " + RemoteImage).Output;
            var remoteMd5 = md5Out.Length > 0 ? md5Out.Split(new[] { ' ', '\t', '\n' }, StringSplitOptions.RemoveEmptyEntries)[0] : "";
            if (!string.Equals(remoteMd5, localMd5, StringComparison.OrdinalIgnoreCase))
                throw Die("md5 mismatch after copy (local " + localMd5 + ", router " + remoteMd5 + ")");
            Info("image copied and verified on the router (md5 " + remoteMd5 + ")");

            // --- run the stock installer --------------------------------------------
            // The stock fwu.sh checks each image against md5.txt, which it reads
            // from its working directory with "grep ... md5.txt"; it extracts
            // the large members (dtb, kimage, rootfs) itself from the image
            // path. Extract fwu.sh and md5.txt into the working directory
            // first. md5.txt is optional: an image that does not ship one (the
            // NijikaWrt factory image) still runs.
            Info("running fwu.sh for bank " + bank);
            ui.FirmwareWriteStarting();
            var fwu = shell.Run("cd /tmp && tar xf " + RemoteImage + " fwu.sh && { tar xf " + RemoteImage +
                                " md5.txt 2>/dev/null || true; } && sh fwu.sh " + bank + " " + RemoteImage, 600);
            if (fwu.Output.Length > 0)
                Info(fwu.Output);
            if (fwu.ExitCode != 0 || !fwu.Output.Contains("Successfully updated image " + bank))
                throw Die("the installer did not finish (rc=" + fwu.ExitCode + "). Nothing was committed." + Environment.NewLine +
                          "  The running firmware is untouched; see the output above.");
            Info("bank " + bank + " written");

            // --- trial boot and commit ----------------------------------------------
            // U-Boot boots the new bank once with its watchdog; the stock
            // fw_loaded.sh commits it on a good boot because sw_updater is not
            // empty (not OMCI).
            Info("setting the trial boot for bank " + bank);
            shell.Run("nv setenv sw_tryactive " + bank);
            shell.Run("nv setenv sw_updater ssh");
            var tryNow = shell.Run("nv getenv sw_tryactive").Output;
            Info(tryNow.Length > 0 ? tryNow : "sw_tryactive set");

            Info("rebooting into bank " + bank);
            shell.SendRaw("reboot\n");
            Thread.Sleep(2000);
            Info("done. The router reboots into bank " + bank + ". On a good boot it keeps the new firmware; " +
                 "otherwise it returns to bank " + runningText + ".");
        }
    }

    /// <summary>Drive the stock D-Link CLI: enter the shell and run commands.</summary>
    internal sealed class StockShell
    {
        const string Mark = "__NIJIKA_RC_";             // command-result sentinel
        const string ShellProbe = "__NIJIKA_SHELL_OK__";

        static readonly Encoding Latin1 = Encoding.GetEncoding(28591);

        readonly ShellStream chan;
        readonly int defaultTimeout;
        readonly StringBuilder buf = new StringBuilder();
        readonly byte[] rx = new byte[65536];

        public struct Result
        {
            public string Output;
            public int ExitCode;
        }

        public StockShell(SshClient client, int timeoutSec = 30)
        {
            defaultTimeout = timeoutSec;
            chan = client.CreateShellStream("vt100", 200, 50, 0, 0, 65536);
            Thread.Sleep(1000);
            Drain(2.0);
        }

        /// <summary>Move what has arrived into buf. Return false when nothing came.</summary>
        bool Pump()
        {
            if (!chan.DataAvailable)
                return false;
            int n = chan.Read(rx, 0, rx.Length);
            if (n <= 0)
                return false;
            buf.Append(Latin1.GetString(rx, 0, n));
            return true;
        }

        void Drain(double seconds)
        {
            var end = DateTime.UtcNow.AddSeconds(seconds);
            while (DateTime.UtcNow < end)
                if (!Pump())
                    Thread.Sleep(50);
        }

        Match ReadUntil(string pattern, double timeoutSec)
        {
            var re = new Regex(pattern);
            var end = DateTime.UtcNow.AddSeconds(timeoutSec);
            while (true)
            {
                var m = re.Match(buf.ToString());
                if (m.Success)
                    return m;
                if (DateTime.UtcNow >= end)
                    return null;
                if (!Pump())
                    Thread.Sleep(50);
            }
        }

        void Send(string text)
        {
            var b = Latin1.GetBytes(text);
            chan.Write(b, 0, b.Length);
            chan.Flush();
        }

        /// <summary>Leave the D-Link CLI prompt for a shell. Return true on success.</summary>
        public bool EnterShell()
        {
            buf.Clear();
            Send("sh\n");
            Thread.Sleep(500);
            Send("echo " + ShellProbe + "\n");
            return ReadUntil(@"\n" + ShellProbe + @"\s*\r?\n", 10) != null;
        }

        /// <summary>Run cmd in the shell. Return the output and the exit code.</summary>
        public Result Run(string cmd, int timeoutSec = 0)
        {
            if (timeoutSec <= 0)
                timeoutSec = defaultTimeout;
            var tag = Mark + (DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond % 1000000) + "_";
            buf.Clear();
            // The real result line carries the expanded status; the echoed
            // command line carries the literal "$?", so the digit match is
            // unambiguous.
            Send(cmd + "; echo " + tag + "$?_\n");
            var m = ReadUntil(Regex.Escape(tag) + @"(\d+)_", timeoutSec);
            if (m == null)
                throw new FlashException("timeout waiting for: " + cmd);
            int rc = int.Parse(m.Groups[1].Value);
            var output = buf.ToString(0, m.Index);
            // Drop the echoed command line (first line of the captured text).
            var lines = Regex.Split(output, "\r\n|\r|\n");
            int start = 0;
            var head = cmd.Substring(0, Math.Min(20, cmd.Length));
            if (lines.Length > 0 && lines[0].Contains(head))
                start = 1;
            var text = string.Join("\n", lines, start, lines.Length - start).Trim();
            return new Result { Output = text, ExitCode = rc };
        }

        public void SendRaw(string text)
        {
            Send(text);
        }
    }
}
