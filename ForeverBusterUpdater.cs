using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Forever Buster Updater")]
[assembly: AssemblyDescription("Desktop updater for the Forever Buster WoW addon")]
[assembly: AssemblyCompany("CeiCode")]
[assembly: AssemblyProduct("Forever Buster Updater")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace ForeverBusterUpdater
{
    internal static class NativeMethods
    {
        [DllImport("dwmapi.dll")]
        internal static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        internal static void ApplyDarkTitleBar(IntPtr handle)
        {
            try
            {
                int val = 1;
                if (DwmSetWindowAttribute(handle, 20, ref val, sizeof(int)) != 0)
                {
                    DwmSetWindowAttribute(handle, 19, ref val, sizeof(int));
                }
            }
            catch
            {
            }
        }
    }

    internal sealed class AddonInfo
    {
        public bool Installed;
        public string Version;
        public string Build;
    }

    internal sealed class FlatButton : Label
    {
        private readonly bool _primary;
        private readonly Action _command;
        private bool _enabled = true;

        private readonly Color _bgNormal;
        private readonly Color _bgHover;
        private readonly Color _bgDisabled;
        private readonly Color _fgNormal;
        private readonly Color _fgDisabled;

        public FlatButton(string text, Action command, bool primary = false, int width = 0, float fontSize = 10f)
        {
            _primary = primary;
            _command = command;

            _bgNormal = primary ? ColorTranslator.FromHtml("#0074e0") : ColorTranslator.FromHtml("#252c3d");
            _bgHover = primary ? ColorTranslator.FromHtml("#148eff") : ColorTranslator.FromHtml("#313a50");
            _bgDisabled = primary ? ColorTranslator.FromHtml("#1f354d") : ColorTranslator.FromHtml("#1b202d");
            _fgNormal = primary ? Color.White : ColorTranslator.FromHtml("#f1f5f9");
            _fgDisabled = ColorTranslator.FromHtml("#64748b");

            Text = text;
            BackColor = _bgNormal;
            ForeColor = _fgNormal;
            Font = new Font("Segoe UI", fontSize, FontStyle.Bold);
            TextAlign = ContentAlignment.MiddleCenter;
            Cursor = Cursors.Hand;
            AutoSize = false;
            Height = 38;
            if (width > 0)
            {
                Width = width;
            }

            MouseEnter += (s, e) =>
            {
                if (_enabled) BackColor = _bgHover;
            };
            MouseLeave += (s, e) =>
            {
                BackColor = _enabled ? _bgNormal : _bgDisabled;
            };
            Click += (s, e) =>
            {
                if (_enabled && _command != null) _command();
            };
        }

        public void SetEnabled(bool enabled)
        {
            _enabled = enabled;
            BackColor = enabled ? _bgNormal : _bgDisabled;
            ForeColor = enabled ? _fgNormal : _fgDisabled;
            Cursor = enabled ? Cursors.Hand : Cursors.Default;
        }
    }

    internal sealed class UpdaterForm : Form
    {
        private const string ManifestUrl = "https://forever-buster.pages.dev/manifest.json";
        private const string AppName = "Forever Buster";

        private static readonly string ConfigDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "ForeverBusterUpdater"
        );
        private static readonly string ConfigPath = Path.Combine(ConfigDir, "config.json");

        private static readonly Color BgDark = ColorTranslator.FromHtml("#12151c");
        private static readonly Color BgHeader = ColorTranslator.FromHtml("#0d1016");
        private static readonly Color BgCard = ColorTranslator.FromHtml("#1a1f2b");
        private static readonly Color BgInput = ColorTranslator.FromHtml("#0f1218");
        private static readonly Color BorderColor = ColorTranslator.FromHtml("#2a3245");
        private static readonly Color BnetBlue = ColorTranslator.FromHtml("#0074e0");
        private static readonly Color TextMain = ColorTranslator.FromHtml("#f1f5f9");
        private static readonly Color TextMuted = ColorTranslator.FromHtml("#8b97ad");
        private static readonly Color AmberWarn = ColorTranslator.FromHtml("#f59e0b");

        private TextBox _addonsBox;
        private Label _localLbl;
        private Label _remoteLbl;
        private Label _statusLbl;
        private Label _badgeLbl;
        private Panel _progressTrack;
        private Panel _progressFill;
        private FlatButton _updateBtn;
        private FlatButton _checkBtn;
        private FlatButton _uninstallBtn;

        private Dictionary<string, object> _manifest;

        public UpdaterForm()
        {
            Text = "Forever Buster Updater";
            ClientSize = new Size(720, 368);
            BackColor = BgDark;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;

            try
            {
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch
            {
            }

            BuildUi();

            var cfg = LoadConfig();
            string initialDir = GetString(cfg, "addons_dir");
            if (string.IsNullOrWhiteSpace(initialDir))
            {
                initialDir = DetectWowAddonsDir();
            }
            _addonsBox.Text = initialDir ?? "";

            HandleCreated += (s, e) => NativeMethods.ApplyDarkTitleBar(Handle);
            Shown += (s, e) => CheckUpdates();
        }

        private void BuildUi()
        {
            // Top Hero Header
            var header = new Panel
            {
                BackColor = BgHeader,
                Location = new Point(0, 0),
                Size = new Size(720, 84)
            };
            Controls.Add(header);

            var accentBar = new Panel
            {
                BackColor = BnetBlue,
                Location = new Point(0, 0),
                Size = new Size(4, 84)
            };
            header.Controls.Add(accentBar);

            var titleLbl = new Label
            {
                Text = "FOREVER BUSTER",
                ForeColor = TextMain,
                BackColor = BgHeader,
                Font = new Font("Segoe UI", 16f, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(24, 16)
            };
            header.Controls.Add(titleLbl);

            var subLbl = new Label
            {
                Text = "WoW Forever EU PvP - Community Blacklist & Scam Protection",
                ForeColor = TextMuted,
                BackColor = BgHeader,
                Font = new Font("Segoe UI", 9f),
                AutoSize = true,
                UseMnemonic = false,
                Location = new Point(25, 48)
            };
            header.Controls.Add(subLbl);

            _badgeLbl = new Label
            {
                Text = "CHECKING",
                BackColor = ColorTranslator.FromHtml("#1f2937"),
                ForeColor = TextMuted,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleCenter,
                Size = new Size(128, 28),
                Location = new Point(570, 28)
            };
            header.Controls.Add(_badgeLbl);

            var divider = new Panel
            {
                BackColor = BorderColor,
                Location = new Point(0, 84),
                Size = new Size(720, 1)
            };
            Controls.Add(divider);

            // AddOns Path Card
            var pathCard = CreateCard(new Point(22, 102), new Size(676, 78));
            Controls.Add(pathCard);

            var pathCaption = new Label
            {
                Text = "WOW ADDONS DIRECTORY",
                ForeColor = TextMuted,
                BackColor = BgCard,
                Font = new Font("Segoe UI", 8f, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(14, 10)
            };
            pathCard.Controls.Add(pathCaption);

            var inputBorder = new Panel
            {
                BackColor = BorderColor,
                Location = new Point(14, 32),
                Size = new Size(554, 32),
                Padding = new Padding(1)
            };
            pathCard.Controls.Add(inputBorder);

            var inputInner = new Panel
            {
                BackColor = BgInput,
                Dock = DockStyle.Fill,
                Padding = new Padding(8, 6, 8, 4)
            };
            inputBorder.Controls.Add(inputInner);

            _addonsBox = new TextBox
            {
                BackColor = BgInput,
                ForeColor = TextMain,
                BorderStyle = BorderStyle.None,
                Font = new Font("Segoe UI", 9.5f),
                Dock = DockStyle.Fill
            };
            inputInner.Controls.Add(_addonsBox);

            var browseBtn = new FlatButton("Browse", BrowseFolder, primary: false, width: 84, fontSize: 9f)
            {
                Location = new Point(578, 32),
                Height = 32
            };
            pathCard.Controls.Add(browseBtn);

            // Version & Counts Strip
            var verCard = CreateCard(new Point(22, 192), new Size(676, 44));
            Controls.Add(verCard);

            _localLbl = new Label
            {
                Text = "Checking...",
                ForeColor = TextMain,
                BackColor = BgCard,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleLeft,
                Location = new Point(14, 8),
                Size = new Size(320, 28)
            };
            verCard.Controls.Add(_localLbl);

            _remoteLbl = new Label
            {
                Text = "Checking...",
                ForeColor = TextMuted,
                BackColor = BgCard,
                Font = new Font("Segoe UI", 9.5f),
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleRight,
                Location = new Point(340, 8),
                Size = new Size(322, 28)
            };
            verCard.Controls.Add(_remoteLbl);

            // Progress Bar
            _progressTrack = new Panel
            {
                BackColor = BgInput,
                Location = new Point(22, 248),
                Size = new Size(676, 6)
            };
            Controls.Add(_progressTrack);

            _progressFill = new Panel
            {
                BackColor = BnetBlue,
                Location = new Point(0, 0),
                Size = new Size(0, 6)
            };
            _progressTrack.Controls.Add(_progressFill);

            // Bottom Action Bar
            _updateBtn = new FlatButton("INSTALL", RunUpdate, primary: true, width: 170, fontSize: 10f)
            {
                Location = new Point(22, 268)
            };
            _updateBtn.SetEnabled(false);
            Controls.Add(_updateBtn);

            _checkBtn = new FlatButton("Check Updates", CheckUpdates, primary: false, width: 160, fontSize: 10f)
            {
                Location = new Point(202, 268)
            };
            Controls.Add(_checkBtn);

            _uninstallBtn = new FlatButton("Uninstall", RunUninstall, primary: false, width: 140, fontSize: 10f)
            {
                Location = new Point(372, 268)
            };
            _uninstallBtn.SetEnabled(false);
            Controls.Add(_uninstallBtn);

            _statusLbl = new Label
            {
                Text = "Initializing...",
                ForeColor = TextMuted,
                BackColor = BgDark,
                Font = new Font("Segoe UI", 9f),
                AutoSize = false,
                Location = new Point(22, 318),
                Size = new Size(676, 28)
            };
            Controls.Add(_statusLbl);
        }

        private static Panel CreateCard(Point location, Size size)
        {
            var outer = new Panel
            {
                BackColor = BgCard,
                Location = location,
                Size = size
            };
            outer.Paint += (s, e) =>
            {
                using (var pen = new Pen(BorderColor, 1))
                {
                    e.Graphics.DrawRectangle(pen, 0, 0, outer.Width - 1, outer.Height - 1);
                }
            };
            return outer;
        }

        private void SetProgress(double fraction)
        {
            double clamped = Math.Max(0.0, Math.Min(1.0, fraction));
            _progressFill.Width = (int)(_progressTrack.Width * clamped);
        }

        private void SetBadge(string text, string bgHex, string fgHex)
        {
            _badgeLbl.Text = text;
            _badgeLbl.BackColor = ColorTranslator.FromHtml(bgHex);
            _badgeLbl.ForeColor = ColorTranslator.FromHtml(fgHex);
        }

        private void BrowseFolder()
        {
            using (var dlg = new FolderBrowserDialog())
            {
                dlg.Description = "Select WoW Interface\\AddOns Folder";
                if (Directory.Exists(_addonsBox.Text.Trim()))
                {
                    dlg.SelectedPath = _addonsBox.Text.Trim();
                }
                if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.SelectedPath))
                {
                    _addonsBox.Text = dlg.SelectedPath;
                    SaveConfig(dlg.SelectedPath);
                    RefreshLocal();
                }
            }
        }

        private AddonInfo RefreshLocal()
        {
            var info = ReadLocalAddonInfo(_addonsBox.Text.Trim());
            if (info.Installed)
            {
                _localLbl.Text = string.Format("Installed: v{0} (build {1})", info.Version, info.Build);
            }
            else
            {
                _localLbl.Text = "Installed: Not installed";
            }
            _uninstallBtn.SetEnabled(info.Installed);
            return info;
        }

        private void CheckUpdates()
        {
            var local = RefreshLocal();
            SetProgress(0.0);
            _remoteLbl.Text = "Latest: Checking...";
            _statusLbl.Text = "Checking for updates...";
            SetBadge("CHECKING", "#1f2937", "#8b97ad");
            _updateBtn.SetEnabled(false);
            _checkBtn.SetEnabled(false);

            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    var manifest = FetchManifest(ManifestUrl);
                    RunOnUi(() => OnManifest(manifest, local));
                }
                catch (Exception ex)
                {
                    RunOnUi(() => OnError("Offline / Error: " + ex.Message));
                }
            });
        }

        private void OnManifest(Dictionary<string, object> manifest, AddonInfo local)
        {
            _checkBtn.SetEnabled(true);
            _manifest = manifest;
            string rVer = GetString(manifest, "version");
            string rBld = GetString(manifest, "build");

            if (string.IsNullOrEmpty(rVer) || string.IsNullOrEmpty(rBld))
            {
                _remoteLbl.Text = "Latest: No release published yet";
                SetBadge("NO RELEASE", "#1f2937", "#f59e0b");
                _statusLbl.Text = "Waiting for first release.";
                return;
            }

            int totalFlagged = 0;
            object countsObj;
            if (manifest.TryGetValue("counts", out countsObj) && countsObj is Dictionary<string, object>)
            {
                var counts = (Dictionary<string, object>)countsObj;
                object totalObj;
                if (counts.TryGetValue("total", out totalObj) && totalObj != null)
                {
                    int.TryParse(Convert.ToString(totalObj), out totalFlagged);
                }
            }
            _remoteLbl.Text = string.Format("Latest: v{0} (build {1})  |  {2} flagged", rVer, rBld, totalFlagged);

            if (!local.Installed)
            {
                SetBadge("NOT INSTALLED", "#1e3a8a", "#93c5fd");
                _statusLbl.Text = "Ready to install";
                _updateBtn.Text = "INSTALL";
                _updateBtn.SetEnabled(true);
            }
            else if (!string.Equals(local.Build, rBld, StringComparison.Ordinal) ||
                     !string.Equals(local.Version, rVer, StringComparison.Ordinal))
            {
                SetBadge("UPDATE AVAILABLE", "#78350f", "#fcd34d");
                _statusLbl.Text = string.Format("Update v{0} ready", rVer);
                _updateBtn.Text = string.Format("UPDATE  v{0}", rVer);
                _updateBtn.SetEnabled(true);
            }
            else
            {
                SetBadge("UP TO DATE", "#14532d", "#86efac");
                _statusLbl.Text = "Up to date";
                _updateBtn.Text = "REINSTALL";
                _updateBtn.SetEnabled(true);
            }
        }

        private void OnError(string msg)
        {
            _checkBtn.SetEnabled(true);
            _remoteLbl.Text = "Latest: Unavailable";
            SetBadge("OFFLINE", "#450a0a", "#fca5a5");
            _statusLbl.Text = msg;
        }

        private void RunUpdate()
        {
            string addonsDir = _addonsBox.Text.Trim();
            if (string.IsNullOrEmpty(addonsDir) || !Directory.Exists(addonsDir))
            {
                MessageBox.Show(this, "Please select a valid Interface\\AddOns folder first.", AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            string dlUrl = _manifest != null ? GetString(_manifest, "download_url") : null;
            if (_manifest == null || string.IsNullOrEmpty(dlUrl))
            {
                MessageBox.Show(this, "No valid release manifest loaded.", AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            SaveConfig(addonsDir);
            _updateBtn.SetEnabled(false);
            _checkBtn.SetEnabled(false);
            SetBadge("UPDATING", "#1e3a8a", "#93c5fd");
            _statusLbl.Text = "Downloading & verifying...";
            SetProgress(0.1);

            var manifestSnapshot = _manifest;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    InstallUpdate(addonsDir, manifestSnapshot, p => RunOnUi(() => SetProgress(p)));
                    RunOnUi(OnInstalled);
                }
                catch (Exception ex)
                {
                    RunOnUi(() => OnInstallError(ex.Message));
                }
            });
        }

        private void OnInstalled()
        {
            _checkBtn.SetEnabled(true);
            SetProgress(1.0);
            var local = RefreshLocal();
            SetBadge("UP TO DATE", "#14532d", "#86efac");
            _statusLbl.Text = string.Format("Installed v{0} (build {1})", local.Version, local.Build);
            _updateBtn.Text = "REINSTALL";
            _updateBtn.SetEnabled(true);
            MessageBox.Show(this, string.Format("Forever Buster v{0} (build {1}) is ready!", local.Version, local.Build), AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void OnInstallError(string err)
        {
            _checkBtn.SetEnabled(true);
            _updateBtn.SetEnabled(true);
            SetProgress(0.0);
            SetBadge("ERROR", "#450a0a", "#fca5a5");
            _statusLbl.Text = "Install failed: " + err;
            MessageBox.Show(this, "Install failed:\n" + err, AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        private void RunUninstall()
        {
            string addonsDir = _addonsBox.Text.Trim();
            string target = string.IsNullOrEmpty(addonsDir) ? "" : Path.Combine(addonsDir, "Forever_Buster");
            if (string.IsNullOrEmpty(target) || !Directory.Exists(target))
            {
                RefreshLocal();
                return;
            }
            var confirm = MessageBox.Show(
                this,
                "Uninstall Forever Buster from your AddOns folder?\n(Your SavedVariables will not be deleted.)",
                AppName,
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question
            );
            if (confirm != DialogResult.Yes) return;

            try
            {
                Directory.Delete(target, true);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Uninstall failed:\n" + ex.Message, AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            SetProgress(0.0);
            var local = RefreshLocal();
            if (_manifest != null && !string.IsNullOrEmpty(GetString(_manifest, "version")))
            {
                OnManifest(_manifest, local);
            }
            else
            {
                SetBadge("NOT INSTALLED", "#1e3a8a", "#93c5fd");
                _statusLbl.Text = "Uninstalled";
                _updateBtn.Text = "INSTALL";
            }
            MessageBox.Show(this, "Forever Buster has been uninstalled.", AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void RunOnUi(Action action)
        {
            if (IsDisposed) return;
            try
            {
                if (InvokeRequired) BeginInvoke(action);
                else action();
            }
            catch
            {
            }
        }

        private static Dictionary<string, object> LoadConfig()
        {
            try
            {
                if (!File.Exists(ConfigPath)) return new Dictionary<string, object>();
                string raw = File.ReadAllText(ConfigPath, Encoding.UTF8);
                var ser = new JavaScriptSerializer();
                return ser.Deserialize<Dictionary<string, object>>(raw) ?? new Dictionary<string, object>();
            }
            catch
            {
                return new Dictionary<string, object>();
            }
        }

        private static void SaveConfig(string addonsDir)
        {
            try
            {
                Directory.CreateDirectory(ConfigDir);
                var ser = new JavaScriptSerializer();
                string json = ser.Serialize(new Dictionary<string, object> { { "addons_dir", addonsDir } });
                File.WriteAllText(ConfigPath, json, Encoding.UTF8);
            }
            catch
            {
            }
        }

        private static string DetectWowAddonsDir()
        {
            var candidates = new List<string>();
            string[] regPaths =
            {
                @"SOFTWARE\WOW6432Node\Blizzard Entertainment\World of Warcraft",
                @"SOFTWARE\Blizzard Entertainment\World of Warcraft"
            };
            foreach (string regPath in regPaths)
            {
                try
                {
                    using (var key = Registry.LocalMachine.OpenSubKey(regPath))
                    {
                        if (key != null)
                        {
                            object val = key.GetValue("InstallPath");
                            if (val != null) candidates.Add(val.ToString());
                        }
                    }
                }
                catch
                {
                }
            }

            foreach (string drive in new[] { "C:\\", "D:\\", "E:\\" })
            {
                candidates.Add(Path.Combine(drive, "Program Files (x86)", "World of Warcraft"));
                candidates.Add(Path.Combine(drive, "Program Files", "World of Warcraft"));
                candidates.Add(Path.Combine(drive, "Games", "World of Warcraft"));
                candidates.Add(Path.Combine(drive, "World of Warcraft"));
            }

            string[] flavors = { "_forever_", "_classic_era_", "_classic_", "_anniversary_", "_retail_", "" };
            foreach (string baseDir in candidates)
            {
                if (string.IsNullOrWhiteSpace(baseDir) || !Directory.Exists(baseDir)) continue;
                foreach (string fl in flavors)
                {
                    string addons = string.IsNullOrEmpty(fl)
                        ? Path.Combine(baseDir, "Interface", "AddOns")
                        : Path.Combine(baseDir, fl, "Interface", "AddOns");
                    if (Directory.Exists(addons)) return addons;
                }
            }
            return "";
        }

        private static AddonInfo ReadLocalAddonInfo(string addonsDir)
        {
            if (string.IsNullOrWhiteSpace(addonsDir))
            {
                return new AddonInfo { Installed = false };
            }
            string tocPath = Path.Combine(addonsDir, "Forever_Buster", "Forever_Buster.toc");
            if (!File.Exists(tocPath))
            {
                return new AddonInfo { Installed = false };
            }

            string version = null;
            string build = null;
            foreach (string line in File.ReadAllLines(tocPath, Encoding.UTF8))
            {
                var mVer = Regex.Match(line, @"^\s*##\s*Version:\s*(.+?)\s*$");
                if (mVer.Success) version = mVer.Groups[1].Value;
                var mBld = Regex.Match(line, @"^\s*##\s*X-Build:\s*(.+?)\s*$");
                if (mBld.Success) build = mBld.Groups[1].Value;
            }
            return new AddonInfo
            {
                Installed = true,
                Version = string.IsNullOrEmpty(version) ? "1.0.0" : version,
                Build = string.IsNullOrEmpty(build) ? "0" : build
            };
        }

        private static Dictionary<string, object> FetchManifest(string url)
        {
            var req = WebRequest.Create(url);
            req.Timeout = 20000;
            var httpReq = req as HttpWebRequest;
            if (httpReq != null)
            {
                httpReq.UserAgent = "ForeverBusterUpdater/1.0";
                httpReq.ReadWriteTimeout = 20000;
            }
            using (var resp = req.GetResponse())
            using (var stream = resp.GetResponseStream())
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                string raw = reader.ReadToEnd().Trim();
                if (string.IsNullOrEmpty(raw)) return new Dictionary<string, object>();
                var ser = new JavaScriptSerializer();
                return ser.Deserialize<Dictionary<string, object>>(raw) ?? new Dictionary<string, object>();
            }
        }

        private static void InstallUpdate(string addonsDir, Dictionary<string, object> manifest, Action<double> progressCb)
        {
            string dlUrl = GetString(manifest, "download_url");
            string expectedSha = (GetString(manifest, "sha256") ?? "").Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(dlUrl))
            {
                throw new InvalidOperationException("Manifest is missing download_url.");
            }

            string tmpDir = Path.Combine(Path.GetTempPath(), "fb_updater_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpDir);
            try
            {
                string zipPath = Path.Combine(tmpDir, "release.zip");
                var req = WebRequest.Create(dlUrl);
                req.Timeout = 60000;
                var httpReq = req as HttpWebRequest;
                if (httpReq != null)
                {
                    httpReq.UserAgent = "ForeverBusterUpdater/1.0";
                    httpReq.ReadWriteTimeout = 60000;
                }

                using (var resp = req.GetResponse())
                using (var respStream = resp.GetResponseStream())
                using (var outFile = File.Create(zipPath))
                {
                    long total = resp.ContentLength;
                    long downloaded = 0;
                    var buffer = new byte[65536];
                    int read;
                    while ((read = respStream.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        outFile.Write(buffer, 0, read);
                        downloaded += read;
                        if (progressCb != null && total > 0)
                        {
                            progressCb(Math.Min(0.85, ((double)downloaded / total) * 0.85));
                        }
                    }
                }

                if (progressCb != null) progressCb(0.90);

                if (!string.IsNullOrEmpty(expectedSha))
                {
                    string actualSha;
                    using (var sha = SHA256.Create())
                    using (var fs = File.OpenRead(zipPath))
                    {
                        byte[] hashBytes = sha.ComputeHash(fs);
                        var sb = new StringBuilder(hashBytes.Length * 2);
                        foreach (byte b in hashBytes) sb.Append(b.ToString("x2"));
                        actualSha = sb.ToString();
                    }
                    if (!string.Equals(actualSha, expectedSha, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidDataException(string.Format(
                            "SHA-256 mismatch (expected {0}..., got {1}...).",
                            expectedSha.Substring(0, Math.Min(12, expectedSha.Length)),
                            actualSha.Substring(0, Math.Min(12, actualSha.Length))
                        ));
                    }
                }

                string extractDir = Path.Combine(tmpDir, "extracted");
                ZipFile.ExtractToDirectory(zipPath, extractDir);

                string srcAddon = Path.Combine(extractDir, "Forever_Buster");
                if (!Directory.Exists(srcAddon))
                {
                    if (File.Exists(Path.Combine(extractDir, "Forever_Buster.toc")))
                    {
                        srcAddon = extractDir;
                    }
                    else
                    {
                        throw new InvalidDataException("Zip does not contain a Forever_Buster folder.");
                    }
                }

                string destAddon = Path.Combine(addonsDir, "Forever_Buster");
                string backupAddon = Path.Combine(addonsDir, ".Forever_Buster_backup_" + Guid.NewGuid().ToString("N"));
                bool backedUp = false;
                if (Directory.Exists(destAddon))
                {
                    Directory.Move(destAddon, backupAddon);
                    backedUp = true;
                }

                try
                {
                    CopyDirectory(srcAddon, destAddon);
                    if (backedUp && Directory.Exists(backupAddon))
                    {
                        try { Directory.Delete(backupAddon, true); } catch { }
                    }
                }
                catch
                {
                    if (backedUp && Directory.Exists(backupAddon) && !Directory.Exists(destAddon))
                    {
                        try { Directory.Move(backupAddon, destAddon); } catch { }
                    }
                    throw;
                }

                if (progressCb != null) progressCb(1.0);
            }
            finally
            {
                try { Directory.Delete(tmpDir, true); } catch { }
            }
        }

        private static void CopyDirectory(string sourceDir, string destDir)
        {
            Directory.CreateDirectory(destDir);
            foreach (string file in Directory.GetFiles(sourceDir))
            {
                File.Copy(file, Path.Combine(destDir, Path.GetFileName(file)), true);
            }
            foreach (string subDir in Directory.GetDirectories(sourceDir))
            {
                CopyDirectory(subDir, Path.Combine(destDir, Path.GetFileName(subDir)));
            }
        }

        private static string GetString(Dictionary<string, object> dict, string key)
        {
            object val;
            if (dict != null && dict.TryGetValue(key, out val) && val != null)
            {
                return Convert.ToString(val);
            }
            return null;
        }

        [STAThread]
        private static void Main()
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)3072;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new UpdaterForm());
        }
    }
}
