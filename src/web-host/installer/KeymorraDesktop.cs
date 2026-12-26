using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace KeymorraInstaller
{
    internal static class DesktopProgram
    {
        [STAThread]
        private static int Main(string[] args)
        {
            string installDirectory = AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
            string dataDirectory = Path.Combine(installDirectory, "data");
            Dictionary<string, string> config = ReadConfig(Path.Combine(installDirectory, "install.config"));
            string configured;
            if (config.TryGetValue("DataDirectory", out configured) && !String.IsNullOrWhiteSpace(configured))
                dataDirectory = configured;
            string serviceExe = Path.Combine(installDirectory, "Keymorra.exe");
            if (!File.Exists(serviceExe))
            {
                MessageBox.Show("Keymorra 本地服务文件缺失，请重新运行安装程序。", "Keymorra", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
            if (!ServiceReady())
            {
                try
                {
                    ProcessStartInfo service = new ProcessStartInfo
                    {
                        FileName = serviceExe,
                        Arguments = "--data-dir \"" + dataDirectory + "\"",
                        WorkingDirectory = installDirectory,
                        UseShellExecute = false,
                        CreateNoWindow = true
                    };
                    Process.Start(service);
                    for (int i = 0; i < 60; i++)
                    {
                        if (ServiceReady()) break;
                        Thread.Sleep(200);
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show("无法启动 Keymorra 本地服务：" + ex.Message, "Keymorra", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return 1;
                }
            }
            if (!ServiceReady())
            {
                MessageBox.Show("Keymorra 本地服务未能在预期时间内启动。", "Keymorra", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }

            string edge = FindEdge();
            try
            {
                if (!String.IsNullOrEmpty(edge))
                {
                    Directory.CreateDirectory(dataDirectory);
                    string profile = Path.Combine(dataDirectory, "desktop-profile");
                    ProcessStartInfo app = new ProcessStartInfo
                    {
                        FileName = edge,
                        Arguments = "--app=http://127.0.0.1:47821/ --no-first-run --window-size=1380,920 --user-data-dir=\"" + profile + "\"",
                        WorkingDirectory = installDirectory,
                        UseShellExecute = false
                    };
                    Process.Start(app);
                }
                else
                {
                    Process.Start(new ProcessStartInfo { FileName = "http://127.0.0.1:47821/", UseShellExecute = true });
                }
                return 0;
            }
            catch (Exception ex)
            {
                MessageBox.Show("无法打开 Keymorra 桌面窗口：" + ex.Message, "Keymorra", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        private static bool ServiceReady()
        {
            try
            {
                HttpWebRequest request = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:47821/api/status");
                request.Timeout = 700;
                request.ReadWriteTimeout = 700;
                request.Method = "GET";
                using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
                    return (int)response.StatusCode == 200;
            }
            catch { return false; }
        }

        private static Dictionary<string, string> ReadConfig(string path)
        {
            Dictionary<string, string> result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!File.Exists(path)) return result;
                foreach (string line in File.ReadAllLines(path))
                {
                    int equals = line.IndexOf('=');
                    if (equals <= 0) continue;
                    result[line.Substring(0, equals).Trim()] = line.Substring(equals + 1).Trim();
                }
            }
            catch { }
            return result;
        }

        private static string FindEdge()
        {
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\msedge.exe"))
                {
                    if (key != null)
                    {
                        string value = Convert.ToString(key.GetValue(String.Empty));
                        if (!String.IsNullOrWhiteSpace(value) && File.Exists(value)) return value;
                    }
                }
            }
            catch { }
            string[] paths = new string[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Microsoft\Edge\Application\msedge.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Microsoft\Edge\Application\msedge.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Edge\Application\msedge.exe")
            };
            foreach (string path in paths) if (File.Exists(path)) return path;
            return null;
        }
    }
}
