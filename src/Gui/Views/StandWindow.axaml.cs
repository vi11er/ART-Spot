using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using DetectorQALab;
using DetectorQALab.Gui.Controls;
using DetectorQALab.Gui.Services;

namespace DetectorQALab.Gui.Views
{
    public partial class StandWindow : Window
    {
        private readonly ApiClient _api;
        private readonly VlcAudioPlayer _audioPlayer = new VlcAudioPlayer();
        private readonly DispatcherTimer _hudTimer;
        private readonly DispatcherTimer _lprTimer;
        private readonly Stopwatch _lprWatch = new Stopwatch();
        private readonly ScaleTransform _lprScale = new ScaleTransform(1, 1);
        private readonly RotateTransform _lprRotate = new RotateTransform(0);
        private readonly TransformGroup _lprTransforms = new TransformGroup();

        private Bitmap? _stageBitmap;
        private Bitmap? _lprBitmap;
        private string _currentRenderKey = "";
        private StandState? _lastState;
        private bool _lastPaused = false;
        private double _lprDurationSec = 5.0;
        private double _lprPlateScale = 1.0;
        private string _lprAnimMode = "approach";
        private WindowState _prevWindowState = WindowState.Normal;
        private bool _isDisposed = false;
        private bool _ownsApi = false;
        private System.Threading.CancellationTokenSource? _standaloneCts;

        public StandWindow(ApiClient api)
        {
            _api = api;
            InitializeComponent();

            AudioIconHost.Content = Icons.Make("rsd", 60, new SolidColorBrush(Color.Parse("#9686C4")), false, 1.75);
            FsIconHost.Content = Icons.Make("fullscreen", 15, Brushes.White, false, 1.9);

            _lprTransforms.Children.Add(_lprScale);
            _lprTransforms.Children.Add(_lprRotate);
            LprPlateWrap.RenderTransform = _lprTransforms;

            _hudTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            _hudTimer.Tick += (_, __) =>
            {
                _hudTimer.Stop();
                HudPanel.Opacity = 0;
                if (WindowState == WindowState.FullScreen)
                {
                    Cursor = new Cursor(StandardCursorType.None);
                }
            };

            _lprTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
            _lprTimer.Tick += OnLprAnimationTick;

            BtnFullscreen.Click += (_, __) => ToggleFullscreen();
            PointerMoved += (_, __) => ShowHudTemporarily();
            PointerPressed += (_, __) => ShowHudTemporarily();
            KeyDown += OnStandKeyDown;
            SizeChanged += (_, __) => UpdateLprPlateConstraints();
            Opened += (_, __) =>
            {
                Win32Dwm.ApplyWindowTheme(this, true);
                UpdateLprPlateConstraints();
                ShowHudTemporarily();
                if (_lastState != null) ApplyState(_lastState);
                if (_ownsApi) StartStandaloneSync();
            };
            Closed += (_, __) => Cleanup();
        }

        public void EnableStandaloneMode()
        {
            _ownsApi = true;
            _standaloneCts = new System.Threading.CancellationTokenSource();
        }

        private void StartStandaloneSync()
        {
            if (_standaloneCts == null) return;
            _api.StandStateReceived += ss => Dispatcher.UIThread.Post(() => ApplyState(ss));
            _api.StartSse(_standaloneCts.Token);
            _ = Task.Run(async () =>
            {
                try
                {
                    StandEnvelope env = await _api.GetStandStateAsync().ConfigureAwait(false);
                    if (env?.State != null && !_isDisposed)
                    {
                        Dispatcher.UIThread.Post(() => ApplyState(env.State));
                    }
                }
                catch (Exception ex)
                {
                    try { DetectorQALab.AppLogger.Warn("StandWindow", "Не удалось загрузить состояние стенда: " + ex.Message); } catch { }
                }
            });
        }

