using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using DetectorQALab;
using DetectorQALab.Gui.Services;

namespace DetectorQALab.Gui.Views
{
    public partial class MainWindow : Window
    {
        private readonly GuiRuntimeContext _rt;
        private readonly ApiClient _api;
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();

        private AppConfig _config = new AppConfig();
        private string _configPath = "";
        private CameraSessionStatus _status = new CameraSessionStatus();
        private List<NormalizedEvent> _events = new List<NormalizedEvent>();
        private List<DetectorPreset> _presets = new List<DetectorPreset>();
        private LprCatalog _lprCatalog = new LprCatalog();
        private List<string> _mediaRoots = new List<string>();
        private List<MediaFolderNode> _mediaTree = new List<MediaFolderNode>();
        private StandState _standState = new StandState();
        private List<MediaItem> _standItems = new List<MediaItem>();

        private StandWindow? _standWindow;
        private TrayIcon? _trayIcon;
        private bool _isDark = true;
        private bool _newYearMode = false;
        private bool _suppressPrefsEvents = false;
        private string _activeTab = "stand";
        private bool _isShuttingDown = false;
        private DispatcherTimer? _logsTimer;
        private DispatcherTimer? _fallbackPollTimer;
        private DateTime _lastEventSseUtc = DateTime.MinValue;

        public MainWindow(GuiRuntimeContext rt)
        {
            _rt = rt;
            _api = new ApiClient(rt.BaseUrl);
            InitializeComponent();

            HookLocalServerDialogs();
            InitIcons();
            WireChromeEvents();
            WireStandEvents();
            WireCheckEvents();
            WireLogsEvents();
            InitTrayIcon();

            Opened += async (_, __) =>
            {
                Win32Dwm.ApplyWindowTheme(this, _isDark);
                await BootstrapAsync();
            };
            Closed += (_, __) => ShutdownCleanly();
        }

        private void HookLocalServerDialogs()
        {
            if (_rt.Server == null) return;
            _rt.Server.OnThemeChanged = theme => Dispatcher.UIThread.Post(() => ApplyTheme(theme, false));

            _rt.Server.PickFilesHandler = (title, filter) =>
            {
                TaskCompletionSource<List<string>> tcs = new TaskCompletionSource<List<string>>();
                Dispatcher.UIThread.Post(async () =>
                {
                    try
                    {
                        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                        {
                            Title = title,
                            AllowMultiple = true
                        });
                        tcs.SetResult(files?.Select(f => f.TryGetLocalPath()).Where(p => !string.IsNullOrEmpty(p)).Cast<string>().ToList() ?? new List<string>());
                    }
                    catch { tcs.SetResult(new List<string>()); }
                });
                return tcs.Task.GetAwaiter().GetResult();
            };

            _rt.Server.PickFileHandler = (title, filter) =>
            {
                var list = _rt.Server.PickFilesHandler(title, filter);
                return list.Count > 0 ? list[0] : "";
            };

