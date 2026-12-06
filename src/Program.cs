using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("GitHub 直达")]
[assembly: AssemblyProduct("GitHub 直达")]
[assembly: AssemblyDescription("一键打开 github.com，并检测访问连通性")]
[assembly: AssemblyVersion("1.9.0.0")]
[assembly: AssemblyFileVersion("1.9.0.0")]

namespace GitHubPanel
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ApplicationExit += delegate { SessionLog.Delete(); };
            Application.Run(new PanelForm());
            SessionLog.Delete();
        }
    }

    internal sealed class PanelForm : Form
    {
        private const string GitHubUrl = "https://github.com";

        private static readonly string[] Hosts =
        {
            "github.com",
            "api.github.com",
            "raw.githubusercontent.com",
            "codeload.github.com"
        };

        private static readonly Color BgColor = Color.FromArgb(13, 17, 23);
        private static readonly Color LineColor = Color.FromArgb(35, 41, 49);
        private static readonly Color TextColor = Color.FromArgb(232, 238, 244);
        private static readonly Color SubColor = Color.FromArgb(139, 148, 158);
        private static readonly Color LinkColor = Color.FromArgb(88, 166, 255);
        private static readonly Color OkColor = Color.FromArgb(63, 185, 80);
        private static readonly Color BadColor = Color.FromArgb(248, 81, 73);
        private static readonly Color AccentColor = Color.FromArgb(35, 134, 54);
        private static readonly Color AccentHover = Color.FromArgb(46, 160, 67);

        private float _s;
        private readonly Label[] _dots = new Label[Hosts.Length];
        private readonly Label[] _times = new Label[Hosts.Length];
        private readonly bool[] _okState = new bool[Hosts.Length];
        private readonly System.Collections.Generic.List<int> _lineYs = new System.Collections.Generic.List<int>();
        private readonly bool _silent;
        private Label _verdict;
        private RoundButton _open;
        private Toggle _auto;
        private Toggle _autoUpdate;
        private Label _updateLink;
        private Toggle _startup;
        private Label _uninstall;
        private Panel _settingsPanel;
        private Panel _mainPanel;
        private Panel _repoPanel;
        private Label _settingsLink;
        private Label _repoLink;
        private int _settingsHeight;
        private int _mainHeight;
        private int _repoHeight;
        private int _page = PageMain;
        private int _width;
        private int _pad;
        private Control _host;
        private Label _refresh;
        private System.Windows.Forms.Timer _autoTimer;
        private int _done;
        private int _okCount;
        private int _fastest;
        private bool _autoOpenPref = true;
        private bool _autoUpdatePref = true;
        private bool _updateStarted;
        private bool _updating;
        private Color _updateColor = SubColor;

        public PanelForm()
        {
            _s = DetectScale();
            _silent = Array.IndexOf(Environment.GetCommandLineArgs(), "--no-open") > 0;
            _page = Array.IndexOf(Environment.GetCommandLineArgs(), "--settings") > 0 ? PageSettings : PageMain;
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--repo") > 0)
            {
                _page = PageRepo;
            }
            Log.Write("启动 v" + Updater.LocalVersion() + " scale=" + _s.ToString("0.##") +
                      (_silent ? " silent=1" : "") + " os=" + Environment.OSVersion.VersionString);
            LoadSettings();
            AutoScaleMode = AutoScaleMode.None;
            BuildUi();
            Shown += OnShown;
            KeyPreview = true;
            KeyDown += OnKeyDown;
        }

        private const string RegPath = "Software\\GitHubDirect";

        private void LoadSettings()
        {
            try
            {
                using (Microsoft.Win32.RegistryKey key =
                    Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RegPath))
                {
                    if (key == null)
                    {
                        Log.Write("设置：首次运行，使用默认值");
                        return;
                    }
                    _autoOpenPref = Convert.ToInt32(key.GetValue("AutoOpen", 1)) != 0;
                    _autoUpdatePref = Convert.ToInt32(key.GetValue("AutoUpdate", 1)) != 0;
                    Log.Write("设置：自动打开=" + _autoOpenPref + " 自动更新=" + _autoUpdatePref);
                    }
            }
            catch (Exception)
            {
            }
        }

        private void SaveSettings()
        {
            try
            {
                using (Microsoft.Win32.RegistryKey key =
                    Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RegPath))
                {
                    if (key == null)
                    {
                        return;
                    }
                    key.SetValue("AutoOpen", (_silent ? (_autoOpenPref ? 1 : 0) : (_auto.Checked ? 1 : 0)),
                        Microsoft.Win32.RegistryValueKind.DWord);
                    key.SetValue("AutoUpdate", _autoUpdatePref ? 1 : 0, Microsoft.Win32.RegistryValueKind.DWord);
                }
            }
            catch (Exception)
            {
            }
        }

        [DllImport("user32.dll")]
        private static extern uint GetDpiForSystem();

        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr hwnd);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        private void UseDarkTitleBar()
        {
            try
            {
                int on = 1;
                DwmSetWindowAttribute(Handle, 20, ref on, sizeof(int));
                DwmSetWindowAttribute(Handle, 19, ref on, sizeof(int));
            }
            catch (Exception)
            {
            }
        }

        private static float DetectScale()
        {
            try
            {
                uint dpi = GetDpiForSystem();
                if (dpi >= 96)
                {
                    return dpi / 96f;
                }
            }
            catch (Exception)
            {
            }
            return 1f;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            UseDarkTitleBar();
            float scale = _s;
            try
            {
                uint dpi = GetDpiForWindow(Handle);
                if (dpi >= 96)
                {
                    scale = dpi / 96f;
                }
            }
            catch (Exception)
            {
            }
            if (Math.Abs(scale - _s) > 0.01f)
            {
                _s = scale;
                RebuildUi();
            }
        }

        private void RebuildUi()
        {
            SuspendLayout();
            Control[] old = new Control[Controls.Count];
            Controls.CopyTo(old, 0);
            Controls.Clear();
            foreach (Control control in old)
            {
                control.Dispose();
            }
            BuildUi();
            ResumeLayout(true);
        }

        private int Px(int value)
        {
            return (int)Math.Round(value * _s);
        }

        private static Font MakeFont(float size, FontStyle style)
        {
            return new Font("Microsoft YaHei UI", size, style, GraphicsUnit.Point);
        }