        private void UpdateLprPlateConstraints()
        {
            double w = Math.Max(320, Bounds.Width);
            double h = Math.Max(240, Bounds.Height);
            LprPlateImage.MaxWidth = w * 0.62;
            LprPlateImage.MaxHeight = h * 0.44;
        }

        private void ShowHudTemporarily()
        {
            HudPanel.Opacity = 1;
            Cursor = Cursor.Default;
            _hudTimer.Stop();
            _hudTimer.Start();
        }

        private void ToggleFullscreen()
        {
            if (WindowState == WindowState.FullScreen)
            {
                WindowState = _prevWindowState == WindowState.FullScreen ? WindowState.Normal : _prevWindowState;
                Cursor = Cursor.Default;
            }
            else
            {
                _prevWindowState = WindowState;
                WindowState = WindowState.FullScreen;
            }
            ShowHudTemporarily();
        }

        private void OnStandKeyDown(object? sender, KeyEventArgs e)
        {
            if (e.PhysicalKey == PhysicalKey.F || e.Key == Key.F)
            {
                ToggleFullscreen();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape && WindowState == WindowState.FullScreen)
            {
                ToggleFullscreen();
                e.Handled = true;
            }
            else if (e.Key == Key.Right)
            {
                SendCmdFire("next");
                e.Handled = true;
            }
            else if (e.Key == Key.Left)
            {
                SendCmdFire("prev");
                e.Handled = true;
            }
            else if (e.Key == Key.Space)
            {
                SendCmdFire("toggle_pause");
                e.Handled = true;
            }
            else if (e.PhysicalKey == PhysicalKey.B || e.Key == Key.B)
            {
                SendCmdFire("black");
                e.Handled = true;
            }
        }

        private void SendCmdFire(string action)
        {
            _ = _api.SendStandCommandAsync(new System.Collections.Generic.Dictionary<string, object> { { "action", action } });
        }

        public void ApplyState(StandState? st)
        {
            if (st == null || _isDisposed) return;
            _lastState = st;

            if (!Dispatcher.UIThread.CheckAccess())
            {
                Dispatcher.UIThread.Post(() => ApplyState(st));
                return;
            }

            MediaItem? item = st.CurrentItem;
            string mediaKey = string.Join("|", new object?[]
            {
                st.Mode,
                item != null ? item.Id : "",
                st.CurrentIndex,
                st.ActiveKind,
                st.LoopVideo,
                st.AllowAudio,
                st.ShowOverlayLabel,
                st.LprAnimMode,
                st.LprAnimDurationSec,
                st.LprPlateScale,
                st.LprBackdrop,
                st.LprBgColor,
                st.AnimSeq
            });

            if (mediaKey == _currentRenderKey)
            {
                if (st.Paused != _lastPaused)
                {
                    ApplyPauseState(st);
                }
                return;
            }

            _currentRenderKey = mediaKey;
            _lastPaused = st.Paused;
            HideAllMedia();

            if (st.Mode == "black")
            {
                if (st.ActiveKind == "lpr_animator") ApplyStageBackdrop(st);
                return;
            }

            if (st.Mode != "show" || item == null)
            {
                StageVideo.StopMedia();
                _audioPlayer.Stop();
                IdleHint.IsVisible = true;
                return;
            }

            ApplyStageBackdrop(st);
            string mediaPath = _api.ResolveMediaPath(item);

            if (st.ActiveKind == "lpr_animator" && item.Kind == "image")
            {
                _lprDurationSec = st.LprAnimDurationSec > 0 ? st.LprAnimDurationSec : 5.0;
                _lprPlateScale = st.LprPlateScale > 0 ? st.LprPlateScale : 1.0;
                _lprAnimMode = string.IsNullOrEmpty(st.LprAnimMode) ? "approach" : st.LprAnimMode;

                bool night = _lprAnimMode == "night_glow";
                HeadlightLeft.IsVisible = night;
                HeadlightRight.IsVisible = night;
                LprImgShadow.Effect = night
                    ? new DropShadowEffect { BlurRadius = 36, Color = Color.FromArgb(95, 255, 250, 220), OffsetX = 0, OffsetY = 0 }
                    : null;

                LoadBitmapAsync(_api, mediaPath, bmp =>
                {
                    if (_currentRenderKey != mediaKey || _isDisposed) { bmp?.Dispose(); return; }
                    Bitmap? old = _lprBitmap;
                    _lprBitmap = bmp;
                    LprPlateImage.Source = bmp;
                    VlcVideoSurface.ScheduleBitmapDispose(old);
                });

                LprStage.IsVisible = true;
                _lprWatch.Reset();
                ApplyLprFrame(0);
                if (!st.Paused && _lprAnimMode != "static")
                {
                    _lprWatch.Start();
                    _lprTimer.Start();
                }
            }
            else if (item.Kind == "image")
            {
                StageImage.IsVisible = true;
                LoadBitmapAsync(_api, mediaPath, bmp =>
                {
                    if (_currentRenderKey != mediaKey || _isDisposed) { bmp?.Dispose(); return; }
                    Bitmap? old = _stageBitmap;
                    _stageBitmap = bmp;
                    StageImage.Source = bmp;
                    VlcVideoSurface.ScheduleBitmapDispose(old);
                });
            }
            else if (item.Kind == "video")
            {
                StageVideo.IsVisible = true;
                StageVideo.PlayMedia(mediaPath, st.LoopVideo, st.AllowAudio, st.Paused);
            }
            else if (item.Kind == "audio")
            {
                AudioTitleText.Text = string.IsNullOrEmpty(item.ExpectedLabel) ? item.FileName : item.ExpectedLabel;
                AudioCard.IsVisible = true;
                bool loopSingle = st.TotalItems <= 1 && st.LoopVideo;
                _audioPlayer.Play(mediaPath, loopSingle, st.Paused);
            }

            if (st.ShowOverlayLabel)
            {
                OverlayLabelText.Text = string.IsNullOrEmpty(item.ExpectedLabel) ? item.FileName : item.ExpectedLabel;
                OverlayLabelBorder.IsVisible = true;
            }
        }

