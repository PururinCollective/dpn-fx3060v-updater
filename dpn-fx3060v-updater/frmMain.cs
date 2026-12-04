// SPDX-License-Identifier: GPL-2.0-only

/*
 * DPN-FX3060V updater.
 * Main window: router address, login, firmware image and logs. Run the
 * flasher on a worker thread and report its progress.
 */

using System;
using System.Drawing;
using System.IO;
using System.Media;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace dpn_fx3060v_updater
{
    public partial class frmMain : Form, IFlashUi
    {
        const string PasswordHint = "Adm@";     // the field's default: derive from the MAC

        SoundPlayer sndUpload;
        volatile bool busy;

        public frmMain()
        {
            InitializeComponent();

            try
            {
                Icon = Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
            }
            catch
            {
                // Mono on Linux may not read the icon from the PE file.
            }
            FormBorderStyle = FormBorderStyle.Sizable;

            try
            {
                var s = Properties.Resources.SND_FW_UPLOAD;
                if (s != null)
                {
                    sndUpload = new SoundPlayer(s);
                    sndUpload.Load();
                }
            }
            catch
            {
                sndUpload = null;   // no sound device (ALSA) or bad resource: play nothing
            }
        }

        // --- UI events ----------------------------------------------------------

        private void btnFindFirmware_Click(object sender, EventArgs e)
        {
            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = "Select Firmware Image";
                dlg.Filter = "Firmware image (*.bin;*.tar)|*.bin;*.tar|All files (*.*)|*.*";
                dlg.CheckFileExists = true;
                if (File.Exists(txtFirmware.Text))
                    dlg.InitialDirectory = Path.GetDirectoryName(Path.GetFullPath(txtFirmware.Text));
                if (dlg.ShowDialog(this) == DialogResult.OK)
                    txtFirmware.Text = dlg.FileName;
            }
        }

        private async void btnFlashFirmware_Click(object sender, EventArgs e)
        {
            if (busy)
                return;

            var image = txtFirmware.Text.Trim();
            if (!File.Exists(image))
            {
                Error("Firmware image not found: " + (image.Length == 0 ? "(none)" : image));
                return;
            }
            var host = txtHostIP.Text.Trim();
            if (host.Length == 0)
            {
                Error("Enter the Host/IP Address of the router.");
                return;
            }
            int port;
            if (!int.TryParse(txtHostPort.Text.Trim(), out port) || port < 1 || port > 65535)
            {
                Error("Port must be a number in the range 1-65535.");
                return;
            }
            var user = txtUsername.Text.Trim();
            if (user.Length == 0)
            {
                Error("Enter the Username.");
                return;
            }
            var pw = txtPassword.Text;
            if (pw.Length == 0 || pw == PasswordHint)
                pw = null;  // derive Adm@XXXX from the router's MAC

            var opt = new FlashOptions
            {
                ImagePath = image,
                Host = host,
                Port = port,
                User = user,
                Password = pw,
            };

            SetBusy(true);
            if (txtLogs.TextLength > 0)
                AppendLog(new string('-', 60));
            try
            {
                await Task.Run(() => new Flasher(opt, this).Run());
            }
            catch (FlashException ex)
            {
                if (ex.Aborted)
                    Log(ex.Message);
                else
                    Log("error: " + ex.Message);
            }
            catch (Exception ex)
            {
                Log("error: " + ex.GetType().Name + ": " + ex.Message);
            }
            finally
            {
                SetBusy(false);
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (busy && e.CloseReason == CloseReason.UserClosing)
            {
                var r = MessageBox.Show(this,
                    "A firmware update is in progress. Closing now can leave the target bank incomplete." +
                    Environment.NewLine + "The running firmware is not changed." +
                    Environment.NewLine + Environment.NewLine + "Close anyway?",
                    Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
                if (r != DialogResult.Yes)
                {
                    e.Cancel = true;
                    return;
                }
            }
            base.OnFormClosing(e);
        }

        void SetBusy(bool on)
        {
            busy = on;
            foreach (Control c in new Control[] { txtHostIP, txtHostPort, txtUsername, txtPassword,
                                                  txtFirmware, btnFindFirmware, btnFlashFirmware })
                c.Enabled = !on;
            UseWaitCursor = on;
            txtLogs.UseWaitCursor = false;
        }

        void Error(string msg)
        {
            MessageBox.Show(this, msg, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        void AppendLog(string text)
        {
            text = Regex.Replace(text, "\r\n|\r|\n", Environment.NewLine);
            txtLogs.AppendText(text + Environment.NewLine);
            txtLogs.SelectionStart = txtLogs.TextLength;
            txtLogs.ScrollToCaret();
        }

        /// <summary>Run f on the UI thread and return its result.</summary>
        T OnUi<T>(Func<T> f)
        {
            if (!InvokeRequired)
                return f();
            return (T)Invoke(f);
        }

        void OnUiAsync(Action a)
        {
            if (IsDisposed || !IsHandleCreated)
                return;
            try
            {
                if (InvokeRequired)
                    BeginInvoke(a);
                else
                    a();
            }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
        }

        // --- IFlashUi -----------------------------------------------------------

        public void Log(string message)
        {
            Console.Error.WriteLine("[ssh-flash] " + message);
            OnUiAsync(() => AppendLog(message));
        }

        public string AskPassword(string prompt)
        {
            return OnUi(() => PasswordDialog.Ask(this, Text, prompt));
        }

        public bool Confirm(string question)
        {
            return OnUi(() => MessageBox.Show(this, question, Text, MessageBoxButtons.YesNo,
                                              MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes);
        }

        public void PasswordChanged(string password)
        {
            OnUiAsync(() => txtPassword.Text = password);
        }

        public void FirmwareWriteStarting()
        {
            OnUiAsync(() =>
            {
                if (sndUpload == null)
                    return;
                try { sndUpload.Play(); }
                catch { }
            });
        }
    }

    /// <summary>A small modal dialog that asks for a password.</summary>
    internal sealed class PasswordDialog : Form
    {
        readonly TextBox txt;

        PasswordDialog(string title, string prompt)
        {
            Text = title;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Tahoma", 8F);
            ClientSize = new Size(360, 110);

            var lbl = new Label { Text = prompt, Location = new Point(12, 12), Size = new Size(336, 20) };
            txt = new TextBox { Location = new Point(12, 36), Size = new Size(336, 22), UseSystemPasswordChar = true };
            var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Location = new Point(192, 72), Size = new Size(75, 24) };
            var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Location = new Point(273, 72), Size = new Size(75, 24) };
            Controls.AddRange(new Control[] { lbl, txt, ok, cancel });
            AcceptButton = ok;
            CancelButton = cancel;
        }

        public static string Ask(IWin32Window owner, string title, string prompt)
        {
            using (var d = new PasswordDialog(title, prompt))
                return d.ShowDialog(owner) == DialogResult.OK ? d.txt.Text : null;
        }
    }
}