            _rt.Server.PickFolderHandler = (title, initial) =>
            {
                TaskCompletionSource<string> tcs = new TaskCompletionSource<string>();
                Dispatcher.UIThread.Post(async () =>
                {
                    try
                    {
                        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
                        {
                            Title = title,
                            AllowMultiple = false
                        });
                        tcs.SetResult(folders != null && folders.Count > 0 ? (folders[0].TryGetLocalPath() ?? "") : "");
                    }
                    catch { tcs.SetResult(""); }
                });
                return tcs.Task.GetAwaiter().GetResult();
            };
        }

        private void InitIcons()
        {
            CamChevHost.Content = Icons.MakeRes("chevron_down", 14, "DimBrush", false, 2);
            BtnCustomMedia.Content = Icons.MakeRes("folder", 18, "DimBrush", false, 1.75);
            BtnSettings.Content = Icons.MakeRes("settings", 18, "DimBrush", false, 1.75);
            BtnSaveCam.Content = Icons.MakeRes("save", 15, "FgBrush", false, 1.85);
            BtnDelCam.Content = Icons.MakeRes("trash", 15, "FgBrush", false, 1.85);

            IcoStandAuto.Content = Icons.MakeRes("play", 12, "FgBrush", true);
            BtnStandPrev.Content = Icons.MakeRes("prev", 16, "FgBrush", false, 1.85);
            BtnStandPausePlay.Content = Icons.Make("pause", 17, Brushes.White, true);
            BtnStandStop.Content = Icons.MakeRes("stop", 14, "FgBrush", true);
            BtnStandNext.Content = Icons.MakeRes("next", 16, "FgBrush", false, 1.85);
            PreviewPlaceholderIcon.Content = Icons.MakeRes("camera", 24, "DimBrush", false, 1.75);
            IcoLprHeader.Content = Icons.MakeRes("lpr", 15, "TimeBrush", false, 1.85);

            IcoBBoxEmpty.Content = Icons.MakeRes("bbox_empty", 24, "DimBrush", false, 1.6);
            IcoCropEmpty.Content = Icons.MakeRes("crop_empty", 20, "MutedBrush", false, 1.6);

            SetBtnIconText(BtnLprLaunchStand, "play", "Номера на стенд", "FgBrush", true, 12);
            SetBtnIconText(BtnLprTogglePoll, "play", "Старт опроса", "OkFgBrush", true, 12);
            SetBtnIconText(BtnLprImportPcap, "folder", ".pcapng", "FgBrush", false, 14);
            SetBtnIconText(BtnLprPasteJson, "code", "JSON", "FgBrush", false, 14);
            SetBtnIconText(BtnLprDemo, "demo", "Демо", "FgBrush", false, 14);
            SetBtnIconText(BtnLprClear, "trash", "Очистить", "FgBrush", false, 14);
            SetBtnIconText(BtnLprSaveProof, "download", "Сохранить пруфы", "AccentFgBrush", false, 14);
            SetBtnIconText(BtnLprToggleBox, "eye_off", "Скрыть рамку", "FgBrush", false, 14);

            SetBtnIconText(BtnRuleTogglePoll, "play", "Старт опроса", "OkFgBrush", true, 12);
            SetBtnIconText(BtnRuleImportPcap, "folder", ".pcapng", "FgBrush", false, 14);
            SetBtnIconText(BtnRulePasteJson, "code", "JSON", "FgBrush", false, 14);
            SetBtnIconText(BtnRuleDemo, "demo", "Демо", "FgBrush", false, 14);
            SetBtnIconText(BtnRuleClear, "refresh", "Сброс", "FgBrush", false, 14);
            SetBtnIconText(BtnRuleSaveProof, "download", "Сохранить пруфы", "AccentFgBrush", false, 14);

            SetBtnIconText(BtnLogsRefresh, "refresh", "Обновить", "FgBrush", false, 14);
            SetBtnIconText(BtnLogsDownload, "download", "Скачать .log", "FgBrush", false, 14);
            SetBtnIconText(BtnLogsClear, "trash", "Очистить", "FgBrush", false, 14);
        }

        private static void SetBtnIconText(Button btn, string icon, string text, string brushKey, bool filled, double size)
        {
            StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(Icons.MakeRes(icon, size, brushKey, filled, 1.85));
            sp.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
            btn.Content = sp;
        }

        private void WireChromeEvents()
        {
            TitleDragArea.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
                if (e.ClickCount == 2)
                {
                    WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
                }
                else
                {
                    BeginMoveDrag(e);
                }
            };

            MiOpenWeb.Click += (_, __) => Program.LaunchExternalBrowser(_rt.BaseUrl);
            MiLaunchTui.Click += (_, __) => LaunchTuiConsole();
            MiOpenLogsDir.Click += (_, __) => OpenFolder(_rt.LogsDir);
            MiOpenCfgDir.Click += (_, __) => OpenFolder(_rt.ConfigDir);
            MiAbout.Click += async (_, __) => await HelperDialogs.ShowAboutAsync(this, _rt);

            NavStand.Click += (_, __) => SwitchTab("stand");
            NavLpr.Click += (_, __) => SwitchTab("lpr_bbox");
            NavRule.Click += (_, __) => SwitchTab("rule_check");
            NavLogs.Click += (_, __) => SwitchTab("logs");

            BtnCamPopover.Click += (_, __) => ToggleCamPopover(!CamPopoverPanel.IsVisible);
            CamPopoverBackdrop.PointerPressed += (_, __) => ToggleCamPopover(false);

            CamProfileSelect.SelectionChanged += (_, __) =>
            {
                string id = (CamProfileSelect.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
                CameraProfile? cam = _config.Cameras?.FirstOrDefault(c => c.Id == id);
                if (cam != null) FillCameraInputs(cam);
                else UpdateCamPill();
            };
            CamIpInput.TextChanged += (_, __) => UpdateCamPill();
            BtnSaveCam.Click += async (_, __) => await SaveCameraProfileAsync();
            BtnDelCam.Click += async (_, __) => await DeleteCameraProfileAsync();
            BtnConnect.Click += async (_, __) => await ConnectOrDisconnectAsync();

            BtnCustomMedia.Click += async (_, __) => await OpenCustomFilesAsync("custom-add-variant", "");
            BtnSettings.Click += async (_, __) => await OpenSettingsAsync();
            BtnQuickTheme.Click += (_, __) => ApplyTheme(_isDark ? "light" : "dark", true);
            BtnOpenStand.Click += (_, __) => OpenOrFocusStandWindow();

            ChkAutoOpenStand.IsCheckedChanged += (_, __) =>
            {
                if (_suppressPrefsEvents) return;
                bool val = ChkAutoOpenStand.IsChecked == true;
                _config.AutoOpenStand = val;
                _ = _api.SaveUiPrefsAsync(autoOpenStand: val);
            };

            KeyDown += OnMainKeyDown;
        }

        private void InitTrayIcon()
        {
            try
            {
                using Stream icoStream = AssetLoader.Open(new Uri("avares://DetectorQALab/Assets/app.ico"));
                NativeMenu menu = new NativeMenu();
                NativeMenuItem miShow = new NativeMenuItem("Показать ART Spot");
                miShow.Click += (_, __) => RestoreMainWindow();
                NativeMenuItem miStand = new NativeMenuItem("Открыть окно стенда");
                miStand.Click += (_, __) => { RestoreMainWindow(); OpenOrFocusStandWindow(); };
                NativeMenuItem miWeb = new NativeMenuItem("Открыть WEB UI в браузере");
                miWeb.Click += (_, __) => Program.LaunchExternalBrowser(_rt.BaseUrl);
                NativeMenuItem miTui = new NativeMenuItem("Запустить TUI (консоль)");
                miTui.Click += (_, __) => LaunchTuiConsole();
                NativeMenuItem miExit = new NativeMenuItem("Выход");
                miExit.Click += (_, __) => Close();

                menu.Items.Add(miShow);
                menu.Items.Add(miStand);
                menu.Items.Add(miWeb);
                menu.Items.Add(miTui);
                menu.Items.Add(new NativeMenuItemSeparator());
                menu.Items.Add(miExit);

                _trayIcon = new TrayIcon
                {
                    Icon = new WindowIcon(icoStream),
                    ToolTipText = "ART Spot",
                    Menu = menu,
                    IsVisible = true
                };
                _trayIcon.Clicked += (_, __) => RestoreMainWindow();
            }
            catch (Exception ex)
            {
                DetectorQALab.AppLogger.Warn("TrayIcon", "Не удалось создать иконку трея: " + ex.Message);
            }
        }

        private void RestoreMainWindow()
        {
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Show();
            Activate();
        }

        private void LaunchTuiConsole()
        {
            string tuiExe = Path.Combine(_rt.ExeDir, "DetectorQALab.Tui.exe");
            if (!File.Exists(tuiExe))
            {
                Toast("Не найден DetectorQALab.Tui.exe рядом с программой", "err");
                return;
            }
            string args = "--tui" + (_rt.Port > 0 && _rt.Port != 18760 ? (" --port " + _rt.Port) : "");
            try
            {
                Process.Start(new ProcessStartInfo(tuiExe, args) { UseShellExecute = true, WorkingDirectory = _rt.ExeDir });
                DetectorQALab.AppLogger.Info("Gui", "Запущен TUI-клиент (" + args + ")");
            }
            catch (Exception ex)
            {
                Toast("Ошибка запуска TUI: " + ex.Message, "err");
            }
        }

        private void OpenFolder(string path)
        {
            if (!string.IsNullOrEmpty(path) && Directory.Exists(path))
            {
                try { Process.Start(new ProcessStartInfo("explorer.exe", "\"" + path + "\"") { UseShellExecute = true }); }
                catch { }
            }
            else
            {
                Toast("Папка ещё не создана или недоступна", "err");
            }
        }

        private void SwitchTab(string tab)
        {
            _activeTab = tab;
            TabStand.IsVisible = tab == "stand";
            TabLpr.IsVisible = tab == "lpr_bbox";
            TabRule.IsVisible = tab == "rule_check";
            TabLogs.IsVisible = tab == "logs";

            NavStand.Classes.Set("active", tab == "stand");
            NavLpr.Classes.Set("active", tab == "lpr_bbox");
            NavRule.Classes.Set("active", tab == "rule_check");
            NavLogs.Classes.Set("active", tab == "logs");

            if (tab == "lpr_bbox") RenderLprSuite();
            else if (tab == "rule_check") RenderRuleSuite();
            else if (tab == "logs") _ = LoadLogsAsync();
        }

        public static bool IsWinterSeason()
        {
            int m = DateTime.Now.Month;
            return m == 12 || m == 1;
        }

        private void ApplyTheme(string theme, bool persist)
        {
            _isDark = !string.Equals(theme, "light", StringComparison.OrdinalIgnoreCase);
            if (Application.Current != null)
            {
                Application.Current.RequestedThemeVariant = _isDark ? ThemeVariant.Dark : ThemeVariant.Light;
            }
            BtnQuickTheme.Content = Icons.MakeRes(_isDark ? "sun" : "moon", 18, "DimBrush", false, 1.75);
            ToolTip.SetTip(BtnQuickTheme, _isDark ? "Светлая тема" : "Тёмная тема");
            Win32Dwm.ApplyWindowTheme(this, _isDark);
            SnowOverlay.SetActive(_newYearMode, !_isDark);
            ConsoleSnowRoof.SetActive(_newYearMode, !_isDark);
            RenderLprDetail();
            RenderRuleDetail();
            if (persist)
            {
                _config.Theme = _isDark ? "dark" : "light";
                _ = _api.SaveUiPrefsAsync(theme: _config.Theme);
            }
        }

        private void ApplyNewYearMode(bool enabled, bool persist)
        {
            bool effective = IsWinterSeason() && enabled;
            _newYearMode = effective;
            Classes.Set("winter", effective);
            try
            {
                string uri = effective ? "avares://DetectorQALab/Assets/logo_winter.png" : "avares://DetectorQALab/Assets/logo.png";
                using Stream s = AssetLoader.Open(new Uri(uri));
                BrandLogoImg.Source = new Bitmap(s);
            }
            catch { }
            SnowOverlay.SetActive(effective, !_isDark);
            ConsoleSnowRoof.SetActive(effective, !_isDark);
            if (persist)
            {
                _config.NewYearMode = effective;
                _ = _api.SaveUiPrefsAsync(newYearMode: effective);
            }
        }

        private void ToggleCamPopover(bool open)
        {
            CamPopoverPanel.IsVisible = open;
            CamPopoverBackdrop.IsVisible = open;
        }

        private void OnMainKeyDown(object? sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape && CamPopoverPanel.IsVisible)
            {
                ToggleCamPopover(false);
                e.Handled = true;
                return;
            }
            if (_activeTab != "stand" || CamPopoverPanel.IsVisible) return;
            if (FocusManager?.GetFocusedElement() is TextBox || FocusManager?.GetFocusedElement() is ComboBox) return;

            if (e.Key == Key.Right)
            {
                e.Handled = true;
                _ = SendStandCmdAsync(new Dictionary<string, object> { { "action", "next" } });
            }
            else if (e.Key == Key.Left)
            {
                e.Handled = true;
                _ = SendStandCmdAsync(new Dictionary<string, object> { { "action", "prev" } });
            }
        }

        private async Task BootstrapAsync()
        {
            try
            {
                var cfgTask = _api.GetConfigAsync();
                var stTask = _api.GetStatusAsync();
                var evTask = _api.GetEventsAsync(false);
                var preTask = _api.GetPresetsAsync();
                var lprTask = _api.GetLprCatalogAsync();
                var medTask = _api.GetMediaTreeAsync();
                var stdTask = _api.GetStandStateAsync();
                await Task.WhenAll(cfgTask, stTask, evTask, preTask, lprTask, medTask, stdTask);

                ConfigEnvelope cfgEnv = cfgTask.Result;
                _config = cfgEnv.Config;
                _configPath = cfgEnv.ConfigPath;

                _suppressPrefsEvents = true;
                ChkAutoOpenStand.IsChecked = _config.AutoOpenStand;
                _suppressPrefsEvents = false;

                ApplyTheme(_config.Theme ?? "dark", false);
                ApplyNewYearMode(_config.NewYearMode, false);

                RenderCameraProfiles();
                ApplyStatus(stTask.Result);

                _events = evTask.Result;
                _lprCatalog = lprTask.Result;
                _presets = preTask.Result;
                RenderPresetsGrid();

                _mediaRoots = medTask.Result.Roots;
                _mediaTree = medTask.Result.Tree;

                _standItems = stdTask.Result.Items;
                ApplyStandState(stdTask.Result.State);

                AutoSelectLatestEvents("");
                RenderCheckSuites();
                StartRealtimeSync();
            }
            catch (Exception ex)
            {
                DetectorQALab.AppLogger.Error("Gui", "Ошибка загрузки данных: " + ex.Message);
                Toast("Ошибка запуска: " + ex.Message, "err");
            }
        }

        private void StartRealtimeSync()
        {
            _api.StatusReceived += st => Dispatcher.UIThread.Post(() => ApplyStatus(st));
            _api.DetectorEventReceived += ev => Dispatcher.UIThread.Post(() =>
            {
                _lastEventSseUtc = DateTime.UtcNow;
                if (UpsertEvent(ev)) RenderCheckSuites();
            });
            _api.StandStateReceived += ss => Dispatcher.UIThread.Post(() =>
            {
                if (ss.TotalItems != _standItems.Count)
                {
                    _ = _api.GetStandStateAsync().ContinueWith(t =>
                    {
                        if (t.IsCompletedSuccessfully)
                        {
                            Dispatcher.UIThread.Post(() =>
                            {
                                _standItems = t.Result.Items;
                                ApplyStandState(t.Result.State);
                            });
                        }
                    });
                }
                else
                {
                    ApplyStandState(ss);
                }
            });
            _api.StartSse(_cts.Token);

            _logsTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            _logsTimer.Tick += (_, __) =>
            {
                if (_activeTab == "logs" && ChkLogAutoRefresh.IsChecked == true)
                {
                    _ = LoadLogsAsync();
                }
            };
            _logsTimer.Start();

            _fallbackPollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
            _fallbackPollTimer.Tick += async (_, __) =>
            {
                if (!_status.Connected && !_status.Polling) return;
                if ((DateTime.UtcNow - _lastEventSseUtc).TotalMilliseconds < 1200) return;
                try
                {
                    var st = await _api.GetStatusAsync();
                    var evs = await _api.GetEventsAsync(false);
                    ApplyStatus(st);
                    bool changed = false;
                    for (int i = evs.Count - 1; i >= 0; i--)
                    {
                        if (UpsertEvent(evs[i])) changed = true;
                    }
                    if (changed) RenderCheckSuites();
                }
                catch { }
            };
            _fallbackPollTimer.Start();
        }

        private void RenderCameraProfiles()
        {
            string prev = (CamProfileSelect.SelectedItem as ComboBoxItem)?.Tag as string ?? (_config.LastCameraId ?? "");
            CamProfileSelect.Items.Clear();
            CamProfileSelect.Items.Add(new ComboBoxItem { Content = "— Новая камера —", Tag = "" });
            ComboBoxItem? match = null;
            foreach (CameraProfile c in _config.Cameras ?? new List<CameraProfile>())
            {
                string label = (!string.IsNullOrEmpty(c.Name) && c.Name != c.Ip) ? (c.Name + " (" + c.Ip + ")") : c.Ip;
                ComboBoxItem it = new ComboBoxItem { Content = label, Tag = c.Id };
                CamProfileSelect.Items.Add(it);
                if (c.Id == prev) match = it;
            }
            if (match != null)
            {
                CamProfileSelect.SelectedItem = match;
                CameraProfile? cam = _config.Cameras?.FirstOrDefault(x => x.Id == prev);
                if (cam != null) FillCameraInputs(cam);
            }
            else
            {
                CamProfileSelect.SelectedIndex = 0;
            }
            UpdateCamPill();
        }

        private void FillCameraInputs(CameraProfile cam)
        {
            CamProtoSelect.SelectedIndex = string.Equals(cam.Protocol, "https", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            CamIpInput.Text = cam.Ip ?? "";
            CamPortInput.Text = (cam.Port > 0 ? cam.Port : 80).ToString();
            CamUserInput.Text = string.IsNullOrEmpty(cam.Username) ? "admin" : cam.Username;
            CamPassInput.Text = cam.Password ?? "";
            UpdateCamPill();
        }

        private void UpdateCamPill()
        {
            string selId = (CamProfileSelect.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
            CameraProfile? selCam = _config.Cameras?.FirstOrDefault(c => c.Id == selId);
            string ip = (CamIpInput.Text?.Trim() ?? "");
            if (string.IsNullOrEmpty(ip)) ip = _status.CameraIp ?? (selCam?.Ip ?? "");
            string labelName = (_status.Connected && !string.IsNullOrEmpty(_status.DeviceModel))
                ? _status.DeviceModel
                : (_status.Connected && !string.IsNullOrEmpty(_status.DeviceType) ? _status.DeviceType : (selCam?.Name ?? ""));

            string dotKey = "MutedBrush";
            string txt;
            if (_status.Connecting)
            {
                dotKey = "WarnFgBrush";
                txt = !string.IsNullOrEmpty(ip) ? ("Подключение · " + ip) : "Подключение...";
            }
            else if (_status.Connected)
            {
                dotKey = "OkFgBrush";
                txt = (!string.IsNullOrEmpty(labelName) && labelName != ip) ? (labelName + " · " + ip) : (!string.IsNullOrEmpty(ip) ? ip : "Подключено");
            }
            else if (!string.IsNullOrEmpty(_status.LastError))
            {
                dotKey = "DangerFgBrush";
                txt = !string.IsNullOrEmpty(ip) ? ("Ошибка · " + ip) : "Ошибка камеры";
            }
            else
            {
                txt = (!string.IsNullOrEmpty(labelName) && !string.IsNullOrEmpty(ip) && labelName != ip)
                    ? (labelName + " · " + ip)
                    : (!string.IsNullOrEmpty(ip) ? ip : "Подключить камеру");
            }

            CamStatusDot.Bind(Avalonia.Controls.Shapes.Shape.FillProperty, Dyn(dotKey));
            CamPillText.Text = txt;
            ToolTip.SetTip(BtnCamPopover, txt);
        }

        private async Task SaveCameraProfileAsync()
        {
            string ip = CamIpInput.Text?.Trim() ?? "";
            if (string.IsNullOrEmpty(ip)) { Toast("Введите IP камеры", "err"); return; }
            string existingId = (CamProfileSelect.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
            CameraProfile? existing = _config.Cameras?.FirstOrDefault(c => c.Id == existingId);
            string defName = existing != null ? existing.Name : (!string.IsNullOrEmpty(_status.SiteVersion) ? _status.SiteVersion : ip);
            string? name = await HelperDialogs.PromptAsync(this, "Сохранить камеру", "Название профиля камеры:", defName);
            if (name == null) return;

            try
            {
                CameraProfile cam = new CameraProfile
                {
                    Id = existingId,
                    Name = string.IsNullOrWhiteSpace(name) ? ip : name.Trim(),
                    Ip = ip,
                    Port = int.TryParse(CamPortInput.Text?.Trim(), out int pv) && pv > 0 ? pv : 80,
                    Protocol = (CamProtoSelect.SelectedItem as ComboBoxItem)?.Tag as string ?? "http",
                    Username = string.IsNullOrWhiteSpace(CamUserInput.Text) ? "admin" : CamUserInput.Text.Trim(),
                    Password = CamPassInput.Text ?? ""
                };
                var (saved, list) = await _api.UpsertCameraAsync(cam);
                _config.Cameras = list;
                _config.LastCameraId = saved?.Id ?? "";
                RenderCameraProfiles();
                Toast("Профиль камеры сохранён", "ok");
            }
            catch (Exception ex) { Toast("Ошибка сохранения: " + ex.Message, "err"); }
        }

        private async Task DeleteCameraProfileAsync()
        {
            string id = (CamProfileSelect.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
            if (string.IsNullOrEmpty(id)) { Toast("Выберите сохранённый профиль", "err"); return; }
            if (!await HelperDialogs.ConfirmAsync(this, "Удалить профиль", "Удалить выбранный профиль камеры?")) return;
            try
            {
                _config.Cameras = await _api.DeleteCameraAsync(id);
                _config.LastCameraId = "";
                RenderCameraProfiles();
                Toast("Профиль удалён", "ok");
            }
            catch (Exception ex) { Toast("Ошибка удаления: " + ex.Message, "err"); }
        }

        private async Task ConnectOrDisconnectAsync()
        {
            if (_status.Connected || _status.Connecting)
            {
                try { ApplyStatus(await _api.DisconnectCameraAsync()); } catch { }
                return;
            }
            string ip = CamIpInput.Text?.Trim() ?? "";
            if (string.IsNullOrEmpty(ip)) { Toast("Укажите IP камеры", "err"); return; }
            _status.Connecting = true;
            ApplyStatus(_status);

            try
            {
                int port = int.TryParse(CamPortInput.Text?.Trim(), out int pv) && pv > 0 ? pv : 80;
                string proto = (CamProtoSelect.SelectedItem as ComboBoxItem)?.Tag as string ?? "http";
                string user = string.IsNullOrWhiteSpace(CamUserInput.Text) ? "admin" : CamUserInput.Text.Trim();
                string pass = CamPassInput.Text ?? "";
                CameraSessionStatus st = await _api.ConnectCameraAsync(ip, port, proto, user, pass, true);
                ApplyStatus(st);
                if (st.Connected)
                {
                    Toast("Подключено к " + st.CameraIp, "ok");
                    SyncEnvFromStatus(st);
                    _ = ProbeCameraAsync(true);
                }
                else if (!string.IsNullOrEmpty(st.LastError))
                {
                    Toast(st.LastError, "err");
                }
            }
            catch (Exception ex)
            {
                _status.Connecting = false;
                ApplyStatus(_status);
                Toast("Ошибка: " + ex.Message, "err");
            }
        }

        private void ApplyStatus(CameraSessionStatus? st)
        {
            bool wasConnected = _status.Connected;
            _status = st ?? new CameraSessionStatus();

            BtnConnect.Classes.Remove("btn-primary");
            BtnConnect.Classes.Remove("btn-warn");
            BtnConnect.Classes.Remove("btn-danger");

            if (_status.Connecting)
            {
                BtnConnect.Content = "Отмена";
                BtnConnect.Classes.Add("btn-warn");
                BtnLprTogglePoll.IsEnabled = false;
                BtnRuleTogglePoll.IsEnabled = false;
            }
            else if (_status.Connected)
            {
                BtnConnect.Content = "Отключить";
                BtnConnect.Classes.Add("btn-danger");
                BtnLprTogglePoll.IsEnabled = true;
                BtnRuleTogglePoll.IsEnabled = true;
                SyncEnvFromStatus(_status);
                if (!wasConnected) ToggleCamPopover(false);
            }
            else
            {
                BtnConnect.Content = "Подключиться";
                BtnConnect.Classes.Add("btn-primary");
                BtnLprTogglePoll.IsEnabled = false;
                BtnRuleTogglePoll.IsEnabled = false;
            }

            foreach (Button b in new[] { BtnLprTogglePoll, BtnRuleTogglePoll })
            {
                b.Classes.Remove("btn-success");
                b.Classes.Remove("btn-warn");
                if (_status.Polling)
                {
                    b.Classes.Add("btn-warn");
                    SetBtnIconText(b, "pause", "Стоп опроса", "WarnFgBrush", true, 12);
                }
                else
                {
                    b.Classes.Add("btn-success");
                    SetBtnIconText(b, "play", "Старт опроса", "OkFgBrush", true, 12);
                }
            }

            List<string> parts = new List<string>();
            if (!string.IsNullOrEmpty(_status.DeviceModel)) parts.Add(_status.DeviceModel);
            else if (!string.IsNullOrEmpty(_status.DeviceType)) parts.Add(_status.DeviceType);
            if (!string.IsNullOrEmpty(_status.FirmwareVersion)) parts.Add(_status.FirmwareVersion);
            if (parts.Count == 0 && !string.IsNullOrEmpty(_status.SiteVersion)) parts.Add(_status.SiteVersion);
            CamModelText.Text = _status.Connected ? string.Join(" · ", parts) : "";
            CamErrText.Text = _status.LastError ?? "";
            CamPopStatus.IsVisible = !string.IsNullOrEmpty(CamModelText.Text) || !string.IsNullOrEmpty(CamErrText.Text);

            string evTxt = _events.Count > 0 ? ("Событий: " + _events.Count) : "";
            ReaderText.Text = evTxt;
            StandEventStat.Text = evTxt;
            UpdateCamPill();

            if (_status.Connected && _status.HasEnabledSnapshot && _status.EnabledDetectors != null)
            {
                HashSet<string> enabledSet = new HashSet<string>(_status.EnabledDetectors, StringComparer.OrdinalIgnoreCase);
                bool changed = false;
                foreach (string k in new[] { "LPR", "PID", "LCD", "SOD", "INTRUSION", "ENTER_REGION", "EXIT_REGION", "PD_VD" })
                {
                    if (_caps.TryGetValue(k, out CameraDetectorCap? cap) && cap.Supported == "yes")
                    {
                        bool on = enabledSet.Contains(k);
                        if (cap.Enabled != on) { cap.Enabled = on; changed = true; }
                    }
                }
                if (changed) RenderCheckSuites();
            }
        }

        private void SyncEnvFromStatus(CameraSessionStatus st)
        {
            string label = string.Join(" ", new[] { st.DeviceModel ?? st.DeviceType ?? "", st.FirmwareVersion ?? "" }.Where(x => !string.IsNullOrEmpty(x))).Trim();
            if (string.IsNullOrEmpty(label)) label = st.SiteVersion ?? "";
            if (string.IsNullOrEmpty(label)) return;
            if (string.IsNullOrWhiteSpace(LprEnvInput.Text)) LprEnvInput.Text = label;
            if (string.IsNullOrWhiteSpace(RuleEnvInput.Text)) RuleEnvInput.Text = label;
        }

        private async Task OpenSettingsAsync()
        {
            await SettingsDialog.ShowAsync(
                this,
                _api,
                _config,
                _configPath,
                _isDark,
                _newYearMode,
                IsWinterSeason(),
                t => ApplyTheme(t, false),
                ny => ApplyNewYearMode(ny, false),
                cfg => { _config = cfg; },
                (list, _) => { _config.Cameras = list; RenderCameraProfiles(); },
                (msg, type) => Toast(msg, type)
            );
        }

        private async Task OpenCustomFilesAsync(string initialTab, string preselectPresetId)
        {
            await CustomFilesDialog.ShowAsync(
                this,
                _api,
                _presets,
                _mediaRoots,
                _mediaTree,
                initialTab,
                preselectPresetId,
                nextPresets => { _presets = nextPresets; InvalidateConsoleCache(); RenderPresetsGrid(); RenderActivePresetConsole(_standState); },
                (roots, tree) => { _mediaRoots = roots; _mediaTree = tree; },
                folderId =>
                {
                    if (ChkAutoOpenStand.IsChecked == true) OpenOrFocusStandWindow();
                    _ = SendStandCmdAsync(new Dictionary<string, object> { { "action", "select_folder" }, { "folderId", folderId } });
                },
                (msg, type) => Toast(msg, type)
            );
        }

        public void OpenOrFocusStandWindow()
        {
            if (_standWindow != null)
            {
                if (_standWindow.WindowState == WindowState.Minimized) _standWindow.WindowState = WindowState.Normal;
                _standWindow.Show();
                _standWindow.Activate();
                _standWindow.ApplyState(_standState);
                return;
            }
            StandWindow sw = new StandWindow(_api);
            sw.Closed += (_, __) => { _standWindow = null; };
            _standWindow = sw;
            sw.Show();
            sw.ApplyState(_standState);
        }

        private void Toast(string message, string kind = "info", string? actionLabel = null, Action? action = null)
        {
            Border b = new Border
            {
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(3, 1, 1, 1),
                Padding = new Thickness(14, 10),
                MaxWidth = 420
            };
            b.Bind(Border.BackgroundProperty, Dyn("PanelBrush"));
            b.Bind(Border.BorderBrushProperty, Dyn(kind == "ok" ? "OkFgBrush" : kind == "err" ? "DangerFgBrush" : "AccentBrush"));
            b.Effect = new DropShadowEffect { BlurRadius = 22, OffsetY = 8, Color = Color.FromArgb(90, 0, 0, 0) };

            StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            TextBlock tb = new TextBlock { Text = message, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, MaxWidth = 300, VerticalAlignment = VerticalAlignment.Center };
            tb.Bind(TextBlock.ForegroundProperty, Dyn("FgBrush"));
            sp.Children.Add(tb);

            if (!string.IsNullOrEmpty(actionLabel) && action != null)
            {
                Button ab = new Button { Content = actionLabel, Classes = { "btn", "btn-sm" } };
                ab.Click += (_, __) => { action(); ToastHost.Children.Remove(b); };
                sp.Children.Add(ab);
            }
            b.Child = sp;
            ToastHost.Children.Add(b);

            DispatcherTimer dt = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(4500) };
            dt.Tick += (_, __) => { dt.Stop(); ToastHost.Children.Remove(b); };
            dt.Start();
        }

        private void ShutdownCleanly()
        {
            if (_isShuttingDown) return;
            _isShuttingDown = true;
            _logsTimer?.Stop();
            _fallbackPollTimer?.Stop();
            try { _cts.Cancel(); } catch { }
            try { _standWindow?.ForceDispose(); } catch { }
            _standWindow = null;
            try { PreviewVideo.Dispose(); } catch { }
            try { DisposePreviewBitmap(); } catch { }
            try { if (_trayIcon != null) { _trayIcon.IsVisible = false; _trayIcon.Dispose(); _trayIcon = null; } } catch { }
            try { _api.Dispose(); } catch { }
        }

        private static Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension Dyn(string key)
            => new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension(key);
    }
}
