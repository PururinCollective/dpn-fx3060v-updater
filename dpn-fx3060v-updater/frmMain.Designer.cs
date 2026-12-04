namespace dpn_fx3060v_updater
{
    partial class frmMain
    {
        /// <summary>
        /// Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>
        /// Clean up any resources being used.
        /// </summary>
        /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        /// <summary>
        /// Required method for Designer support - do not modify
        /// the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            this.lblFirmware = new System.Windows.Forms.Label();
            this.txtFirmware = new System.Windows.Forms.TextBox();
            this.btnFindFirmware = new System.Windows.Forms.Button();
            this.lblHostIP = new System.Windows.Forms.Label();
            this.txtHostIP = new System.Windows.Forms.TextBox();
            this.lblHostPort = new System.Windows.Forms.Label();
            this.txtHostPort = new System.Windows.Forms.TextBox();
            this.lblUsername = new System.Windows.Forms.Label();
            this.txtUsername = new System.Windows.Forms.TextBox();
            this.txtPassword = new System.Windows.Forms.TextBox();
            this.lblLogs = new System.Windows.Forms.Label();
            this.txtLogs = new System.Windows.Forms.TextBox();
            this.btnFlashFirmware = new System.Windows.Forms.Button();
            this.lblAbout = new System.Windows.Forms.Label();
            this.lblPassword = new System.Windows.Forms.Label();
            this.panel1 = new System.Windows.Forms.Panel();
            this.SuspendLayout();
            // 
            // lblFirmware
            // 
            this.lblFirmware.Location = new System.Drawing.Point(312, 63);
            this.lblFirmware.Name = "lblFirmware";
            this.lblFirmware.Size = new System.Drawing.Size(495, 24);
            this.lblFirmware.TabIndex = 8;
            this.lblFirmware.Text = "Firmware Image:";
            this.lblFirmware.TextAlign = System.Drawing.ContentAlignment.BottomLeft;
            // 
            // txtFirmware
            // 
            this.txtFirmware.Font = new System.Drawing.Font("Tahoma", 10F);
            this.txtFirmware.Location = new System.Drawing.Point(312, 90);
            this.txtFirmware.Name = "txtFirmware";
            this.txtFirmware.Size = new System.Drawing.Size(495, 24);
            this.txtFirmware.TabIndex = 9;
            // 
            // btnFindFirmware
            // 
            this.btnFindFirmware.Location = new System.Drawing.Point(813, 90);
            this.btnFindFirmware.Name = "btnFindFirmware";
            this.btnFindFirmware.Size = new System.Drawing.Size(75, 24);
            this.btnFindFirmware.TabIndex = 10;
            this.btnFindFirmware.Text = "&Browse";
            this.btnFindFirmware.UseVisualStyleBackColor = true;
            this.btnFindFirmware.Click += new System.EventHandler(this.btnFindFirmware_Click);
            // 
            // lblHostIP
            // 
            this.lblHostIP.Location = new System.Drawing.Point(312, 9);
            this.lblHostIP.Name = "lblHostIP";
            this.lblHostIP.Size = new System.Drawing.Size(200, 24);
            this.lblHostIP.TabIndex = 0;
            this.lblHostIP.Text = "Host/IP Address:";
            this.lblHostIP.TextAlign = System.Drawing.ContentAlignment.BottomLeft;
            // 
            // txtHostIP
            // 
            this.txtHostIP.Font = new System.Drawing.Font("Tahoma", 10F);
            this.txtHostIP.Location = new System.Drawing.Point(312, 36);
            this.txtHostIP.Name = "txtHostIP";
            this.txtHostIP.Size = new System.Drawing.Size(200, 24);
            this.txtHostIP.TabIndex = 1;
            this.txtHostIP.Text = "192.168.0.1";
            // 
            // lblHostPort
            // 
            this.lblHostPort.Location = new System.Drawing.Point(518, 9);
            this.lblHostPort.Name = "lblHostPort";
            this.lblHostPort.Size = new System.Drawing.Size(58, 24);
            this.lblHostPort.TabIndex = 2;
            this.lblHostPort.Text = "Port:";
            this.lblHostPort.TextAlign = System.Drawing.ContentAlignment.BottomLeft;
            // 
            // txtHostPort
            // 
            this.txtHostPort.Font = new System.Drawing.Font("Tahoma", 10F);
            this.txtHostPort.Location = new System.Drawing.Point(518, 36);
            this.txtHostPort.Name = "txtHostPort";
            this.txtHostPort.Size = new System.Drawing.Size(58, 24);
            this.txtHostPort.TabIndex = 3;
            this.txtHostPort.Text = "22";
            // 
            // lblUsername
            // 
            this.lblUsername.Location = new System.Drawing.Point(582, 9);
            this.lblUsername.Name = "lblUsername";
            this.lblUsername.Size = new System.Drawing.Size(150, 24);
            this.lblUsername.TabIndex = 4;
            this.lblUsername.Text = "Username:";
            this.lblUsername.TextAlign = System.Drawing.ContentAlignment.BottomLeft;
            // 
            // txtUsername
            // 
            this.txtUsername.Font = new System.Drawing.Font("Tahoma", 10F);
            this.txtUsername.Location = new System.Drawing.Point(582, 36);
            this.txtUsername.Name = "txtUsername";
            this.txtUsername.Size = new System.Drawing.Size(150, 24);
            this.txtUsername.TabIndex = 5;
            this.txtUsername.Text = "tmadmin";
            // 
            // txtPassword
            // 
            this.txtPassword.Font = new System.Drawing.Font("Tahoma", 10F);
            this.txtPassword.Location = new System.Drawing.Point(738, 36);
            this.txtPassword.Name = "txtPassword";
            this.txtPassword.Size = new System.Drawing.Size(150, 24);
            this.txtPassword.TabIndex = 7;
            this.txtPassword.Text = "Adm@";
            // 
            // lblLogs
            // 
            this.lblLogs.Location = new System.Drawing.Point(312, 117);
            this.lblLogs.Name = "lblLogs";
            this.lblLogs.Size = new System.Drawing.Size(576, 24);
            this.lblLogs.TabIndex = 11;
            this.lblLogs.Text = "Logs:";
            this.lblLogs.TextAlign = System.Drawing.ContentAlignment.BottomLeft;
            // 
            // txtLogs
            // 
            this.txtLogs.Font = new System.Drawing.Font("Consolas", 10F);
            this.txtLogs.Location = new System.Drawing.Point(312, 144);
            this.txtLogs.Multiline = true;
            this.txtLogs.Name = "txtLogs";
            this.txtLogs.ReadOnly = true;
            this.txtLogs.ScrollBars = System.Windows.Forms.ScrollBars.Both;
            this.txtLogs.WordWrap = false;
            this.txtLogs.Size = new System.Drawing.Size(576, 414);
            this.txtLogs.TabIndex = 12;
            // 
            // btnFlashFirmware
            // 
            this.btnFlashFirmware.Location = new System.Drawing.Point(813, 564);
            this.btnFlashFirmware.Name = "btnFlashFirmware";
            this.btnFlashFirmware.Size = new System.Drawing.Size(75, 24);
            this.btnFlashFirmware.TabIndex = 14;
            this.btnFlashFirmware.Text = "&FLASH!";
            this.btnFlashFirmware.UseVisualStyleBackColor = true;
            this.btnFlashFirmware.Click += new System.EventHandler(this.btnFlashFirmware_Click);
            // 
            // lblAbout
            // 
            this.lblAbout.Enabled = false;
            this.lblAbout.Location = new System.Drawing.Point(312, 564);
            this.lblAbout.Name = "lblAbout";
            this.lblAbout.Size = new System.Drawing.Size(495, 24);
            this.lblAbout.TabIndex = 13;
            this.lblAbout.Text = "RTL960x NIJIKA ARM Updater - by Anime4000/Pururin Collective";
            this.lblAbout.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // lblPassword
            // 
            this.lblPassword.Location = new System.Drawing.Point(738, 9);
            this.lblPassword.Name = "lblPassword";
            this.lblPassword.Size = new System.Drawing.Size(150, 24);
            this.lblPassword.TabIndex = 6;
            this.lblPassword.Text = "Password:";
            this.lblPassword.TextAlign = System.Drawing.ContentAlignment.BottomLeft;
            // 
            // panel1
            // 
            this.panel1.BackColor = System.Drawing.Color.Black;
            this.panel1.BackgroundImage = global::dpn_fx3060v_updater.Properties.Resources.nijika;
            this.panel1.BackgroundImageLayout = System.Windows.Forms.ImageLayout.Stretch;
            this.panel1.Location = new System.Drawing.Point(0, 0);
            this.panel1.Name = "panel1";
            this.panel1.Size = new System.Drawing.Size(305, 600);
            this.panel1.TabIndex = 15;
            // 
            // frmMain
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(96F, 96F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi;
            this.ClientSize = new System.Drawing.Size(900, 600);
            this.Controls.Add(this.panel1);
            this.Controls.Add(this.lblPassword);
            this.Controls.Add(this.lblAbout);
            this.Controls.Add(this.btnFlashFirmware);
            this.Controls.Add(this.txtLogs);
            this.Controls.Add(this.lblLogs);
            this.Controls.Add(this.txtPassword);
            this.Controls.Add(this.txtUsername);
            this.Controls.Add(this.lblUsername);
            this.Controls.Add(this.txtHostPort);
            this.Controls.Add(this.lblHostPort);
            this.Controls.Add(this.txtHostIP);
            this.Controls.Add(this.lblHostIP);
            this.Controls.Add(this.btnFindFirmware);
            this.Controls.Add(this.txtFirmware);
            this.Controls.Add(this.lblFirmware);
            this.Font = new System.Drawing.Font("Tahoma", 8F);
            this.FormBorderStyle = System.Windows.Forms.FormBorderStyle.None;
            this.Name = "frmMain";
            this.StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen;
            this.Text = "RTL960x NIJIKA Firmware Updater";
            this.ResumeLayout(false);
            this.PerformLayout();

        }

        #endregion

        private System.Windows.Forms.Label lblFirmware;
        private System.Windows.Forms.TextBox txtFirmware;
        private System.Windows.Forms.Button btnFindFirmware;
        private System.Windows.Forms.Label lblHostIP;
        private System.Windows.Forms.TextBox txtHostIP;
        private System.Windows.Forms.Label lblHostPort;
        private System.Windows.Forms.TextBox txtHostPort;
        private System.Windows.Forms.Label lblUsername;
        private System.Windows.Forms.TextBox txtUsername;
        private System.Windows.Forms.TextBox txtPassword;
        private System.Windows.Forms.Label lblLogs;
        private System.Windows.Forms.TextBox txtLogs;
        private System.Windows.Forms.Button btnFlashFirmware;
        private System.Windows.Forms.Label lblAbout;
        private System.Windows.Forms.Label lblPassword;
        private System.Windows.Forms.Panel panel1;
    }
}

