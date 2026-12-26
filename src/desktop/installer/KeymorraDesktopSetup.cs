using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace KeymorraDesktopSetup
{
    internal sealed class SetupForm : Form
    {
        private readonly TextBox _program = new TextBox { Text = @"C:\Keymorra Desktop" };
        private readonly TextBox _data = new TextBox { Text = @"C:\Keymorra Desktop\Data" };
        private readonly CheckBox _shortcut = new CheckBox { Text = "在桌面创建 Keymorra Desktop 快捷方式", Checked = true, AutoSize = true };
        private readonly CheckBox _launch = new CheckBox { Text = "安装完成后打开 Keymorra Desktop", Checked = true, AutoSize = true };
        private readonly Label _status = new Label { Text = "准备安装", AutoSize = true };
        private readonly Button _install = new Button { Text = "安装并打开", Size = new Size(150, 46) };

        public SetupForm()
        {
            Text = "Keymorra Desktop 安装";
            ClientSize = new Size(720, 465);
            MinimumSize = new Size(736, 504);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            BackColor = Color.FromArgb(246, 251, 249);
            ForeColor = Color.FromArgb(7, 52, 60);
            Font = new Font("Microsoft YaHei UI", 10f);
            Panel header = new Panel { Dock = DockStyle.Top, Height = 112, BackColor = Color.FromArgb(7, 52, 60) };
            header.Controls.Add(new Label { Text = "Keymorra Desktop", Font = new Font("Microsoft YaHei UI", 27f, FontStyle.Bold), ForeColor = Color.FromArgb(133, 206, 209), AutoSize = true, Location = new Point(38, 22) });
            header.Controls.Add(new Label { Text = "你的本地 API Key 管理工具", Font = new Font("Microsoft YaHei UI", 11f), ForeColor = Color.FromArgb(210, 230, 230), AutoSize = true, Location = new Point(41, 73) });
            Controls.Add(header);
            AddPath("程序与资源目录", _program, 142);
            AddPath("数据存储目录", _data, 228);
            _shortcut.Location = new Point(50, 326); Controls.Add(_shortcut);
            _launch.Location = new Point(50, 366); Controls.Add(_launch);
            _status.Location = new Point(50, 408); _status.ForeColor = Color.FromArgb(85, 117, 122); _status.Visible = false; Controls.Add(_status);
            _install.Location = new Point(528, 408); _install.BackColor = Color.FromArgb(133, 206, 209); _install.ForeColor = Color.FromArgb(7, 52, 60); _install.FlatStyle = FlatStyle.Flat; _install.FlatAppearance.BorderSize = 0; _install.Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold);
            _install.Click += Install; Controls.Add(_install);
        }

        private void AddPath(string label, TextBox box, int y)
        {
            Controls.Add(new Label { Text = label, Location = new Point(48, y), AutoSize = true });
            box.Location = new Point(48, y + 26); box.Size = new Size(532, 32); Controls.Add(box);
            Button browse = new Button { Text = "选择", Location = new Point(590, y + 26), Size = new Size(82, 32), FlatStyle = FlatStyle.Flat, BackColor = Color.White };
            browse.Click += delegate { using (FolderBrowserDialog dialog = new FolderBrowserDialog { SelectedPath = box.Text, ShowNewFolderButton = true }) if (dialog.ShowDialog(this) == DialogResult.OK) box.Text = dialog.SelectedPath; };
            Controls.Add(browse);
        }

        private void Install(object sender, EventArgs e)
        {
            string program = _program.Text.Trim(), data = _data.Text.Trim();
            if (!Path.IsPathRooted(program) || !Path.IsPathRooted(data))
            {
                MessageBox.Show(this, "请输入完整的本地绝对路径。", "Keymorra Desktop", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            _install.Enabled = false; _status.Visible = true; _status.Text = "正在写入桌面端资源…"; Application.DoEvents();
            try
            {
                foreach (Process process in Process.GetProcessesByName("KeymorraDesktop"))
                {
                    try { if (!process.HasExited) process.CloseMainWindow(); } catch { }
                }
                Directory.CreateDirectory(program);
                Directory.CreateDirectory(data);
                Directory.CreateDirectory(Path.Combine(program, "fonts"));
                Extract("KeymorraDesktop.Payload.exe", Path.Combine(program, "KeymorraDesktop.exe"));
                Extract("KeymorraDesktop.Payload.ico", Path.Combine(program, "KeymorraDesktop.ico"));
                Extract("KeymorraDesktop.Payload.regular.ttf", Path.Combine(program, "fonts", "HarmonyOS_Sans_SC_Regular.ttf"));
                Extract("KeymorraDesktop.Payload.bold.ttf", Path.Combine(program, "fonts", "HarmonyOS_Sans_SC_Bold.ttf"));
                File.WriteAllText(Path.Combine(program, "install.config"), "InstallDirectory=" + program + Environment.NewLine + "DataDirectory=" + data + Environment.NewLine);
                File.WriteAllText(Path.Combine(program, "version.txt"), "Keymorra Desktop 1.0.2" + Environment.NewLine);
                ConfigureFirewall(Path.Combine(program, "KeymorraDesktop.exe"));
                if (_shortcut.Checked)
                {
                    Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                    dynamic shell = Activator.CreateInstance(shellType);
                    dynamic shortcut = shell.CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Keymorra Desktop.lnk"));
                    shortcut.TargetPath = Path.Combine(program, "KeymorraDesktop.exe");
                    shortcut.WorkingDirectory = program;
                    shortcut.IconLocation = Path.Combine(program, "KeymorraDesktop.ico") + ",0";
                    shortcut.Description = "Keymorra Desktop";
                    shortcut.Save();
                }
                _status.Text = "安装完成";
                if (_launch.Checked) Process.Start(new ProcessStartInfo { FileName = Path.Combine(program, "KeymorraDesktop.exe"), WorkingDirectory = program, UseShellExecute = true });
                MessageBox.Show(this, "Keymorra Desktop 安装完成。首次打开请设置本地账号和密码。", "Keymorra Desktop", MessageBoxButtons.OK, MessageBoxIcon.Information);
                Close();
            }
            catch (Exception ex)
            {
                _status.Text = "安装失败"; _install.Enabled = true;
                MessageBox.Show(this, ex.Message, "Keymorra Desktop 安装失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static void Extract(string resource, string target)
        {
            using (Stream input = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
            {
                if (input == null) throw new InvalidOperationException("安装包缺少资源：" + resource);
                using (FileStream output = File.Create(target)) input.CopyTo(output);
            }
        }

        private static void ConfigureFirewall(string executable)
        {
            try
            {
                ProcessStartInfo info = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = "-NoProfile -ExecutionPolicy Bypass -Command \"Get-NetFirewallRule -DisplayName 'Keymorra Desktop QR Local Subnet' -ErrorAction SilentlyContinue | Remove-NetFirewallRule -ErrorAction SilentlyContinue; New-NetFirewallRule -DisplayName 'Keymorra Desktop QR Local Subnet' -Direction Inbound -Program '" + executable.Replace("'", "''") + "' -Protocol TCP -LocalPort 47825 -RemoteAddress LocalSubnet -Action Allow -Profile Any\"",
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using (Process process = Process.Start(info)) process.WaitForExit(5000);
            }
            catch { }
        }
    }

    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new SetupForm());
        }
    }
}