private const int PageMain = 0;
        private const int PageSettings = 1;
        private const int PageRepo = 2;

        private void BuildUi()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            SuspendLayout();
            Controls.Clear();
            _lineYs.Clear();

            Text = "GitHub 直达";
            BackColor = BgColor;
            ForeColor = TextColor;
            Font = MakeFont(9.5f, FontStyle.Regular);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            MinimizeBox = true;
            StartPosition = FormStartPosition.CenterScreen;
            Icon = AppIcon.Value;

            _pad = Px(24);
            _width = Px(440);

            _mainPanel = NewPage();
            _settingsPanel = NewPage();
            _repoPanel = NewPage();

            BuildMainPage();
            BuildSettingsPage();
            BuildRepoPage();

            ShowPage(_page, true);
            ResumeLayout(false);
            PerformLayout();
        }

        private Panel NewPage()
        {
            Panel panel = new Panel();
            panel.BackColor = BgColor;
            panel.Location = new Point(0, 0);
            panel.Size = new Size(_width, Px(420));
            panel.Visible = false;
            Controls.Add(panel);
            return panel;
        }

        private void Host(Control control)
        {
            if (_host != null)
            {
                _host.Controls.Add(control);
            }
            else
            {
                Controls.Add(control);
            }
        }

        private Label NewPageBack()
        {
            Label back = NewLabel("← 返回", 9f, FontStyle.Regular, SubColor);
            back.BackColor = BgColor;
            back.Cursor = Cursors.Hand;
            back.Location = new Point(_pad, Px(10));
            back.Click += delegate { ShowPage(PageMain, false); };
            back.MouseEnter += delegate { back.ForeColor = LinkColor; };
            back.MouseLeave += delegate { back.ForeColor = SubColor; };
            Host(back);
            return back;
        }

        private void BuildMainPage()
        {
            _host = _mainPanel;
            int pad = _pad;
            int width = _width;

            Label title = NewLabel("GitHub", 21f, FontStyle.Bold, TextColor);
            title.Location = new Point(pad, Px(14));
            Host(title);
            int titleH = LabelHeight(title);
            int y = Px(14);

            _refresh = NewLabel("重新检测", 9f, FontStyle.Regular, SubColor);
            _refresh.AutoSize = false;
            _refresh.Size = new Size(Px(72), titleH);
            _refresh.TextAlign = ContentAlignment.MiddleRight;
            _refresh.Cursor = Cursors.Hand;
            _refresh.Location = new Point(width - pad - Px(72), y);
            _refresh.Click += delegate { StartCheck(); };
            _refresh.MouseEnter += delegate { _refresh.ForeColor = LinkColor; };
            _refresh.MouseLeave += delegate { _refresh.ForeColor = SubColor; };
            Host(_refresh);

            y += titleH + Px(16);
            int rowH = Math.Max(Px(34), TextRenderer.MeasureText("github.com", Font).Height + Px(12));

            for (int i = 0; i < Hosts.Length; i++)
            {
                int rowY = y + rowH * i;
                int labelH = rowH - Px(5);

                Label dot = NewLabel("\u25CF", 8f, FontStyle.Regular, SubColor);
                dot.AutoSize = false;
                dot.Size = new Size(Px(14), labelH);
                dot.TextAlign = ContentAlignment.MiddleLeft;
                dot.Location = new Point(pad, rowY);
                _dots[i] = dot;
                Host(dot);

                Label name = NewLabel(Hosts[i], 9.5f, FontStyle.Regular, TextColor);
                name.AutoSize = false;
                name.Size = new Size(Px(228), labelH);
                name.TextAlign = ContentAlignment.MiddleLeft;
                name.Location = new Point(pad + Px(18), rowY);
                name.Cursor = Cursors.Hand;
                EventHandler nodeClick = delegate { OpenTarget(GitHubUrl, false); };
                name.Click += nodeClick;
                dot.Click += nodeClick;
                name.MouseEnter += delegate { name.ForeColor = LinkColor; };
                name.MouseLeave += delegate { name.ForeColor = TextColor; };
                Host(name);

                Label time = NewLabel("待检测", 9f, FontStyle.Regular, SubColor);
                time.AutoSize = false;
                time.Size = new Size(Px(96), labelH);
                time.TextAlign = ContentAlignment.MiddleRight;
                time.Location = new Point(width - pad - Px(96), rowY);
                time.Cursor = Cursors.Hand;
                time.Click += nodeClick;
                _times[i] = time;
                Host(time);

                _lineYs.Add(rowY + rowH - Px(3));
            }
            Invalidate();

            y += rowH * Hosts.Length + Px(14);

            _verdict = NewLabel("正在准备…", 9.5f, FontStyle.Regular, SubColor);
            _verdict.Location = new Point(pad, y);
            Host(_verdict);
            y += LabelHeight(_verdict) + Px(18);

            _open = new RoundButton();
            _open.Text = "打开 GitHub";
            _open.Font = MakeFont(11f, FontStyle.Bold);
            _open.FillColor = AccentColor;
            _open.HoverColor = AccentHover;
            _open.Radius = Px(8);
            _open.Location = new Point(pad, y);
            _open.Size = new Size(width - pad * 2, Px(48));
            _open.Click += delegate { OpenTarget(GitHubUrl, false); };
            Host(_open);
            AcceptButton = _open;

            y += _open.Height + Px(14);

            _repoLink = NewLabel("我的仓库", 8.5f, FontStyle.Regular, SubColor);
            _repoLink.BackColor = BgColor;
            _repoLink.Cursor = Cursors.Hand;
            _repoLink.Location = new Point(pad, y + Px(1));
            _repoLink.Click += delegate { ShowPage(PageRepo, false); };
            _repoLink.MouseEnter += delegate { _repoLink.ForeColor = LinkColor; };
            _repoLink.MouseLeave += delegate { _repoLink.ForeColor = SubColor; };
            Host(_repoLink);

            _settingsLink = NewLabel("设置", 8.5f, FontStyle.Regular, SubColor);
            _settingsLink.BackColor = BgColor;
            _settingsLink.AutoSize = false;
            _settingsLink.TextAlign = ContentAlignment.MiddleRight;
            _settingsLink.Size = new Size(Px(40), TextRenderer.MeasureText("设置", _settingsLink.Font).Height);
            _settingsLink.Location = new Point(width - pad - Px(40), y);
            _settingsLink.Cursor = Cursors.Hand;
            _settingsLink.Click += delegate { ShowPage(PageSettings, false); };
            _settingsLink.MouseEnter += delegate { _settingsLink.ForeColor = LinkColor; };
            _settingsLink.MouseLeave += delegate { _settingsLink.ForeColor = SubColor; };
            Host(_settingsLink);

            _mainHeight = Math.Max(_settingsLink.Bottom, _repoLink.Bottom) + Px(14);
            _mainPanel.Size = new Size(width, _mainHeight);
            _host = null;
        }

        private void BuildSettingsPage()
        {
            _host = _settingsPanel;
            int pad = _pad;
            int width = _width;

            Label back = NewPageBack();
            Label head = NewLabel("设置", 15f, FontStyle.Bold, TextColor);
            head.BackColor = BgColor;
            head.Location = new Point(pad, back.Bottom + Px(10));
            Host(head);

            int y = head.Bottom + Px(14);

            _auto = MakeToggle("启动时自动打开 GitHub", pad - Px(1), y, _autoOpenPref && !_silent);
            _auto.CheckedChanged += delegate { SaveSettings(); };

            y = _auto.Bottom + Px(8);

            _autoUpdate = MakeToggle("有网时自动更新", pad - Px(1), y, _autoUpdatePref);
            _autoUpdate.CheckedChanged += delegate
            {
                _autoUpdatePref = _autoUpdate.Checked;
                SaveSettings();
            };

            _updateLink = new Label();
            _updateLink.Font = MakeFont(8.5f, FontStyle.Regular);
            _updateLink.ForeColor = SubColor;
            _updateLink.BackColor = BgColor;
            _updateLink.AutoSize = false;
            _updateLink.TextAlign = ContentAlignment.MiddleRight;
            _updateLink.Size = new Size(Px(172), _autoUpdate.Height);
            _updateLink.Location = new Point(width - pad - Px(172), _autoUpdate.Top);
            _updateLink.Cursor = Cursors.Hand;
            _updateLink.Text = ShortVersion() + " · 检查更新";
            _updateLink.Click += delegate { StartUpdateCheck(true); };
            _updateLink.MouseEnter += delegate { _updateLink.ForeColor = LinkColor; };
            _updateLink.MouseLeave += delegate { _updateLink.ForeColor = _updateColor; };
            Host(_updateLink);

            y = _autoUpdate.Bottom + Px(8);

            _startup = MakeToggle("开机自动启动", pad - Px(1), y, Startup.Enabled);
            _startup.CheckedChanged += delegate
            {
                bool ok = Startup.SetEnabled(_startup.Checked);
                if (!ok)
                {
                    MessageBox.Show(this, "写注册表启动项失败，可能被安全软件拦截。", "设置失败",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    _startup.Checked = Startup.Enabled;
                }
            };

            _uninstall = new Label();
            _uninstall.Text = "卸载";
            _uninstall.Font = MakeFont(8.5f, FontStyle.Regular);
            _uninstall.ForeColor = SubColor;
            _uninstall.BackColor = BgColor;
            _uninstall.AutoSize = false;
            _uninstall.TextAlign = ContentAlignment.MiddleRight;
            _uninstall.Size = new Size(Px(52), _startup.Height);
            _uninstall.Location = new Point(width - pad - Px(52), _startup.Top);
            _uninstall.Cursor = Cursors.Hand;
            _uninstall.Click += delegate { Uninstall(); };
            _uninstall.MouseEnter += delegate { _uninstall.ForeColor = BadColor; };
            _uninstall.MouseLeave += delegate { _uninstall.ForeColor = SubColor; };
            Host(_uninstall);

            UpdateOpenButtonText();

            _settingsHeight = _startup.Bottom + Px(18);
            _settingsPanel.Size = new Size(width, _settingsHeight);
            _host = null;
        }

        private void BuildRepoPage()
        {
            _host = _repoPanel;
            int pad = _pad;

            Label back = NewPageBack();
            Label head = NewLabel("我的仓库", 15f, FontStyle.Bold, TextColor);
            head.BackColor = BgColor;
            head.Location = new Point(pad, back.Bottom + Px(10));
            Host(head);

            int y = head.Bottom + Px(16);

            AddEntry("仓库列表", "github.com · 打开 GitHub 首页，仓库、动态与代码都在这里",
                "https://github.com", ref y, false);
            AddEntry("LX Music 下载", "洛雪音乐助手 · 官方 GitHub Releases，免登录下载",
                "https://github.com/lyswhut/lx-music-desktop/releases", ref y, true);

            _repoHeight = y + Px(4);
            _repoPanel.Size = new Size(_width, _repoHeight);
            _host = null;
        }

        private void AddEntry(string text, string caption, string url, ref int y, bool direct)
        {
            Label head = NewLabel(text, 10.5f, FontStyle.Regular, TextColor);
            head.BackColor = BgColor;
            head.Cursor = Cursors.Hand;
            head.Location = new Point(_pad, y);
            head.Click += delegate { OpenTarget(url, direct); };
            head.MouseEnter += delegate { head.ForeColor = LinkColor; };
            head.MouseLeave += delegate { head.ForeColor = TextColor; };
            Host(head);

            Label cap = NewLabel(caption, 8.5f, FontStyle.Regular, SubColor);
            cap.BackColor = BgColor;
            cap.Cursor = Cursors.Hand;
            cap.Location = new Point(_pad, head.Bottom + Px(2));
            cap.Click += delegate { OpenTarget(url, direct); };
            cap.MouseEnter += delegate { head.ForeColor = LinkColor; };
            cap.MouseLeave += delegate { head.ForeColor = TextColor; };
            Host(cap);

            y = cap.Bottom + Px(18);
        }

        private void ShowPage(int page, bool initial)
        {
            _page = page;
            if (_mainPanel == null)
            {
                return;
            }

            _mainPanel.Visible = page == PageMain;
            _settingsPanel.Visible = page == PageSettings;
            _repoPanel.Visible = page == PageRepo;

            int height;
            if (page == PageMain)
            {
                height = _mainHeight;
            }
            else if (page == PageSettings)
            {
                height = _settingsHeight;
            }
            else
            {
                height = _repoHeight;
            }

            if (height > 0)
            {
                ClientSize = new Size(_width, height);
            }

            Invalidate();
            if (!initial)
            {
                Log.Write("页面：" + (page == PageMain ? "主页" : page == PageSettings ? "设置" : "我的仓库"));
            }
        }

        private Toggle MakeToggle(string text, int x, int y, bool value)
        {
            Toggle toggle = new Toggle();
            toggle.Text = text;
            toggle.Font = MakeFont(9f, FontStyle.Regular);
            toggle.ForeColor = SubColor;
            toggle.BackColor = BgColor;
            toggle.BoxSize = Px(15);
            toggle.FillColor = AccentColor;
            toggle.HoverColor = AccentHover;
            Size textSize = TextRenderer.MeasureText(text, toggle.Font);
            toggle.Size = new Size(
                toggle.BoxSize + Px(9) + textSize.Width + Px(2),
                Math.Max(toggle.BoxSize + Px(8), textSize.Height + Px(6)));
            toggle.Location = new Point(x, y);
            toggle.Checked = value;
            Host(toggle);
            return toggle;
        }

        private void UpdateOpenButtonText()
        {
            if (_open != null)
            {
                _open.Text = "打开 GitHub";
            }
        }

        private static string ShortVersion()
        {
            string[] parts = Updater.LocalVersion().Split('.');
            int count = Math.Min(3, parts.Length);
            return "v" + string.Join(".", parts, 0, count);
        }

        private void SetUpdateState(string text, Color color)
        {
            _updateColor = color;
            if (_updateLink == null)
            {
                return;
            }
            _updateLink.Text = text;
            _updateLink.ForeColor = color;
        }

        private void StartUpdateCheck(bool manual)
        {
            if (_updating || _updateLink == null)
            {
                return;
            }

            string manifest = Updater.ManifestUrl();
            string repo = manifest == null ? Updater.Repo() : null;
            if (manifest == null && repo == null)
            {
                Log.Write("更新：未配置更新源");
                if (manual)
                {
                    SetUpdateState("未配置更新源", SubColor);
                }
                return;
            }

            _updating = true;
            SetUpdateState("检查中…", SubColor);
            Log.Write("更新：检查 " + (manifest != null ? manifest : "GitHub Releases " + repo));

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    UpdateInfo info = manifest != null ? Updater.Fetch(manifest) : Updater.FetchRelease(repo);
                    if (!Updater.IsNewer(info.Version, Updater.LocalVersion()))
                    {
                        Log.Write("更新：已是最新 " + info.Version);
                        Post(delegate
                        {
                            _updating = false;
                            SetUpdateState(ShortVersion() + " · 已是最新", SubColor);
                        });
                        return;
                    }

                    Post(delegate { SetUpdateState("发现 v" + info.Version + "，更新中…", OkColor); });
                    Log.Write("更新：发现新版本 " + info.Version + "，开始下载 " + info.Url);

                    string error;
                    string package = Updater.DownloadPackage(info, out error);
                    if (package == null)
                    {
                        Log.Write("更新：下载失败 " + error);
                        Post(delegate
                        {
                            _updating = false;
                            SetUpdateState("更新失败：" + error, BadColor);
                        });
                        return;
                    }

                    Post(delegate
                    {
                        try
                        {
                            Updater.ApplyAndRestart(package);
                        }
                        catch (Exception ex)
                        {
                            Log.Write("更新：替换失败 " + ex.Message);
                            _updating = false;
                            SetUpdateState("替换失败，请手动下载", BadColor);
                            return;
                        }
                        Log.Write("更新：替换成功，重启新版本");
                        Application.Exit();
                    });
                }
                catch (Exception ex)
                {
                    Log.Write("更新：检查异常 " + ex.Message);
                    Post(delegate
                    {
                        _updating = false;
                        if (manual)
                        {
                            SetUpdateState("检查失败，点此重试", BadColor);
                        }
                        else
                        {
                            SetUpdateState(ShortVersion() + " · 检查更新", SubColor);
                        }
                    });
                }
            });
        }

        private static int LabelHeight(Label label)
        {
            return TextRenderer.MeasureText(label.Text, label.Font).Height;
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            Log.Write("退出");
            SessionLog.Delete();
            base.OnFormClosed(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (_page != PageMain || _lineYs.Count == 0)
            {
                return;
            }
            using (Pen pen = new Pen(LineColor))
            {
                foreach (int y in _lineYs)
                {
                    e.Graphics.DrawLine(pen, Px(24), y, ClientSize.Width - Px(24), y);
                }
            }
        }

        private Label NewLabel(string text, float size, FontStyle style, Color color)
        {
            Label label = new Label();
            label.Text = text;
            label.Font = MakeFont(size, style);
            label.ForeColor = color;
            label.BackColor = BgColor;
            label.AutoSize = true;
            return label;
        }

        private void AddLink(string text, string url, int x, int y, Font font, bool direct)
        {
            Label link = NewLabel(text, font.Size, FontStyle.Regular, SubColor);
            link.Font = font;
            link.Cursor = Cursors.Hand;
            link.Location = new Point(x, y);
            link.Click += delegate { OpenTarget(url, direct); };
            link.MouseEnter += delegate { link.ForeColor = LinkColor; };
            link.MouseLeave += delegate { link.ForeColor = SubColor; };
            Host(link);
        }

        /// <summary>所有入口一律直连原站，不经过任何翻译网关。</summary>
        private void OpenTarget(string url, bool direct)
        {
            Log.Write("打开请求 " + url + "（直连）");
            OpenUrl(url, null);
        }

        /// <summary>卸载：清设置、清启动项、删日志，最后让 cmd 在进程退出后删掉 exe 自己。</summary>
        private void Uninstall()
        {
            DialogResult answer = MessageBox.Show(this,
                "确定卸载 GitHub 直达？\n\n会删除注册表设置、开机启动项、日志文件和程序本身，删除后无法恢复。",
                "卸载", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (answer != DialogResult.OK)
            {
                return;
            }

            Log.Write("用户确认卸载");
            string exe = Application.ExecutablePath;
            string logDir = Log.DirectoryPath;

            try
            {
                Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(RegPath, false);
            }
            catch (Exception)
            {
            }
            Startup.SetEnabled(false);
            Log.Write("卸载：已清理注册表与启动项");

            try
            {
                string script = "/c ping -n 3 127.0.0.1 >nul & del /f /q \"" + exe + "\"";
                if (!string.IsNullOrEmpty(logDir))
                {
                    script += " & rmdir /s /q \"" + logDir + "\"";
                }
                ProcessStartInfo start = new ProcessStartInfo("cmd.exe", script);
                start.WindowStyle = ProcessWindowStyle.Hidden;
                start.CreateNoWindow = true;
                start.UseShellExecute = false;
                Process.Start(start);
            }
            catch (Exception ex)
            {
                Log.Write("卸载：删除程序文件失败 " + ex.Message);
                MessageBox.Show(this, "程序文件删除失败，请手动删除：" + exe, "卸载",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }

            Close();
        }

        private void OnShown(object sender, EventArgs e)
        {
            Updater.CleanupOld();
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--selftest") > 0)
            {
                RunSelfTest();
                Close();
                return;
            }
            StartCheck();
            ThreadPool.QueueUserWorkItem(delegate { Route.Refresh(); });
            if (_auto.Checked)
            {
                _autoTimer = new System.Windows.Forms.Timer();
                _autoTimer.Interval = 400;
                int ticks = 0;
                _autoTimer.Tick += delegate
                {
                    ticks++;
                    if (!Route.Ready && ticks < 8)
                    {
                        return;
                    }
                    _autoTimer.Stop();
                    _autoTimer.Dispose();
                    _autoTimer = null;
                    OpenTarget(GitHubUrl, false);
                };
                _autoTimer.Start();
            }
        }

        private void RunSelfTest()
        {
            Log.Write("自检：主页 " + ClientSize.Width + "x" + ClientSize.Height);
            ShowPage(PageSettings, false);
            Log.Write("自检：设置 " + ClientSize.Width + "x" + ClientSize.Height +
                      " 可见=" + _settingsPanel.Visible + " 主页可见=" + _mainPanel.Visible);
            ShowPage(PageRepo, false);
            Log.Write("自检：仓库 " + ClientSize.Width + "x" + ClientSize.Height +
                      " 可见=" + _repoPanel.Visible + " 设置可见=" + _settingsPanel.Visible);
            ShowPage(PageMain, false);
            Log.Write("自检：回主页 " + ClientSize.Width + "x" + ClientSize.Height +
                      " 可见=" + _mainPanel.Visible);
            Log.Write("自检结束");
            Route.Refresh();
            Log.Write("自检：最优路径=" + (Route.Ip() == null ? "系统解析" : Route.Ip()) +
                      " 延迟=" + Route.LastMs());
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--releasetest") > 0)
            {
                string repo = Updater.Repo();
                Log.Write("自检：更新源 repo=" + (repo == null ? "未配置" : repo));
                if (repo != null)
                {
                    try
                    {
                        UpdateInfo info = Updater.FetchRelease(repo);
                        Log.Write("自检：release 版本=" + info.Version + " 地址=" + info.Url +
                                  " sha256=" + (info.Sha256 == null ? "无" : info.Sha256) +
                                  " 是否为新版=" + Updater.IsNewer(info.Version, Updater.LocalVersion()));
                    }
                    catch (Exception ex)
                    {
                        Log.Write("自检：release 读取失败 " + ex.Message);
                    }
                }
            }
        }

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape)
            {
                if (_page != PageMain)
                {
                    ShowPage(PageMain, false);
                    return;
                }
                Close();
            }
        }

        private void StartCheck()
        {
            Log.Write("连通性检测开始");
            _done = 0;
            _okCount = 0;
            _fastest = int.MaxValue;
            _verdict.ForeColor = SubColor;
            _verdict.Text = "正在检测连通性…";
            for (int i = 0; i < Hosts.Length; i++)
            {
                _okState[i] = false;
                _dots[i].ForeColor = SubColor;
                _times[i].ForeColor = SubColor;
                _times[i].Text = "检测中";
            }
            for (int i = 0; i < Hosts.Length; i++)
            {
                int index = i;
                ThreadPool.QueueUserWorkItem(delegate
                {
                    string error;
                    int ms = TcpPing(Hosts[index], 443, 3000, out error);
                    Post(delegate { ApplyResult(index, ms, error); });
                });
            }
        }

        private void Post(MethodInvoker action)
        {
            if (IsDisposed || !IsHandleCreated)
            {
                return;
            }
            try
            {
                BeginInvoke(action);
            }
            catch (ObjectDisposedException)
            {
            }
            catch (InvalidOperationException)
            {
            }
        }

        private void ApplyResult(int index, int ms, string error)
        {
            if (ms >= 0)
            {
                _okState[index] = true;
                _okCount++;
                if (ms < _fastest)
                {
                    _fastest = ms;
                }
                Log.Write("  " + Hosts[index] + " ok " + ms + "ms");
                _dots[index].ForeColor = OkColor;
                _times[index].ForeColor = Color.FromArgb(200, 208, 218);
                _times[index].Text = ms + " ms";
            }
            else
            {
                Log.Write("  " + Hosts[index] + " fail " + error);
                _dots[index].ForeColor = BadColor;
                _times[index].ForeColor = BadColor;
                _times[index].Text = string.IsNullOrEmpty(error) ? "失败" : error;
            }

            _done++;
            if (_done >= Hosts.Length)
            {
                UpdateVerdict();
                if (!_updateStarted && _okCount > 0 && _autoUpdate != null && _autoUpdate.Checked)
                {
                    _updateStarted = true;
                    StartUpdateCheck(false);
                }
            }
        }

        private void UpdateVerdict()
        {
            Log.Write("检测完成：可达 " + _okCount + "/" + Hosts.Length);
            if (_okState[0])
            {
                _verdict.ForeColor = OkColor;
                if (_okCount == Hosts.Length)
                {
                    _verdict.Text = "连接正常 · 最快 " + _fastest + " ms";
                }
                else
                {
                    _verdict.Text = "github.com 可达 · 部分子域较慢，仍可正常使用";
                }
            }
            else
            {
                _verdict.ForeColor = BadColor;
                _verdict.Text = "github.com 暂不可达，请检查网络后点“重新检测”";
            }
        }

        private void OpenUrl(string url, string exePath)
        {
            if (exePath == null)
            {
                exePath = Browser.EdgePath();
            }

            if (exePath != null)
            {
                try
                {
                    ProcessStartInfo start = new ProcessStartInfo(exePath);
                    start.Arguments = BuildArgs(url);
                    start.UseShellExecute = false;
                    Process.Start(start);
                    return;
                }
                catch (Exception)
                {
                }
            }

            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception)
            {
                try
                {
                    Process.Start(url);
                }
                catch (Exception)
                {
                }
            }
        }

        /// <summary>Edge 未运行时把 github.com 钉到实测最快的 IP；已运行则只能走系统解析。</summary>
        private static string BuildArgs(string url)
        {
            string ip = Route.Ip();
            if (ip == null || !IsEdgeRunning())
            {
                if (ip != null)
                {
                    Log.Write("打开：走最快 IP " + ip);
                    return "--host-resolver-rules=\"MAP github.com " + ip + "\" \"" + url + "\"";
                }
                Log.Write("打开：系统解析（未测到可用 IP）");
                return "\"" + url + "\"";
            }

            Log.Write("打开：Edge 已在运行，按系统解析；备选 IP " + ip);
            return "\"" + url + "\"";
        }

        private static bool IsEdgeRunning()
        {
            try
            {
                return Process.GetProcessesByName("msedge").Length > 0;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static int TcpPing(string host, int port, int timeoutMs, out string error)
        {
            error = null;
            Stopwatch watch = Stopwatch.StartNew();
            TcpClient client = new TcpClient();
            try
            {
                IAsyncResult ar = client.BeginConnect(host, port, null, null);
                if (!ar.AsyncWaitHandle.WaitOne(timeoutMs, false))
                {
                    error = "超时";
                    return -1;
                }
                client.EndConnect(ar);
                watch.Stop();
                return (int)watch.ElapsedMilliseconds;
            }
            catch (SocketException ex)
            {
                error = ex.SocketErrorCode == SocketError.HostNotFound ? "解析失败" : "失败";
                return -1;
            }
            catch (Exception)
            {
                error = "失败";
                return -1;
            }
            finally
            {
                try
                {
                    client.Close();
                }
                catch (Exception)
                {
                }
            }
        }
    }

    /// <summary>最优路径：解析 github.com 的全部 IPv4，逐个测 443，取最快并对它复测一次确认稳定。</summary>
    internal static class Route
    {
        private static readonly object Gate = new object();
        private static string _ip;
        private static int _ms = -1;
        private static bool _ready;

        public static bool Ready
        {
            get
            {
                lock (Gate)
                {
                    return _ready;
                }
            }
        }

        public static string Ip()
        {
            lock (Gate)
            {
                return _ip;
            }
        }

        public static int LastMs()
        {
            lock (Gate)
            {
                return _ms;
            }
        }

        public static void Refresh()
        {
            string best = null;
            int bestMs = -1;

            try
            {
                IPAddress[] all = Dns.GetHostAddresses("github.com");
                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i].AddressFamily != AddressFamily.InterNetwork)
                    {
                        continue;
                    }

                    string ip = all[i].ToString();
                    int ms = Probe(ip, 1200);
                    if (ms >= 0 && !TlsOk(ip))
                    {
                        Log.Write("线路：github.com/" + ip + " " + ms + " ms 但 TLS 校验未过，跳过");
                        continue;
                    }
                    Log.Write("线路：github.com/" + ip + (ms < 0 ? " 不可用" : " " + ms + " ms"));
                    if (ms >= 0 && (bestMs < 0 || ms < bestMs))
                    {
                        best = ip;
                        bestMs = ms;
                    }
                }

                if (best != null)
                {
                    int again = Probe(best, 1200);
                    if (again < 0)
                    {
                        Log.Write("线路：复测 " + best + " 抖动，回退系统解析");
                        best = null;
                        bestMs = -1;
                    }
                    else
                    {
                        bestMs = again;
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Write("线路：解析失败 " + ex.Message);
                best = null;
                bestMs = -1;
            }

            lock (Gate)
            {
                _ip = best;
                _ms = bestMs;
                _ready = true;
            }

            Log.Write("最优路径：" + (best == null
                ? "系统默认解析（没有更快的可用 IP）"
                : best + "（" + bestMs + " ms，已复测）"));
        }

        /// <summary>TLS + SNI 校验：证书主体必须真的是 github.com，防止钉到劫持/代理的 IP。</summary>
        private static bool TlsOk(string ip)
        {
            TcpClient client = new TcpClient();
            try
            {
                client.Connect(ip, 443);
                using (System.Net.Security.SslStream ssl = new System.Net.Security.SslStream(
                    client.GetStream(), false, delegate { return true; }))
                {
                    ssl.AuthenticateAsClient("github.com", null, (System.Security.Authentication.SslProtocols)3072, false);
                    string subject = ssl.RemoteCertificate.Subject;
                    bool ok = subject != null &&
                              subject.IndexOf("github.com", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!ok)
                    {
                        Log.Write("线路：TLS 证书主体 " + subject);
                    }
                    return ok;
                }
            }
            catch (Exception ex)
            {
                Log.Write("线路：TLS 失败 " + ex.Message +
                          (ex.InnerException == null ? "" : " / " + ex.InnerException.Message));
                return false;
            }
            finally
            {
                try
                {
                    client.Close();
                }
                catch (Exception)
                {
                }
            }
        }

        private static int Probe(string host, int timeoutMs)
        {
            Stopwatch watch = Stopwatch.StartNew();
            TcpClient client = new TcpClient();
            try
            {
                IAsyncResult ar = client.BeginConnect(host, 443, null, null);
                if (!ar.AsyncWaitHandle.WaitOne(timeoutMs, false))
                {
                    return -1;
                }
                client.EndConnect(ar);
                watch.Stop();
                return (int)watch.ElapsedMilliseconds;
            }
            catch (Exception)
            {
                return -1;
            }
            finally
            {
                try
                {
                    client.Close();
                }
                catch (Exception)
                {
                }
            }
        }
    }

    internal sealed class RoundButton : Button
    {
        private bool _hover;

        public RoundButton()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            BackColor = Color.Transparent;
            ForeColor = Color.White;
            Cursor = Cursors.Hand;
            Radius = 6;
        }

        public int Radius { get; set; }

        public Color FillColor { get; set; }

        public Color HoverColor { get; set; }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color fill = _hover ? HoverColor : FillColor;
            Rectangle rect = new Rectangle(0, 0, Width - 1, Height - 1);
            int radius = Math.Min(Radius, Math.Min(rect.Width, rect.Height) / 2);
            using (GraphicsPath path = RoundPath(rect, radius))
            using (SolidBrush brush = new SolidBrush(fill))
            {
                g.FillPath(brush, path);
            }
            TextRenderer.DrawText(
                g, Text, Font, ClientRectangle, ForeColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine);
        }

        private static GraphicsPath RoundPath(Rectangle rect, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int d = radius * 2;
            if (d <= 0)
            {
                path.AddRectangle(rect);
                return path;
            }
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    internal sealed class Toggle : Control
    {
        private bool _checked;
        private bool _hover;

        public Toggle()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                ControlStyles.Selectable, true);
            Cursor = Cursors.Hand;
            TabStop = true;
            BoxSize = 15;
        }

        public event EventHandler CheckedChanged;

        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked == value)
                {
                    return;
                }
                _checked = value;
                Invalidate();
                if (CheckedChanged != null)
                {
                    CheckedChanged(this, EventArgs.Empty);
                }
            }
        }

        public Color FillColor { get; set; }

        public Color HoverColor { get; set; }

        public int BoxSize { get; set; }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnClick(EventArgs e)
        {
            Checked = !Checked;
            base.OnClick(e);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            return keyData == Keys.Space || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space)
            {
                Checked = !Checked;
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush background = new SolidBrush(BackColor))
            {
                g.FillRectangle(background, ClientRectangle);
            }

            int box = Math.Max(10, BoxSize);
            Rectangle rect = new Rectangle(0, (Height - box) / 2, box, box);
            using (GraphicsPath path = RoundPath(rect, Math.Max(2, box / 4)))
            {
                if (Checked)
                {
                    using (SolidBrush brush = new SolidBrush(_hover ? HoverColor : FillColor))
                    {
                        g.FillPath(brush, path);
                    }
                }
                else
                {
                    Color border = _hover ? Color.FromArgb(122, 130, 140) : Color.FromArgb(70, 77, 86);
                    using (Pen pen = new Pen(border, Math.Max(1f, box / 12f)))
                    {
                        g.DrawPath(pen, path);
                    }
                }
            }

            if (Checked)
            {
                using (Pen pen = new Pen(Color.White, Math.Max(1.6f, box / 9f)))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    g.DrawLines(pen, new PointF[]
                    {
                        new PointF(box * 0.27f, box * 0.53f),
                        new PointF(box * 0.44f, box * 0.70f),
                        new PointF(box * 0.75f, box * 0.33f)
                    });
                }
            }

            int textX = box + Math.Max(6, box / 2);
            TextRenderer.DrawText(
                g, Text, Font, new Rectangle(textX, 0, Math.Max(0, Width - textX), Height), ForeColor,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left |
                TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        }

        private static GraphicsPath RoundPath(Rectangle rect, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int d = radius * 2;
            if (d <= 0)
            {
                path.AddRectangle(rect);
                return path;
            }
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    internal static class Browser
    {
        private static bool _resolved;
        private static string _edge;
        private static bool _quarkResolved;
        private static string _quark;

        /// <summary>定位 Microsoft Edge；找不到返回 null。</summary>
        public static string EdgePath()
        {
            if (_resolved)
            {
                return _edge;
            }
            _resolved = true;

            string[] candidates = new string[]
            {
                Combine(Environment.SpecialFolder.ProgramFilesX86, @"Microsoft\Edge\Application\msedge.exe"),
                Combine(Environment.SpecialFolder.ProgramFiles, @"Microsoft\Edge\Application\msedge.exe"),
                Combine(Environment.SpecialFolder.LocalApplicationData, @"Microsoft\Edge\Application\msedge.exe")
            };

            foreach (string path in candidates)
            {
                if (IsFile(path))
                {
                    _edge = path;
                    return _edge;
                }
            }

            string registered = FromRegistry(false);
            if (registered == null)
            {
                registered = FromRegistry(true);
            }
            _edge = registered;
            return _edge;
        }

        /// <summary>定位夸克浏览器；没装返回 null。</summary>
        public static string QuarkPath()
        {
            if (_quarkResolved)
            {
                return _quark;
            }
            _quarkResolved = true;

            string[] candidates = new string[]
            {
                Combine(Environment.SpecialFolder.LocalApplicationData, @"Quark\Application\QuarkPC.exe"),
                Combine(Environment.SpecialFolder.LocalApplicationData, @"Quark\QuarkPC.exe"),
                Combine(Environment.SpecialFolder.LocalApplicationData, @"Quark\Application\Quark.exe"),
                Combine(Environment.SpecialFolder.ProgramFiles, @"Quark\QuarkPC.exe"),
                Combine(Environment.SpecialFolder.ProgramFilesX86, @"Quark\QuarkPC.exe"),
                Combine(Environment.SpecialFolder.ProgramFiles, @"Quark\Application\QuarkPC.exe")
            };

            foreach (string path in candidates)
            {
                if (IsFile(path))
                {
                    _quark = path;
                    return _quark;
                }
            }

            string[] keys = new string[]
            {
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\QuarkPC.exe",
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\Quark.exe",
                @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\App Paths\QuarkPC.exe"
            };

            foreach (string keyPath in keys)
            {
                string found = ReadAppPath(Microsoft.Win32.Registry.CurrentUser, keyPath);
                if (found == null)
                {
                    found = ReadAppPath(Microsoft.Win32.Registry.LocalMachine, keyPath);
                }
                if (found != null)
                {
                    _quark = found;
                    return _quark;
                }
            }
            return null;
        }

        private static string ReadAppPath(Microsoft.Win32.RegistryKey root, string path)
        {
            try
            {
                using (Microsoft.Win32.RegistryKey key = root.OpenSubKey(path))
                {
                    if (key == null)
                    {
                        return null;
                    }
                    string value = key.GetValue(null) as string;
                    return IsFile(value) ? value : null;
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static string Combine(Environment.SpecialFolder folder, string tail)
        {
            try
            {
                string root = Environment.GetFolderPath(folder);
                if (string.IsNullOrEmpty(root))
                {
                    return null;
                }
                return System.IO.Path.Combine(root, tail);
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static bool IsFile(string path)
        {
            try
            {
                return !string.IsNullOrEmpty(path) && System.IO.File.Exists(path);
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static string FromRegistry(bool currentUser)
        {
            string[] paths = new string[]
            {
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\msedge.exe",
                @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\App Paths\msedge.exe"
            };

            foreach (string path in paths)
            {
                try
                {
                    using (Microsoft.Win32.RegistryKey key = currentUser
                        ? Microsoft.Win32.Registry.CurrentUser.OpenSubKey(path)
                        : Microsoft.Win32.Registry.LocalMachine.OpenSubKey(path))
                    {
                        if (key == null)
                        {
                            continue;
                        }
                        string value = key.GetValue(null) as string;
                        if (IsFile(value))
                        {
                            return value;
                        }
                    }
                }
                catch (Exception)
                {
                }
            }
            return null;
        }
    }

    /// <summary>
    /// 会话日志：写在 exe 同目录的「运行日志.log」，只记本次运行的启动后操作，
    /// 正常退出时自动删除；进程被强杀时才会残留，下次启动会先清空再写。
    /// </summary>
    internal static class SessionLog
    {
        private const string FileName = "运行日志.log";
        private static readonly object Gate = new object();
        private static string _path;
        private static bool _resolved;
        private static bool _started;
        private static bool _off;

        public static string Path
        {
            get
            {
                if (!_resolved)
                {
                    _resolved = true;
                    try
                    {
                        string dir = System.IO.Path.GetDirectoryName(Application.ExecutablePath);
                        if (!string.IsNullOrEmpty(dir))
                        {
                            _path = System.IO.Path.Combine(dir, FileName);
                        }
                    }
                    catch (Exception)
                    {
                        _path = null;
                    }
                }
                return _path;
            }
        }

        public static void Write(string message)
        {
            if (_off)
            {
                return;
            }

            string path = Path;
            if (path == null)
            {
                _off = true;
                return;
            }

            lock (Gate)
            {
                try
                {
                    if (!_started)
                    {
                        _started = true;
                        if (File.Exists(path))
                        {
                            File.Delete(path);
                        }
                    }
                    File.AppendAllText(path,
                        DateTime.Now.ToString("HH:mm:ss") + "  " + message + Environment.NewLine,
                        new System.Text.UTF8Encoding(false));
                }
                catch (Exception)
                {
                    // 目录只读（比如放在 Program Files）就放弃会话日志，不影响主程序
                    _off = true;
                }
            }
        }

        public static void Delete()
        {
            string path = Path;
            if (path == null)
            {
                return;
            }
            lock (Gate)
            {
                try
                {
                    if (File.Exists(path))
                    {
                        File.Delete(path);
                    }
                }
                catch (Exception)
                {
                }
                _started = false;
            }
        }
    }

    /// <summary>写日志：%LOCALAPPDATA%\GitHubDirect\github-direct.log，超过 512 KB 自动重开一个。</summary>
    internal static class Log
    {
        private const long MaxBytes = 512 * 1024;
        private static readonly object Gate = new object();
        private static bool _broken;

        public static string FilePath()
        {
            string dir = DirectoryPath;
            if (string.IsNullOrEmpty(dir))
            {
                return null;
            }
            return System.IO.Path.Combine(dir, "github-direct.log");
        }

        public static string DirectoryPath
        {
            get
            {
                try
                {
                    string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                    if (string.IsNullOrEmpty(root))
                    {
                        return null;
                    }
                    return System.IO.Path.Combine(root, "GitHubDirect");
                }
                catch (Exception)
                {
                    return null;
                }
            }
        }

        /// <summary>日志：只在本次运行期间存在，程序正常退出时整份删除。</summary>
        public static void Delete()
        {
            string path = FilePath();
            if (path == null)
            {
                return;
            }

            lock (Gate)
            {
                try
                {
                    if (File.Exists(path))
                    {
                        File.Delete(path);
                    }
                    string old = path + ".old";
                    if (File.Exists(old))
                    {
                        File.Delete(old);
                    }
                    string dir = System.IO.Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                    {
                        if (Directory.GetFileSystemEntries(dir).Length == 0)
                        {
                            Directory.Delete(dir);
                        }
                    }
                }
                catch (Exception)
                {
                }
                _broken = false;
            }
        }

        /// <summary>新一次运行开始前清掉上次残留（异常退出时才会留下）。</summary>
        public static void Reset()
        {
            Delete();
        }

        public static void Write(string message)
        {
            SessionLog.Write(message);
            string path = FilePath();
            if (path == null)
            {
                return;
            }

            lock (Gate)
            {
                if (_broken)
                {
                    return;
                }
                try
                {
                    string dir = System.IO.Path.GetDirectoryName(path);
                    if (!Directory.Exists(dir))
                    {
                        Directory.CreateDirectory(dir);
                    }

                    FileInfo info = new FileInfo(path);
                    if (info.Exists && info.Length > MaxBytes)
                    {
                        string old = path + ".old";
                        if (File.Exists(old))
                        {
                            File.Delete(old);
                        }
                        File.Move(path, old);
                    }

                    File.AppendAllText(path,
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + message + Environment.NewLine,
                        new System.Text.UTF8Encoding(false));
                }
                catch (Exception)
                {
                    _broken = true;
                }
            }
        }
    }

    /// <summary>开机启动项：HKCU\Software\Microsoft\Windows\CurrentVersion\Run。</summary>
    internal static class Startup
    {
        private const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "GitHubDirect";

        public static bool Enabled
        {
            get
            {
                try
                {
                    using (Microsoft.Win32.RegistryKey key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunPath))
                    {
                        return key != null && key.GetValue(ValueName) != null;
                    }
                }
                catch (Exception)
                {
                    return false;
                }
            }
        }

        public static bool SetEnabled(bool on)
        {
            try
            {
                using (Microsoft.Win32.RegistryKey key =
                    Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunPath))
                {
                    if (key == null)
                    {
                        return false;
                    }
                    if (on)
                    {
                        key.SetValue(ValueName, "\"" + Application.ExecutablePath + "\"",
                            Microsoft.Win32.RegistryValueKind.String);
                    }
                    else
                    {
                        key.DeleteValue(ValueName, false);
                    }
                }
                Log.Write("开机启动：" + (on ? "已开启" : "已关闭"));
                return true;
            }
            catch (Exception ex)
            {
                Log.Write("开机启动设置失败：" + ex.Message);
                return false;
            }
        }
    }

    internal static class AppIcon
    {
        private static Icon _icon;

        public static Icon Value
        {
            get
            {
                if (_icon == null)
                {
                    try
                    {
                        _icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                    }
                    catch (Exception)
                    {
                        _icon = null;
                    }
                }
                return _icon;
            }
        }
    }
}





