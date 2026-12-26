using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace KeymorraInstaller
{
    internal sealed class SetupForm : Form
    {
        private readonly TextBox _installPath = new TextBox();
        private readonly TextBox _dataPath = new TextBox();
        private readonly CheckBox _autoStart = new CheckBox();
        private readonly CheckBox _desktopShortcut = new CheckBox();
        private readonly CheckBox _openAfter = new CheckBox();
        private readonly Label _status = new Label();
        private readonly Button _install = new Button();

        public SetupForm()
        {
            Text = "Keymorra 安装配置";
            ClientSize = new Size(720, 545);
            MinimumSize = new Size(736, 584);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(246, 251, 249);
            ForeColor = Color.FromArgb(7, 52, 60);
            Font = UiFont(10f, FontStyle.Regular);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;

            Panel header = new Panel { Dock = DockStyle.Top, Height = 112, BackColor = Color.FromArgb(7, 52, 60) };
            Label brand = new Label
            {
                Text = "Keymorra",
                ForeColor = Color.FromArgb(133, 206, 209),
                Font = UiFont(28f, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(40, 22)
            };
            Label subtitle = new Label
            {
                Text = "Windows 桌面端安装配置",
                ForeColor = Color.FromArgb(210, 230, 230),
                Font = UiFont(11f, FontStyle.Regular),
                AutoSize = true,
                Location = new Point(42, 72)
            };
            header.Controls.Add(brand);
            header.Controls.Add(subtitle);
            Controls.Add(header);

            int y = 142;
            AddPathRow("程序与资源目录", _installPath, @"C:\Keymorra", ref y);
            AddPathRow("数据存储目录", _dataPath, @"C:\Keymorra\Data", ref y);

            Label note = new Label
            {
                Text = "程序、字体、图标、桌面入口与本地服务写入程序目录；保险库、备份和桌面窗口缓存写入数据目录。",
                ForeColor = Color.FromArgb(85, 117, 122),
                Location = new Point(48, y + 4),
                Size = new Size(620, 42),
                Font = UiFont(9f, FontStyle.Regular)
            };
            Controls.Add(note);
            y += 58;

            _autoStart.Text = "登录 Windows 后自动启动本地服务";
            _autoStart.Checked = true;
            _desktopShortcut.Text = "在桌面创建 Keymorra 快捷方式";
            _desktopShortcut.Checked = true;
            _openAfter.Text = "安装完成后打开 Keymorra";
            _openAfter.Checked = true;
            foreach (CheckBox box in new CheckBox[] { _autoStart, _desktopShortcut, _openAfter })
            {
                box.AutoSize = true;
                box.Location = new Point(50, y);
                y += 34;
                Controls.Add(box);
            }

            _status.Text = "准备安装";
            _status.ForeColor = Color.FromArgb(85, 117, 122);
            _status.Location = new Point(50, y + 10);
            _status.Size = new Size(520, 28);
            Controls.Add(_status);

            _install.Text = "安装并启动";
            _install.BackColor = Color.FromArgb(133, 206, 209);
            _install.ForeColor = Color.FromArgb(7, 52, 60);
            _install.FlatStyle = FlatStyle.Flat;
            _install.FlatAppearance.BorderSize = 0;
            _install.Font = UiFont(10f, FontStyle.Bold);
            _install.Size = new Size(140, 46);
            _install.Location = new Point(530, 464);
            _install.Click += InstallClicked;
            Controls.Add(_install);
        }

        private static Font UiFont(float size, FontStyle style)
        {
            try { return new Font("HarmonyOS Sans SC", size, style); }
            catch { return new Font("Microsoft YaHei UI", size, style); }
        }

        private void AddPathRow(string labelText, TextBox box, string defaultValue, ref int y)
        {
            Label label = new Label { Text = labelText, Location = new Point(48, y), AutoSize = true };
            box.Text = defaultValue;
            box.Location = new Point(48, y + 25);
            box.Size = new Size(532, 32);
            Button browse = new Button
            {
                Text = "选择",
                Location = new Point(590, y + 25),
                Size = new Size(82, 32),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.White
            };
            browse.Click += delegate
            {
                using (FolderBrowserDialog dialog = new FolderBrowserDialog())
                {
                    dialog.SelectedPath = box.Text;
                    dialog.ShowNewFolderButton = true;
                    if (dialog.ShowDialog(this) == DialogResult.OK) box.Text = dialog.SelectedPath;
                }
            };
            Controls.Add(label);
            Controls.Add(box);
            Controls.Add(browse);
            y += 82;
        }

        private void InstallClicked(object sender, EventArgs e)
        {
            string install = _installPath.Text.Trim();
            string data = _dataPath.Text.Trim();
            if (!Path.IsPathRooted(install) || !Path.IsPathRooted(data))
            {
                MessageBox.Show(this, "请输入完整的本地绝对路径。", "Keymorra", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            _install.Enabled = false;
            _status.Text = "正在准备安装资源…";
            Application.DoEvents();
            string payload = Path.Combine(Path.GetTempPath(), "KeymorraSetup-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(payload);
                Extract("Keymorra.Payload.service.exe", Path.Combine(payload, "Keymorra.exe"));
                Extract("Keymorra.Payload.cli.exe", Path.Combine(payload, "Keymorra.Cli.exe"));
                Extract("Keymorra.Payload.desktop.exe", Path.Combine(payload, "Keymorra.Desktop.exe"));
                Extract("Keymorra.Payload.icon.ico", Path.Combine(payload, "Keymorra.ico"));
                Extract("Keymorra.Payload.deploy.ps1", Path.Combine(payload, "deploy.ps1"));

                Directory.CreateDirectory(install);
                Directory.CreateDirectory(data);
                MigrateData(data);
                _status.Text = "正在写入资源并配置本地服务…";
                Application.DoEvents();
                StringBuilder arguments = new StringBuilder();
                arguments.Append("-NoProfile -ExecutionPolicy Bypass -File \"").Append(Path.Combine(payload, "deploy.ps1")).Append("\"");
                arguments.Append(" -InstallDirectory \"").Append(install).Append("\"");
                arguments.Append(" -DataDirectory \"").Append(data).Append("\"");
                if (!_autoStart.Checked) arguments.Append(" -NoAutoStart");
                if (!_desktopShortcut.Checked) arguments.Append(" -NoDesktopShortcut");
                ProcessStartInfo info = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = arguments.ToString(),
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    WorkingDirectory = payload
                };
                using (Process process = Process.Start(info))
                {
                    string output = process.StandardOutput.ReadToEnd();
                    string error = process.StandardError.ReadToEnd();
                    process.WaitForExit();
                    if (process.ExitCode != 0)
                        throw new InvalidOperationException(String.IsNullOrWhiteSpace(error) ? output : error);
                }
                _status.Text = "安装完成，正在打开 Keymorra…";
                Application.DoEvents();
                if (_openAfter.Checked)
                {
                    string launcher = Path.Combine(install, "Keymorra.Desktop.exe");
                    Process.Start(new ProcessStartInfo { FileName = launcher, WorkingDirectory = install, UseShellExecute = true });
                }
                MessageBox.Show(this, "Keymorra 安装完成。第一次打开后请设置本机账号与密码。", "Keymorra", MessageBoxButtons.OK, MessageBoxIcon.Information);
                Close();
            }
            catch (Exception ex)
            {
                _status.Text = "安装失败";
                MessageBox.Show(this, ex.Message, "Keymorra 安装失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
                _install.Enabled = true;
            }
            finally
            {
                try { if (Directory.Exists(payload)) Directory.Delete(payload, true); } catch { }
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

        private static void MigrateData(string target)
        {
            string targetVault = Path.Combine(target, "vault.avlt");
            if (File.Exists(targetVault)) return;
            string[] candidates = new string[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Keymorra\data"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"ApiVault\data")
            };
            foreach (string source in candidates)
            {
                if (!File.Exists(Path.Combine(source, "vault.avlt"))) continue;
                if (String.Equals(Path.GetFullPath(source).TrimEnd('\\'), Path.GetFullPath(target).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return;
                CopyDirectory(source, target);
                return;
            }
        }

        private static void CopyDirectory(string source, string target)
        {
            Directory.CreateDirectory(target);
            foreach (string file in Directory.GetFiles(source))
            {
                string destination = Path.Combine(target, Path.GetFileName(file));
                if (!File.Exists(destination)) File.Copy(file, destination);
            }
            foreach (string directory in Directory.GetDirectories(source))
                CopyDirectory(directory, Path.Combine(target, Path.GetFileName(directory)));
        }
    }

    internal static class SetupProgram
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
