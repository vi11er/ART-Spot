using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace DetectorQALab
{
    internal sealed class GuiLaunchOptions
    {
        public string BaseUrl;
        public string UserDataFolder;
        public string ExePath;
        public bool OwnsServer;
        public bool LanActive;
        public List<string> LanUrls;
        public string ConfigDir;
        public string LogsDir;
        public int Port;

        public GuiLaunchOptions()
        {
            BaseUrl = "http://127.0.0.1:18760/";
            UserDataFolder = "";
            ExePath = "";
            OwnsServer = true;
            LanActive = false;
            LanUrls = new List<string>();
            ConfigDir = "";
            LogsDir = "";
            Port = 18760;
        }
    }

    internal static class GuiShell
    {
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE_OLD = 19;
        private const int DWMWA_CAPTION_COLOR = 35;
        private const int DWMWA_TEXT_COLOR = 36;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private static readonly Color BgColor = Color.FromArgb(18, 19, 28);
        private static Form _mainForm = null;
        private static Form _standForm = null;
        private static WebView2 _standWebView = null;
        private static MenuStrip _menuStrip = null;
        private static ContextMenuStrip _trayMenu = null;
        private static NotifyIcon _trayIcon = null;
        private static string _currentTheme = "dark";
        private static GuiLaunchOptions _opts = null;
        private static Icon _appIcon = null;

        private sealed class ThemePalette
        {
            public bool Dark;
            public int CaptionBgr;
            public int TextBgr;
            public Color MenuBg;
            public Color MenuFg;
            public Color MenuHover;
            public Color MenuBorder;
        }

        private sealed class ThemedMenuColorTable : ProfessionalColorTable
        {
            private readonly ThemePalette _p;

            public ThemedMenuColorTable(ThemePalette p)
            {
                _p = p;
                UseSystemColors = false;
            }

            public override Color MenuStripGradientBegin { get { return _p.MenuBg; } }
            public override Color MenuStripGradientEnd { get { return _p.MenuBg; } }
            public override Color ToolStripDropDownBackground { get { return _p.MenuBg; } }
            public override Color ImageMarginGradientBegin { get { return _p.MenuBg; } }
            public override Color ImageMarginGradientMiddle { get { return _p.MenuBg; } }
            public override Color ImageMarginGradientEnd { get { return _p.MenuBg; } }
            public override Color MenuBorder { get { return _p.MenuBorder; } }
            public override Color MenuItemBorder { get { return _p.MenuHover; } }
            public override Color MenuItemSelected { get { return _p.MenuHover; } }
            public override Color MenuItemSelectedGradientBegin { get { return _p.MenuHover; } }
            public override Color MenuItemSelectedGradientEnd { get { return _p.MenuHover; } }
            public override Color MenuItemPressedGradientBegin { get { return _p.MenuHover; } }
            public override Color MenuItemPressedGradientEnd { get { return _p.MenuHover; } }
            public override Color SeparatorDark { get { return _p.MenuBorder; } }
            public override Color SeparatorLight { get { return _p.MenuBorder; } }
        }

        private sealed class ThemedToolStripRenderer : ToolStripProfessionalRenderer
        {
            private readonly ThemePalette _p;

            public ThemedToolStripRenderer(ThemePalette p) : base(new ThemedMenuColorTable(p))
            {
                _p = p;
            }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                e.TextColor = _p.MenuFg;
                base.OnRenderItemText(e);
            }

            protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
            {
                e.ArrowColor = _p.MenuFg;
                base.OnRenderArrow(e);
            }
        }

        private static ThemePalette GetPalette(string theme)
        {
            ThemePalette p = new ThemePalette();
            p.Dark = true;
            p.CaptionBgr = 0x00121212;
            p.TextBgr = 0x00F6F4F3;
            p.MenuBg = Color.FromArgb(18, 18, 18);
            p.MenuFg = Color.FromArgb(243, 244, 246);
            p.MenuHover = Color.FromArgb(46, 44, 62);
            p.MenuBorder = Color.FromArgb(56, 56, 68);

            if (theme == "violet")
            {
                p.CaptionBgr = 0x001C1514;
                p.TextBgr = 0x00F7F1F0;
                p.MenuBg = Color.FromArgb(20, 21, 28);
                p.MenuFg = Color.FromArgb(240, 241, 247);
                p.MenuHover = Color.FromArgb(52, 46, 76);
                p.MenuBorder = Color.FromArgb(62, 56, 82);
            }
            else if (theme == "emerald")
            {
                p.CaptionBgr = 0x00131410;
                p.TextBgr = 0x00F2F5EE;
                p.MenuBg = Color.FromArgb(16, 20, 19);
                p.MenuFg = Color.FromArgb(238, 245, 242);
                p.MenuHover = Color.FromArgb(36, 58, 50);
                p.MenuBorder = Color.FromArgb(48, 68, 60);
            }
            else if (theme == "ocean")
            {
                p.CaptionBgr = 0x001D1510;
                p.TextBgr = 0x00FBF4EE;
                p.MenuBg = Color.FromArgb(16, 21, 29);
                p.MenuFg = Color.FromArgb(238, 244, 251);
                p.MenuHover = Color.FromArgb(38, 56, 78);
                p.MenuBorder = Color.FromArgb(48, 66, 88);
            }
            else if (theme == "slate")
            {
                p.CaptionBgr = 0x002B201A;
                p.TextBgr = 0x00F7F2EE;
                p.MenuBg = Color.FromArgb(26, 32, 43);
                p.MenuFg = Color.FromArgb(238, 242, 247);
                p.MenuHover = Color.FromArgb(50, 62, 82);
                p.MenuBorder = Color.FromArgb(62, 74, 94);
            }
            else if (theme == "light")
            {
                p.Dark = false;
                p.CaptionBgr = 0x00F6F4F3;
                p.TextBgr = 0x00271811;
                p.MenuBg = Color.FromArgb(243, 244, 246);
                p.MenuFg = Color.FromArgb(17, 24, 39);
                p.MenuHover = Color.FromArgb(224, 228, 236);
                p.MenuBorder = Color.FromArgb(209, 213, 219);
            }
            return p;
        }

        public static bool IsWebView2Available()
        {
            try
            {
                string ver = CoreWebView2Environment.GetAvailableBrowserVersionString();
                return !string.IsNullOrEmpty(ver);
            }
            catch
            {
                return false;
            }
        }

        public static bool Run(GuiLaunchOptions opts)
        {
            if (opts == null) return false;
            _opts = opts;

            if (!IsWebView2Available())
            {
                AppLogger.Warn("GuiShell", "WebView2 Runtime не найден, переключение на внешний браузер");
                return false;
            }

            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                _appIcon = LoadAppIcon(opts.ExePath);
                Form mainForm = new Form();
                mainForm.Text = "ART Spot";
                mainForm.Width = 1420;
                mainForm.Height = 924;
                mainForm.MinimumSize = new Size(1024, 700);
                mainForm.StartPosition = FormStartPosition.CenterScreen;
                mainForm.BackColor = BgColor;
                if (_appIcon != null) mainForm.Icon = _appIcon;
                ApplyDarkTitleBar(mainForm);

                MenuStrip menu = BuildMenuStrip(opts, mainForm);
                WebView2 mainWv = CreateWebView(opts.BaseUrl, opts.UserDataFolder, opts.BaseUrl, _appIcon, false, mainForm);

                mainForm.MainMenuStrip = menu;
                mainForm.Controls.Add(mainWv);
                mainForm.Controls.Add(menu);
                mainWv.BringToFront();

                _menuStrip = menu;
                _mainForm = mainForm;

                CreateTrayIcon(opts, mainForm);
                ApplyThemeToMenus(_currentTheme);

                mainForm.FormClosed += delegate
                {
                    DisposeTrayIcon();
                    CloseStandWindow();
                    _mainForm = null;
                    _menuStrip = null;
                };

                AppLogger.Info("GuiShell", "Запуск нативного окна WinForms + WebView2" + (opts.OwnsServer ? "" : " (подключено к внешнему серверу)"));
                Application.Run(mainForm);
                return true;
            }
            catch (Exception ex)
            {
                DisposeTrayIcon();
                AppLogger.Error("GuiShell", "Ошибка GUI-оболочки WebView2: " + ex.Message);
                return false;
            }
        }

        private static MenuStrip BuildMenuStrip(GuiLaunchOptions opts, Form mainForm)
        {
            MenuStrip menu = new MenuStrip();
            menu.Dock = DockStyle.Top;
            menu.GripStyle = ToolStripGripStyle.Hidden;
            menu.Padding = new Padding(6, 2, 6, 2);

            ToolStripMenuItem mModes = new ToolStripMenuItem("Режимы");
            ToolStripMenuItem miOpenWeb = new ToolStripMenuItem("Открыть WEB UI в браузере");
            miOpenWeb.Click += delegate { OpenExternalUrl(opts.BaseUrl); };

            ToolStripMenuItem miOpenStandGui = new ToolStripMenuItem("Открыть окно стенда (GUI)");
            miOpenStandGui.Click += delegate { OpenOrFocusStandWindow(opts.BaseUrl + "stand", opts.UserDataFolder, opts.BaseUrl, _appIcon); };

            ToolStripMenuItem miOpenStandWeb = new ToolStripMenuItem("Открыть стенд в браузере");
            miOpenStandWeb.Click += delegate { OpenExternalUrl(opts.BaseUrl + "stand"); };

            ToolStripMenuItem miLaunchTui = new ToolStripMenuItem("Запустить TUI (консоль)");
            miLaunchTui.Click += delegate { LaunchTuiConsole(opts, mainForm); };

            ToolStripMenuItem miExit = new ToolStripMenuItem("Выход");
            miExit.Click += delegate { mainForm.Close(); };

            mModes.DropDownItems.Add(miOpenWeb);
            mModes.DropDownItems.Add(miOpenStandGui);
            mModes.DropDownItems.Add(miOpenStandWeb);
            mModes.DropDownItems.Add(miLaunchTui);
            mModes.DropDownItems.Add(new ToolStripSeparator());
            mModes.DropDownItems.Add(miExit);

            ToolStripMenuItem mTools = new ToolStripMenuItem("Инструменты");
            ToolStripMenuItem miLogsDir = new ToolStripMenuItem("Открыть папку логов");
            miLogsDir.Click += delegate { OpenFolder(opts.LogsDir, mainForm); };
            ToolStripMenuItem miCfgDir = new ToolStripMenuItem("Открыть папку профиля");
            miCfgDir.Click += delegate { OpenFolder(opts.ConfigDir, mainForm); };
            mTools.DropDownItems.Add(miLogsDir);
            mTools.DropDownItems.Add(miCfgDir);

            ToolStripMenuItem mAbout = new ToolStripMenuItem("О программе");
            mAbout.Click += delegate { ShowAboutDialog(opts, mainForm); };

            menu.Items.Add(mModes);
            menu.Items.Add(mTools);
            menu.Items.Add(mAbout);
            return menu;
        }

        private static void CreateTrayIcon(GuiLaunchOptions opts, Form mainForm)
        {
            try
            {
                ContextMenuStrip cm = new ContextMenuStrip();
                ToolStripMenuItem tShow = new ToolStripMenuItem("Показать ART Spot");
                tShow.Click += delegate { RestoreMainWindow(mainForm); };

                ToolStripMenuItem tStand = new ToolStripMenuItem("Открыть окно стенда");
                tStand.Click += delegate
                {
                    RestoreMainWindow(mainForm);
                    OpenOrFocusStandWindow(opts.BaseUrl + "stand", opts.UserDataFolder, opts.BaseUrl, _appIcon);
                };

                ToolStripMenuItem tWeb = new ToolStripMenuItem("Открыть WEB UI в браузере");
                tWeb.Click += delegate { OpenExternalUrl(opts.BaseUrl); };

                ToolStripMenuItem tTui = new ToolStripMenuItem("Запустить TUI (консоль)");
                tTui.Click += delegate { LaunchTuiConsole(opts, mainForm); };

                ToolStripMenuItem tExit = new ToolStripMenuItem("Выход");
                tExit.Click += delegate { mainForm.Close(); };

                cm.Items.Add(tShow);
                cm.Items.Add(tStand);
                cm.Items.Add(tWeb);
                cm.Items.Add(tTui);
                cm.Items.Add(new ToolStripSeparator());
                cm.Items.Add(tExit);

                NotifyIcon ni = new NotifyIcon();
                ni.Icon = _appIcon != null ? _appIcon : SystemIcons.Application;
                ni.Text = "ART Spot";
                ni.ContextMenuStrip = cm;
                ni.Visible = true;
                ni.DoubleClick += delegate { RestoreMainWindow(mainForm); };

                _trayMenu = cm;
                _trayIcon = ni;
            }
            catch (Exception ex)
            {
                AppLogger.Warn("GuiShell", "Не удалось создать иконку в трее: " + ex.Message);
            }
        }

        private static void DisposeTrayIcon()
        {
            try
            {
                if (_trayIcon != null)
                {
                    _trayIcon.Visible = false;
                    _trayIcon.Dispose();
                    _trayIcon = null;
                }
            }
            catch
            {
            }
            try
            {
                if (_trayMenu != null)
                {
                    _trayMenu.Dispose();
                    _trayMenu = null;
                }
            }
            catch
            {
            }
        }

        private static void RestoreMainWindow(Form mainForm)
        {
            if (mainForm == null || mainForm.IsDisposed) return;
            try
            {
                if (mainForm.WindowState == FormWindowState.Minimized)
                {
                    mainForm.WindowState = FormWindowState.Normal;
                }
                mainForm.Show();
                mainForm.Activate();
            }
            catch
            {
            }
        }

        private static void LaunchTuiConsole(GuiLaunchOptions opts, Form owner)
        {
            try
            {
                string exeDir = !string.IsNullOrEmpty(opts.ExePath) ? Path.GetDirectoryName(opts.ExePath) : AppDomain.CurrentDomain.BaseDirectory;
                string tuiExe = Path.Combine(exeDir, "DetectorQALab.Tui.exe");
                if (!File.Exists(tuiExe))
                {
                    MessageBox.Show(owner,
                        "Не найден файл DetectorQALab.Tui.exe рядом с программой.\nВыполните tools\\build.bat для сборки обоих модулей.",
                        "ART Spot — TUI", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                string args = "--tui" + (opts.Port > 0 && opts.Port != 18760 ? (" --port " + opts.Port) : "");
                ProcessStartInfo psi = new ProcessStartInfo(tuiExe, args);
                psi.UseShellExecute = true;
                psi.WorkingDirectory = exeDir;
                Process.Start(psi);
                AppLogger.Info("GuiShell", "Запущен TUI-клиент (" + args + ")");
            }
            catch (Exception ex)
            {
                MessageBox.Show(owner, "Не удалось запустить TUI: " + ex.Message, "ART Spot — Ошибка", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static void CopyServerUrl(string url)
        {
            try
            {
                if (!string.IsNullOrEmpty(url)) Clipboard.SetText(url);
            }
            catch
            {
            }
        }

        private static void OpenFolder(string path, Form owner)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && Directory.Exists(path))
                {
                    Process.Start("explorer.exe", "\"" + path + "\"");
                }
                else
                {
                    MessageBox.Show(owner, "Папка пока не создана:\n" + (path ?? "-"), "ART Spot", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            catch
            {
            }
        }

        private static void ShowAboutDialog(GuiLaunchOptions opts, Form owner)
        {
            string msg =
                "ART Spot — стенд тестирования детекторов IP-камер\n\n" +
                "Архитектура:\n" +
                "• Бэкенд: C# 5 (.NET Framework 4.0) + встроенный HTTP/SSE сервер\n" +
                "• GUI: нативное окно WinForms + WebView2 (меню, трей, 2-е окно стенда)\n" +
                "• TUI: DetectorQALab.Tui.exe (консольный 4-вкладочный клиент)\n" +
                "• WEB UI: браузерный доступ к тому же серверу\n\n" +
                "Логи: " + Path.Combine(opts.LogsDir ?? "", "app.log");

            MessageBox.Show(owner, msg, "О программе — ART Spot", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private static void OpenExternalUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(url);
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch
            {
            }
        }

        private static WebView2 CreateWebView(string initialUrl, string userDataFolder, string baseUrl, Icon appIcon, bool isStand, Form ownerForm)
        {
            WebView2 wv = new WebView2();
            wv.Dock = DockStyle.Fill;
            wv.DefaultBackgroundColor = BgColor;

            CoreWebView2CreationProperties props = new CoreWebView2CreationProperties();
            props.UserDataFolder = userDataFolder;
            wv.CreationProperties = props;

            wv.CoreWebView2InitializationCompleted += delegate(object sender, CoreWebView2InitializationCompletedEventArgs e)
            {
                if (!e.IsSuccess)
                {
                    AppLogger.Error("GuiShell", "Ошибка инициализации WebView2: " + (e.InitializationException != null ? e.InitializationException.Message : "unknown"));
                    return;
                }

                CoreWebView2 core = wv.CoreWebView2;
                core.Settings.IsStatusBarEnabled = false;
                core.Settings.AreDefaultContextMenusEnabled = true;

                core.NewWindowRequested += delegate(object s2, CoreWebView2NewWindowRequestedEventArgs nw)
                {
                    string target = nw.Uri ?? "";
                    nw.Handled = true;
                    if (!string.IsNullOrEmpty(baseUrl) && target.StartsWith(baseUrl, StringComparison.OrdinalIgnoreCase))
                    {
                        OpenOrFocusStandWindow(target, userDataFolder, baseUrl, appIcon);
                    }
                    else if (!string.IsNullOrEmpty(target))
                    {
                        OpenExternalUrl(target);
                    }
                };

                if (isStand && ownerForm != null)
                {
                    core.ContainsFullScreenElementChanged += delegate
                    {
                        try
                        {
                            if (core.ContainsFullScreenElement)
                            {
                                ownerForm.FormBorderStyle = FormBorderStyle.None;
                                ownerForm.WindowState = FormWindowState.Maximized;
                            }
                            else
                            {
                                ownerForm.FormBorderStyle = FormBorderStyle.Sizable;
                                ownerForm.WindowState = FormWindowState.Normal;
                            }
                        }
                        catch
                        {
                        }
                    };
                }
            };

            wv.Source = new Uri(initialUrl);
            return wv;
        }

        private static void OpenOrFocusStandWindow(string standUrl, string userDataFolder, string baseUrl, Icon appIcon)
        {
            try
            {
                if (_standForm != null && !_standForm.IsDisposed)
                {
                    if (_standForm.WindowState == FormWindowState.Minimized)
                    {
                        _standForm.WindowState = FormWindowState.Normal;
                    }
                    _standForm.Activate();
                    if (_standWebView != null && _standWebView.Source != null && !string.Equals(_standWebView.Source.ToString(), standUrl, StringComparison.OrdinalIgnoreCase))
                    {
                        _standWebView.Source = new Uri(standUrl);
                    }
                    return;
                }

                Form sf = new Form();
                sf.Text = "ART Spot — Стенд прогона";
                sf.Width = 1280;
                sf.Height = 760;
                sf.MinimumSize = new Size(640, 420);
                sf.StartPosition = FormStartPosition.CenterScreen;
                sf.BackColor = BgColor;
                if (appIcon != null) sf.Icon = appIcon;
                ApplyDarkTitleBar(sf);

                WebView2 swv = CreateWebView(standUrl, userDataFolder, baseUrl, appIcon, true, sf);
                sf.Controls.Add(swv);
                sf.FormClosed += delegate
                {
                    _standForm = null;
                    _standWebView = null;
                };

                _standForm = sf;
                _standWebView = swv;
                sf.Show();
                AppLogger.Info("GuiShell", "Открыто нативное окно стенда");
            }
            catch (Exception ex)
            {
                AppLogger.Warn("GuiShell", "Не удалось открыть окно стенда: " + ex.Message);
            }
        }

        private static void CloseStandWindow()
        {
            try
            {
                if (_standForm != null && !_standForm.IsDisposed)
                {
                    _standForm.Close();
                }
            }
            catch
            {
            }
        }

        public static void ApplyTheme(string theme)
        {
            _currentTheme = string.IsNullOrEmpty(theme) ? "dark" : theme.Trim().ToLowerInvariant();
            ApplyThemeToForm(_mainForm);
            ApplyThemeToForm(_standForm);
            ApplyThemeToMenus(_currentTheme);
        }

        private static void ApplyThemeToMenus(string theme)
        {
            ThemePalette p = GetPalette(theme);
            Form mf = _mainForm;
            if (mf == null || mf.IsDisposed) return;

            Action work = delegate
            {
                try
                {
                    ThemedToolStripRenderer renderer = new ThemedToolStripRenderer(p);
                    if (_menuStrip != null && !_menuStrip.IsDisposed)
                    {
                        _menuStrip.Renderer = renderer;
                        _menuStrip.BackColor = p.MenuBg;
                        _menuStrip.ForeColor = p.MenuFg;
                        foreach (ToolStripItem item in _menuStrip.Items)
                        {
                            item.ForeColor = p.MenuFg;
                        }
                    }
                    if (_trayMenu != null && !_trayMenu.IsDisposed)
                    {
                        _trayMenu.Renderer = renderer;
                        _trayMenu.BackColor = p.MenuBg;
                        _trayMenu.ForeColor = p.MenuFg;
                    }
                }
                catch
                {
                }
            };

            try
            {
                if (mf.InvokeRequired) mf.BeginInvoke(work);
                else work();
            }
            catch
            {
            }
        }

        private static void ApplyDarkTitleBar(Form form)
        {
            if (form == null) return;
            EventHandler apply = delegate
            {
                ApplyThemeToForm(form);
            };
            if (form.IsHandleCreated) apply(form, EventArgs.Empty);
            else form.HandleCreated += apply;
        }

        private static void ApplyThemeToForm(Form form)
        {
            if (form == null || form.IsDisposed) return;
            ThemePalette p = GetPalette(_currentTheme);
            Action work = delegate
            {
                try
                {
                    if (form.IsDisposed || !form.IsHandleCreated) return;
                    IntPtr hwnd = form.Handle;
                    int dark = p.Dark ? 1 : 0;
                    int captionColor = p.CaptionBgr;
                    int textColor = p.TextBgr;

                    if (DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int)) != 0)
                    {
                        DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE_OLD, ref dark, sizeof(int));
                    }
                    DwmSetWindowAttribute(hwnd, DWMWA_CAPTION_COLOR, ref captionColor, sizeof(int));
                    DwmSetWindowAttribute(hwnd, DWMWA_TEXT_COLOR, ref textColor, sizeof(int));
                }
                catch
                {
                }
            };

            try
            {
                if (form.InvokeRequired) form.BeginInvoke(work);
                else work();
            }
            catch
            {
            }
        }

        private static Icon LoadAppIcon(string exePath)
        {
            try
            {
                if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
                {
                    return Icon.ExtractAssociatedIcon(exePath);
                }
            }
            catch
            {
            }
            return null;
        }
    }
}