        private void ApplyStageBackdrop(StandState st)
        {
            RoadBackdrop.IsVisible = false;
            SolidBackdrop.IsVisible = false;

            if (st.ActiveKind == "lpr_animator" && st.Mode == "show")
            {
                if (st.LprAnimMode == "night_glow")
                {
                    SolidBackdrop.Background = Brushes.Black;
                    SolidBackdrop.IsVisible = true;
                    return;
                }
                string bg = string.IsNullOrEmpty(st.LprBgColor) ? "road" : st.LprBgColor;
                if (string.Equals(bg, "road", StringComparison.OrdinalIgnoreCase))
                {
                    RoadBackdrop.IsVisible = true;
                }
                else
                {
                    try { SolidBackdrop.Background = new SolidColorBrush(Color.Parse(bg)); }
                    catch { SolidBackdrop.Background = Brushes.Black; }
                    SolidBackdrop.IsVisible = true;
                }
            }
            else
            {
                SolidBackdrop.Background = Brushes.Black;
                SolidBackdrop.IsVisible = true;
            }
        }

        private void ApplyPauseState(StandState st)
        {
            _lastPaused = st.Paused;
            if (st.Mode != "show" || st.CurrentItem == null) return;

            if (st.ActiveKind == "lpr_animator")
            {
                if (st.Paused)
                {
                    _lprWatch.Stop();
                    _lprTimer.Stop();
                }
                else if (_lprAnimMode != "static")
                {
                    _lprWatch.Start();
                    _lprTimer.Start();
                }
            }
            else if (st.CurrentItem.Kind == "video")
            {
                StageVideo.SetPaused(st.Paused);
            }
            else if (st.CurrentItem.Kind == "audio")
            {
                _audioPlayer.SetPaused(st.Paused);
            }
        }

