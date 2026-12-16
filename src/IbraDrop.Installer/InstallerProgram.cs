using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace IbraDrop.Installer
{
    internal static class InstallerProgram
    {
        private const string AppName = "IbraDrop";
        private const string AppVersion = "1.0.0";
        private const string Publisher = "IbraDev";
        private const string TraktirUrl = "https://sociabuzz.com/ibraaaa1140";
        private const string UninstallRegKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\IbraDrop";

        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (args.Length > 0 && string.Equals(args[0], "/uninstall", StringComparison.OrdinalIgnoreCase))
            {
                RunUninstall();
                return;
            }

            Application.Run(new SetupForm());
        }

        private static void RunUninstall()
        {
            DialogResult confirm = MessageBox.Show(
                "Apakah Anda yakin ingin menghapus aplikasi IbraDrop dari laptop ini?",
                "Uninstall IbraDrop",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);

            if (confirm != DialogResult.Yes)
                return;

            StopRunningIbraDrop();

            string installDir = Path.GetDirectoryName(Application.ExecutablePath) ?? string.Empty;

            try
            {
                string desktopLink = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "IbraDrop.lnk");
                if (File.Exists(desktopLink)) File.Delete(desktopLink);
            }
            catch { }

            try
            {
                string startMenuDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "IbraDrop");
                if (Directory.Exists(startMenuDir)) Directory.Delete(startMenuDir, true);
            }
            catch { }

            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(UninstallRegKey, false);
            }
            catch { }

            try
            {
                if (!string.IsNullOrEmpty(installDir) && Directory.Exists(installDir))
                {
                    string cmdArgs = "/c ping -n 2 127.0.0.1 >nul & rmdir /s /q \"" + installDir + "\"";
                    Process.Start(new ProcessStartInfo("cmd.exe", cmdArgs)
                    {
                        CreateNoWindow = true,
                        WindowStyle = ProcessWindowStyle.Hidden,
                        UseShellExecute = false
                    });
                }
            }
            catch { }

            MessageBox.Show("IbraDrop berhasil dihapus dari perangkat Anda.", "Uninstall Selesai", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        internal static void StopRunningIbraDrop()
        {
            try
            {
                Process[] procs = Process.GetProcessesByName("IbraDrop");
                foreach (Process p in procs)
                {
                    try
                    {
                        p.Kill();
                        p.WaitForExit(3000);
                    }
                    catch { }
                }
            }
            catch { }
        }

        internal static void CreateShortcut(string shortcutPath, string targetExe, string description)
        {
            string dir = Path.GetDirectoryName(shortcutPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) return;

            object shell = Activator.CreateInstance(shellType);
            object sc = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { shortcutPath });
            Type scType = sc.GetType();
            scType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { targetExe });
            scType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { Path.GetDirectoryName(targetExe) ?? string.Empty });
            scType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, sc, new object[] { targetExe + ",0" });
            scType.InvokeMember("Description", BindingFlags.SetProperty, null, sc, new object[] { description });
            scType.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
        }

        internal sealed class SetupForm : Form
        {
            private readonly TextBox _txtPath;
            private readonly CheckBox _chkDesktop;
            private readonly CheckBox _chkStartMenu;
            private readonly CheckBox _chkLaunch;
            private readonly ProgressBar _progress;
            private readonly Label _lblStatus;
            private readonly Button _btnInstall;
            private readonly Button _btnBrowse;

            public SetupForm()
            {
                Text = "Setup — IbraDrop v" + AppVersion;
                ClientSize = new Size(520, 390);
                FormBorderStyle = FormBorderStyle.FixedDialog;
                MaximizeBox = false;
                StartPosition = FormStartPosition.CenterScreen;
                BackColor = Color.FromArgb(11, 17, 32);
                ForeColor = Color.FromArgb(238, 242, 255);
                Font = new Font("Segoe UI", 9.5f);

                try
                {
                    Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                }
                catch { }

                Panel header = new Panel
                {
                    Dock = DockStyle.Top,
                    Height = 76,
                    BackColor = Color.FromArgb(19, 28, 49),
                    Padding = new Padding(18, 12, 18, 12)
                };

                Label lblTitle = new Label
                {
                    Text = "Instalasi IbraDrop",
                    Font = new Font("Segoe UI", 14f, FontStyle.Bold),
                    ForeColor = Color.White,
                    AutoSize = true,
                    Location = new Point(18, 12)
                };

                Label lblSub = new Label
                {
                    Text = "Aplikasi ringan kirim file & teks 2 arah lewat Wi-Fi (IP & QR)",
                    Font = new Font("Segoe UI", 9f),
                    ForeColor = Color.FromArgb(148, 163, 184),
                    AutoSize = true,
                    Location = new Point(18, 42)
                };

                Button btnTraktir = new Button
                {
                    Text = "Traktir Developer",
                    Font = new Font("Segoe UI", 8.2f, FontStyle.Bold),
                    BackColor = Color.FromArgb(45, 34, 18),
                    ForeColor = Color.FromArgb(252, 211, 77),
                    FlatStyle = FlatStyle.Flat,
                    Size = new Size(116, 26),
                    Location = new Point(386, 12),
                    Cursor = Cursors.Hand
                };
                btnTraktir.FlatAppearance.BorderColor = Color.FromArgb(120, 81, 24);
                btnTraktir.Click += delegate
                {
                    try { Process.Start(new ProcessStartInfo(TraktirUrl) { UseShellExecute = true }); } catch { }
                };

                header.Controls.Add(lblTitle);
                header.Controls.Add(lblSub);
                header.Controls.Add(btnTraktir);
                Controls.Add(header);

                Label lblDir = new Label
                {
                    Text = "Folder Instalasi:",
                    Location = new Point(20, 96),
                    AutoSize = true,
                    ForeColor = Color.FromArgb(203, 213, 225)
                };
                Controls.Add(lblDir);

                string defaultDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Programs",
                    "IbraDrop");

                _txtPath = new TextBox
                {
                    Text = defaultDir,
                    Location = new Point(20, 120),
                    Size = new Size(392, 26),
                    BackColor = Color.FromArgb(19, 28, 49),
                    ForeColor = Color.White,
                    BorderStyle = BorderStyle.FixedSingle
                };
                Controls.Add(_txtPath);

                _btnBrowse = new Button
                {
                    Text = "Pilih...",
                    Location = new Point(420, 119),
                    Size = new Size(80, 27),
                    BackColor = Color.FromArgb(26, 38, 66),
                    ForeColor = Color.White,
                    FlatStyle = FlatStyle.Flat,
                    Cursor = Cursors.Hand
                };
                _btnBrowse.FlatAppearance.BorderColor = Color.FromArgb(42, 59, 94);
                _btnBrowse.Click += delegate
                {
                    using (FolderBrowserDialog fbd = new FolderBrowserDialog())
                    {
                        fbd.SelectedPath = _txtPath.Text;
                        if (fbd.ShowDialog() == DialogResult.OK)
                        {
                            _txtPath.Text = Path.Combine(fbd.SelectedPath, "IbraDrop");
                        }
                    }
                };
                Controls.Add(_btnBrowse);

                _chkDesktop = new CheckBox
                {
                    Text = "Buat shortcut di Desktop",
                    Checked = true,
                    AutoSize = true,
                    Location = new Point(20, 165),
                    ForeColor = Color.FromArgb(226, 232, 240)
                };
                _chkStartMenu = new CheckBox
                {
                    Text = "Buat shortcut di Start Menu & daftarkan Uninstaller Windows",
                    Checked = true,
                    AutoSize = true,
                    Location = new Point(20, 193),
                    ForeColor = Color.FromArgb(226, 232, 240)
                };
                _chkLaunch = new CheckBox
                {
                    Text = "Jalankan IbraDrop setelah instalasi selesai",
                    Checked = true,
                    AutoSize = true,
                    Location = new Point(20, 221),
                    ForeColor = Color.FromArgb(226, 232, 240)
                };
                Controls.Add(_chkDesktop);
                Controls.Add(_chkStartMenu);
                Controls.Add(_chkLaunch);

                _progress = new ProgressBar
                {
                    Location = new Point(20, 265),
                    Size = new Size(480, 18),
                    Style = ProgressBarStyle.Continuous
                };
                Controls.Add(_progress);

                _lblStatus = new Label
                {
                    Text = "Siap dipasang tanpa hak Administrator.",
                    Location = new Point(20, 290),
                    Size = new Size(480, 20),
                    ForeColor = Color.FromArgb(148, 163, 184),
                    Font = new Font("Segoe UI", 8.5f)
                };
                Controls.Add(_lblStatus);

                Label lblCopyright = new Label
                {
                    Text = "Copyright © 2026 by IbraDev",
                    Location = new Point(20, 344),
                    AutoSize = true,
                    ForeColor = Color.FromArgb(148, 163, 184),
                    Font = new Font("Segoe UI", 8.5f)
                };
                Controls.Add(lblCopyright);

                _btnInstall = new Button
                {
                    Text = "Install Sekarang",
                    Location = new Point(360, 336),
                    Size = new Size(140, 34),
                    BackColor = Color.FromArgb(59, 130, 246),
                    ForeColor = Color.White,
                    Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                    FlatStyle = FlatStyle.Flat,
                    Cursor = Cursors.Hand
                };
                _btnInstall.FlatAppearance.BorderSize = 0;
                _btnInstall.Click += OnInstallClick;
                Controls.Add(_btnInstall);
            }

            private void OnInstallClick(object sender, EventArgs e)
            {
                string targetDir = _txtPath.Text.Trim();
                if (string.IsNullOrEmpty(targetDir))
                {
                    MessageBox.Show("Pilih folder instalasi terlebih dahulu.", "IbraDrop Setup", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                _btnInstall.Enabled = false;
                _btnBrowse.Enabled = false;
                _txtPath.Enabled = false;
                _lblStatus.Text = "Memasang file aplikasi...";
                _progress.Value = 15;

                bool createDesktop = _chkDesktop.Checked;
                bool createStartMenu = _chkStartMenu.Checked;
                bool launchAfter = _chkLaunch.Checked;

                Thread worker = new Thread(delegate ()
                {
                    try
                    {
                        StopRunningIbraDrop();
                        Directory.CreateDirectory(targetDir);

                        Assembly asm = Assembly.GetExecutingAssembly();
                        string payloadRes = null;
                        foreach (string name in asm.GetManifestResourceNames())
                        {
                            if (name.EndsWith("IbraDropPayload.zip", StringComparison.OrdinalIgnoreCase))
                            {
                                payloadRes = name;
                                break;
                            }
                        }

                        if (payloadRes == null)
                        {
                            throw new InvalidOperationException("Payload aplikasi tidak ditemukan di dalam installer.");
                        }

                        using (Stream resStream = asm.GetManifestResourceStream(payloadRes))
                        using (ZipArchive archive = new ZipArchive(resStream, ZipArchiveMode.Read))
                        {
                            int total = Math.Max(1, archive.Entries.Count);
                            int idx = 0;
                            foreach (ZipArchiveEntry entry in archive.Entries)
                            {
                                string destPath = Path.GetFullPath(Path.Combine(targetDir, entry.FullName));
                                if (!destPath.StartsWith(Path.GetFullPath(targetDir), StringComparison.OrdinalIgnoreCase))
                                {
                                    continue;
                                }

                                if (string.IsNullOrEmpty(entry.Name))
                                {
                                    Directory.CreateDirectory(destPath);
                                }
                                else
                                {
                                    string parent = Path.GetDirectoryName(destPath);
                                    if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                                    entry.ExtractToFile(destPath, true);
                                }

                                idx++;
                                int pct = 15 + (int)((idx * 70.0) / total);
                                Invoke(new Action(delegate { _progress.Value = Math.Min(85, pct); }));
                            }
                        }

                        string appExe = Path.Combine(targetDir, "IbraDrop.exe");
                        string uninstallExe = Path.Combine(targetDir, "Uninstall.exe");

                        try
                        {
                            File.Copy(Application.ExecutablePath, uninstallExe, true);
                        }
                        catch { }

                        if (createDesktop && File.Exists(appExe))
                        {
                            string desktopLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "IbraDrop.lnk");
                            CreateShortcut(desktopLnk, appExe, "IbraDrop - Kirim File & Teks Wi-Fi");
                        }

                        if (createStartMenu && File.Exists(appExe))
                        {
                            string smDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "IbraDrop");
                            CreateShortcut(Path.Combine(smDir, "IbraDrop.lnk"), appExe, "IbraDrop - Kirim File & Teks Wi-Fi");
                            CreateShortcut(Path.Combine(smDir, "Uninstall IbraDrop.lnk"), uninstallExe, "Hapus IbraDrop");
                        }

                        using (RegistryKey key = Registry.CurrentUser.CreateSubKey(UninstallRegKey))
                        {
                            if (key != null)
                            {
                                key.SetValue("DisplayName", AppName);
                                key.SetValue("DisplayVersion", AppVersion);
                                key.SetValue("Publisher", Publisher);
                                key.SetValue("InstallLocation", targetDir);
                                key.SetValue("DisplayIcon", appExe + ",0");
                                key.SetValue("UninstallString", "\"" + uninstallExe + "\" /uninstall");
                                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                            }
                        }

                        Invoke(new Action(delegate
                        {
                            _progress.Value = 100;
                            _lblStatus.Text = "Instalasi selesai!";
                            MessageBox.Show(
                                "IbraDrop berhasil diinstal di:\n" + targetDir,
                                "Instalasi Selesai",
                                MessageBoxButtons.OK,
                                MessageBoxIcon.Information);

                            if (launchAfter && File.Exists(appExe))
                            {
                                Process.Start(new ProcessStartInfo(appExe) { UseShellExecute = true });
                            }
                            Close();
                        }));
                    }
                    catch (Exception ex)
                    {
                        Invoke(new Action(delegate
                        {
                            _btnInstall.Enabled = true;
                            _btnBrowse.Enabled = true;
                            _txtPath.Enabled = true;
                            _lblStatus.Text = "Gagal memasang aplikasi.";
                            MessageBox.Show("Terjadi kesalahan saat instalasi:\n" + ex.Message, "Gagal", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        }));
                    }
                });
                worker.IsBackground = true;
                worker.Start();
            }
        }
    }
}
