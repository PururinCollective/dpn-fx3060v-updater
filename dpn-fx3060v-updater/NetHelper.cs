// SPDX-License-Identifier: GPL-2.0-only

/*
 * DPN-FX3060V updater.
 * Network helpers: the router's MAC address from the ARP table, the local
 * address towards the router, the MD5 of the image and a one-file HTTP server
 * the router fetches the image from. Port of tools/ssh-flash.py.
 */

using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace dpn_fx3060v_updater
{
    internal static class NetHelper
    {
        public static bool IsWindows
        {
            get
            {
                var p = Environment.OSVersion.Platform;
                return p == PlatformID.Win32NT || p == PlatformID.Win32Windows;
            }
        }

        static readonly Regex MacRx =
            new Regex(@"([0-9a-fA-F]{1,2}(?:[:-][0-9a-fA-F]{1,2}){5})");

        /// <summary>Resolve host to an IPv4 address.</summary>
        public static IPAddress ResolveIPv4(string host)
        {
            IPAddress ip;
            if (IPAddress.TryParse(host, out ip))
                return ip;
            return Dns.GetHostAddresses(host)
                      .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork);
        }

        // --- MAC address --------------------------------------------------------

        [DllImport("iphlpapi.dll", ExactSpelling = true)]
        static extern int SendARP(uint destIp, uint srcIp, byte[] macAddr, ref uint macAddrLen);

        /// <summary>Return the MAC address of host ("aa:bb:cc:dd:ee:ff") or null.</summary>
        public static string ReadArpMac(string host)
        {
            IPAddress ip;
            try { ip = ResolveIPv4(host); }
            catch { return null; }
            if (ip == null)
                return null;

            if (IsWindows)
            {
                // SendARP resolves the address and fills the ARP table itself.
                try
                {
                    var mac = new byte[6];
                    uint len = (uint)mac.Length;
                    uint dest = BitConverter.ToUInt32(ip.GetAddressBytes(), 0);
                    if (SendARP(dest, 0, mac, ref len) == 0 && len == 6)
                        return string.Join(":", mac.Select(b => b.ToString("x2")));
                }
                catch { }
                return FromCommands(ip, new[] { new[] { "arp", "-a", ip.ToString() } });
            }

            // Populate the ARP table with one reachability probe first.
            Probe(ip);

            string found = FromProcNetArp(ip);
            if (found != null)
                return found;
            return FromCommands(ip, new[] {
                new[] { "ip", "neigh", "show", ip.ToString() },
                new[] { "arp", "-an", ip.ToString() },
                new[] { "arp", "-a" },
            });
        }

        static void Probe(IPAddress ip)
        {
            try
            {
                using (var ping = new Ping())
                    ping.Send(ip, 1000);
            }
            catch { }
            try
            {
                using (var tcp = new TcpClient())
                {
                    var ar = tcp.BeginConnect(ip, 80, null, null);
                    ar.AsyncWaitHandle.WaitOne(1500);
                }
            }
            catch { }
        }

        static string FromProcNetArp(IPAddress ip)
        {
            const string path = "/proc/net/arp";
            try
            {
                if (!File.Exists(path))
                    return null;
                foreach (var line in File.ReadAllLines(path).Skip(1))
                {
                    var f = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (f.Length < 4 || f[0] != ip.ToString())
                        continue;
                    if (f[2] == "0x0" || f[3] == "00:00:00:00:00:00")
                        continue;
                    return f[3];
                }
            }
            catch { }
            return null;
        }

        static string FromCommands(IPAddress ip, string[][] commands)
        {
            var hostToken = new Regex(@"(^|[ (])" + Regex.Escape(ip.ToString()) + @"([ )]|$)");
            foreach (var cmd in commands)
            {
                string output;
                try { output = RunCapture(cmd[0], string.Join(" ", cmd.Skip(1)), 5000); }
                catch { continue; }
                if (output == null)
                    continue;
                foreach (var raw in output.Split('\n'))
                {
                    var line = raw.TrimEnd('\r');
                    if (!hostToken.IsMatch(line))
                        continue;
                    var m = MacRx.Match(line);
                    if (m.Success)
                        return NormaliseMac(m.Groups[1].Value);
                }
            }
            return null;
        }

        static string NormaliseMac(string mac)
        {
            return string.Join(":", mac.Split(':', '-').Select(p => p.PadLeft(2, '0').ToLowerInvariant()));
        }

        static string RunCapture(string file, string args, int timeoutMs)
        {
            var psi = new ProcessStartInfo(file, args)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            using (var p = Process.Start(psi))
            {
                var task = p.StandardOutput.ReadToEndAsync();
                if (!p.WaitForExit(timeoutMs))
                {
                    try { p.Kill(); } catch { }
                    return null;
                }
                return task.Result;
            }
        }

        /// <summary>The stock default password Adm@XXXX from the router's MAC.</summary>
        public static string DefaultPasswordFromMac(string mac)
        {
            var hexed = Regex.Replace(mac, "[^0-9a-fA-F]", "").ToUpperInvariant();
            return "Adm@" + hexed.Substring(Math.Max(0, hexed.Length - 4));
        }

        // --- local address and MD5 ---------------------------------------------

        /// <summary>The local address the system uses to reach host.</summary>
        public static IPAddress LanIpTowards(IPAddress host)
        {
            using (var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
            {
                s.Connect(new IPEndPoint(host, 9));
                return ((IPEndPoint)s.LocalEndPoint).Address;
            }
        }

        public static string Md5File(string path)
        {
            using (var md5 = MD5.Create())
            using (var f = File.OpenRead(path))
            {
                var hash = md5.ComputeHash(f);
                var sb = new StringBuilder(32);
                foreach (var b in hash)
                    sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }
    }

    /// <summary>
    /// A minimal HTTP/1.0 server that answers every GET or HEAD with one file.
    /// Built on TcpListener: HttpListener needs a URL reservation on Windows to
    /// bind a LAN address without administrator rights.
    /// </summary>
    internal sealed class ImageServer : IDisposable
    {
        readonly TcpListener listener;
        readonly string path;
        readonly Thread thread;
        volatile bool stopping;

        public int Port { get; private set; }

        /// <summary>Raised after a GET finished; argument: bytes sent.</summary>
        public event Action<long> Served;

        public ImageServer(string path, IPAddress bind)
        {
            this.path = path;
            listener = new TcpListener(bind, 0);
            listener.Start();
            Port = ((IPEndPoint)listener.LocalEndpoint).Port;
            thread = new Thread(AcceptLoop) { IsBackground = true, Name = "image-http" };
            thread.Start();
        }

        void AcceptLoop()
        {
            while (!stopping)
            {
                TcpClient client;
                try { client = listener.AcceptTcpClient(); }
                catch { break; }
                ThreadPool.QueueUserWorkItem(_ => Handle(client));
            }
        }

        void Handle(TcpClient client)
        {
            try
            {
                using (client)
                using (var ns = client.GetStream())
                {
                    client.ReceiveTimeout = 15000;
                    client.SendTimeout = 60000;

                    // Read the request head (up to the blank line).
                    var head = new StringBuilder();
                    var one = new byte[1];
                    while (head.Length < 16384)
                    {
                        int n = ns.Read(one, 0, 1);
                        if (n <= 0)
                            break;
                        head.Append((char)one[0]);
                        if (head.Length >= 4 && head.ToString(head.Length - 4, 4) == "\r\n\r\n")
                            break;
                        if (head.Length >= 2 && head.ToString(head.Length - 2, 2) == "\n\n")
                            break;
                    }
                    var requestLine = head.ToString().Split('\n')[0].Trim();
                    var method = requestLine.Split(' ')[0].ToUpperInvariant();

                    if (method != "GET" && method != "HEAD")
                    {
                        WriteAscii(ns, "HTTP/1.0 405 Method Not Allowed\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                        return;
                    }

                    using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                    {
                        WriteAscii(ns, "HTTP/1.0 200 OK\r\n" +
                                       "Content-Type: application/octet-stream\r\n" +
                                       "Content-Length: " + f.Length + "\r\n" +
                                       "Connection: close\r\n\r\n");
                        if (method == "HEAD")
                            return;
                        var buf = new byte[64 * 1024];
                        long total = 0;
                        int read;
                        while ((read = f.Read(buf, 0, buf.Length)) > 0)
                        {
                            ns.Write(buf, 0, read);
                            total += read;
                        }
                        ns.Flush();
                        var h = Served;
                        if (h != null)
                            h(total);
                    }
                }
            }
            catch
            {
                // The router dropped the connection; curl reports it.
            }
        }

        static void WriteAscii(Stream s, string text)
        {
            var b = Encoding.ASCII.GetBytes(text);
            s.Write(b, 0, b.Length);
        }

        public void Dispose()
        {
            stopping = true;
            try { listener.Stop(); } catch { }
        }
    }
}