        private void HideAllMedia()
        {
            _lprTimer.Stop();
            _lprWatch.Stop();
            StageImage.IsVisible = false;
            StageImage.Source = null;
            StageVideo.IsVisible = false;
            StageVideo.StopMedia();
            LprStage.IsVisible = false;
            HeadlightLeft.IsVisible = false;
            HeadlightRight.IsVisible = false;
            AudioCard.IsVisible = false;
            _audioPlayer.Stop();
            IdleHint.IsVisible = false;
            OverlayLabelBorder.IsVisible = false;
            RoadBackdrop.IsVisible = false;
            SolidBackdrop.IsVisible = false;
        }

        private void OnLprAnimationTick(object? sender, EventArgs e)
        {
            double t = _lprDurationSec > 0 ? Math.Clamp(_lprWatch.Elapsed.TotalSeconds / _lprDurationSec, 0.0, 1.0) : 1.0;
            ApplyLprFrame(t);
            if (t >= 1.0)
            {
                _lprTimer.Stop();
            }
        }

        private void ApplyLprFrame(double t)
        {
            double s = _lprPlateScale;
            double rot = 0;

            if (_lprAnimMode == "approach" || _lprAnimMode == "night_glow")
            {
                s = (0.28 + (1.55 - 0.28) * t) * _lprPlateScale;
                rot = 0;
            }
            else if (_lprAnimMode == "rotate")
            {
                double e = EaseInOut(t);
                if (e <= 0.30)
                {
                    double p = e / 0.30;
                    rot = -22.0 + 22.0 * p;
                    s = (0.72 + (1.0 - 0.72) * p) * _lprPlateScale;
                }
                else if (e <= 0.65)
                {
                    double p = (e - 0.30) / 0.35;
                    rot = 0.0 + 22.0 * p;
                    s = 1.0 * _lprPlateScale;
                }
                else
                {
                    double p = (e - 0.65) / 0.35;
                    rot = 22.0 - 22.0 * p;
                    s = (1.0 + (0.92 - 1.0) * p) * _lprPlateScale;
                }
            }
            else
            {
                s = _lprPlateScale;
                rot = 0;
            }

            _lprScale.ScaleX = s;
            _lprScale.ScaleY = s;
            _lprRotate.Angle = rot;
        }

        private static double EaseInOut(double x)
        {
            return x < 0.5 ? 2 * x * x : 1 - Math.Pow(-2 * x + 2, 2) / 2;
        }

        private static void LoadBitmapAsync(ApiClient api, string pathOrUrl, Action<Bitmap?> onLoaded)
        {
            Task.Run(async () =>
            {
                Bitmap? bmp = null;
                try
                {
                    if (File.Exists(pathOrUrl))
                    {
                        using FileStream fs = new FileStream(pathOrUrl, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                        bmp = new Bitmap(fs);
                    }
                    else if (pathOrUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                    {
                        byte[] bytes = await api.DownloadBytesAsync(pathOrUrl).ConfigureAwait(false);
                        using MemoryStream ms = new MemoryStream(bytes);
                        bmp = new Bitmap(ms);
                    }
                }
                catch { }
                Dispatcher.UIThread.Post(() => onLoaded(bmp));
            });
        }

        public void ForceDispose()
        {
            Cleanup();
            try { Close(); } catch { }
        }

        private void Cleanup()
        {
            if (_isDisposed) return;
            _isDisposed = true;
            _hudTimer.Stop();
            _lprTimer.Stop();
            _lprWatch.Stop();
            StageVideo.Dispose();
            _audioPlayer.Dispose();
            _stageBitmap?.Dispose();
            _stageBitmap = null;
            _lprBitmap?.Dispose();
            _lprBitmap = null;
            if (_standaloneCts != null)
            {
                try { _standaloneCts.Cancel(); } catch { }
                try { _standaloneCts.Dispose(); } catch { }
                _standaloneCts = null;
            }
            if (_ownsApi)
            {
                try { _api.Dispose(); } catch { }
            }
        }
    }
}
