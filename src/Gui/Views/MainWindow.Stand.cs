using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using DetectorQALab;
using DetectorQALab.Gui.Controls;
using DetectorQALab.Gui.Services;

namespace DetectorQALab.Gui.Views
{
    public partial class MainWindow
    {
        private static readonly (string id, string label)[] LprModes =
        {
            ("approach", "Приближение"),
            ("rotate", "Поворот"),
            ("night_glow", "Ночной"),
            ("static", "Статика")
        };

        private static readonly (double val, string label)[] LprSpeeds =
        {
            (3, "3 с"),
            (5, "5 с"),
            (8, "8 с")
        };

        private static readonly (double val, string label)[] LprScales =
        {
            (0.65, "Мелкий"),
            (1.0, "Средний"),
            (1.35, "Крупный")
        };

        private static readonly (string id, string label)[] LprBackdrops =
        {
            ("road", "Асфальт"),
            ("#ffffff", "Белый"),
            ("#6b7280", "Серый"),
            ("#000000", "Чёрный")
        };

        private static readonly (string id, string label)[] LprRegions =
        {
            ("all", "Все"),
            ("ru", "Россия"),
            ("group:cis", "СНГ"),
            ("group:arab", "Арабские"),
            ("us", "США"),
            ("group:europe", "Европа")
        };

        private static readonly Dictionary<string, string> GroupNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["regions"] = "Регионы",
            ["russia"] = "Россия",
            ["all"] = "Все страны",
            ["cis"] = "СНГ и регионы",
            ["arab"] = "Арабские страны",
            ["usa"] = "США",
            ["europe"] = "Европа"
        };

        private sealed class PresetCardRef
        {
            public string PresetId = "";
            public Button Card = null!;
            public Border IcoBadge = null!;
            public Border CodePill = null!;
            public TextBlock CodeTb = null!;
        }

        private static readonly IBrush PauseIconBrush = new SolidColorBrush(Color.Parse("#ECEEF3"));

        private readonly Dictionary<string, PresetCardRef> _presetCards = new Dictionary<string, PresetCardRef>(StringComparer.OrdinalIgnoreCase);
        private string _lastPresetsSignature = "";
        private string _highlightedPresetId = "";

        private Bitmap? _previewBitmap;
        private string _previewKey = "";
        private string _lastConsoleKey = "";
        private string _lastLprKey = "";
        private bool? _lastPauseIconState = null;
        private int _lastGridCols = 4;
        private bool _suppressLprSelectEvents = false;
        private bool _suppressTimingEvents = false;

        private void InvalidateConsoleCache()
        {
            _lastConsoleKey = "";
            _lastLprKey = "";
        }

        private void WireStandEvents()
        {
            BtnStandPlay.Click += (_, __) => _ = SendStandCmdAsync(ReadTimingPayload("play"));
            BtnStandStop.Click += (_, __) => _ = SendStandCmdAsync(new Dictionary<string, object> { { "action", "stop" } });
            BtnStandPausePlay.Click += (_, __) => _ = SendStandCmdAsync(new Dictionary<string, object> { { "action", "toggle_pause" } });
            BtnStandPrev.Click += (_, __) => _ = SendStandCmdAsync(new Dictionary<string, object> { { "action", "prev" } });
            BtnStandNext.Click += (_, __) => _ = SendStandCmdAsync(new Dictionary<string, object> { { "action", "next" } });

            InpSlideSec.LostFocus += (_, __) => SendTimingIfActive();
            InpBlackSec.LostFocus += (_, __) => SendTimingIfActive();
            InpSlideSec.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) SendTimingIfActive(); };
            InpBlackSec.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) SendTimingIfActive(); };
            ChkLoopVideo.IsCheckedChanged += (_, __) => { if (!_suppressTimingEvents) SendTimingIfActive(); };
            ChkShowLabel.IsCheckedChanged += (_, __) => { if (!_suppressTimingEvents) SendTimingIfActive(); };

            LprCountrySelect.SelectionChanged += (_, __) =>
            {
                if (_suppressLprSelectEvents) return;
                string cid = (LprCountrySelect.SelectedItem as ComboBoxItem)?.Tag as string ?? "ru";
                _ = SendStandCmdAsync(new Dictionary<string, object> { { "action", "set_lpr_options" }, { "lprCountry", cid }, { "lprPlateType", "all" } });
            };
            LprTypeSelect.SelectionChanged += (_, __) =>
            {
                if (_suppressLprSelectEvents) return;
                string cid = (LprCountrySelect.SelectedItem as ComboBoxItem)?.Tag as string ?? "ru";
                string tid = (LprTypeSelect.SelectedItem as ComboBoxItem)?.Tag as string ?? "all";
                _ = SendStandCmdAsync(new Dictionary<string, object> { { "action", "set_lpr_options" }, { "lprCountry", cid }, { "lprPlateType", tid } });
            };
            ChkLprLoopSingle.IsCheckedChanged += (_, __) =>
            {
                if (_suppressLprSelectEvents) return;
                _ = SendStandCmdAsync(new Dictionary<string, object> { { "action", "set_lpr_options" }, { "lprLoopSingle", ChkLprLoopSingle.IsChecked == true } });
            };
            BtnLprCustomColor.Click += async (_, __) =>
            {
                string cur = (_standState.LprBgColor ?? "").StartsWith("#") ? _standState.LprBgColor : "#374151";
                string? hex = await HelperDialogs.PromptAsync(this, "Цвет фона номеров", "Введите HEX-цвет (например #374151):", cur);
                if (string.IsNullOrWhiteSpace(hex)) return;
                hex = hex.Trim();
                if (!hex.StartsWith("#")) hex = "#" + hex;
                try
                {
                    _ = Color.Parse(hex);
                    _ = SendStandCmdAsync(new Dictionary<string, object> { { "action", "set_lpr_options" }, { "lprBgColor", hex } });
                }
                catch { Toast("Некорректный HEX-цвет", "err"); }
            };

            PresetsScroll.SizeChanged += (_, __) =>
            {
                double w = PresetsScroll.Bounds.Width;
                int cols = w < 520 ? 2 : (w < 680 ? 3 : 4);
                if (cols != _lastGridCols)
                {
                    _lastGridCols = cols;
                    RenderPresetsGrid();
                }
            };
        }

        private void SendTimingIfActive()
        {
            _ = SendStandCmdAsync(ReadTimingPayload("settings"));
        }

        private Dictionary<string, object> ReadTimingPayload(string action)
        {
            double sd = 5.0;
            double bg = 2.0;
            double.TryParse((InpSlideSec.Text ?? "").Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out sd);
            double.TryParse((InpBlackSec.Text ?? "").Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out bg);
            if (sd < 0.5) sd = 5.0;
            if (bg < 0) bg = 0;

            return new Dictionary<string, object>
            {
                { "action", action },
                { "slideDurationSec", sd },
                { "blackGapSec", bg },
                { "loopVideo", ChkLoopVideo.IsChecked == true },
                { "showOverlayLabel", ChkShowLabel.IsChecked == true }
            };
        }

        private static string CleanVariantLabel(string? label)
        {
            return Regex.Replace(label ?? "", @"\s*\(zen_[A-Za-z0-9_-]+\)\s*$", "", RegexOptions.IgnoreCase).Trim();
        }

        private string ComputePresetsSignature()
        {
            int cCount = _lprCatalog.Countries?.Count ?? 0;
            int pCount = _lprCatalog.Plates?.Count ?? 0;
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            sb.Append(_lastGridCols).Append('|').Append(cCount).Append('|').Append(pCount).Append('|');
            foreach (DetectorPreset p in _presets)
            {
                PresetVariant? defVar = (p.Variants ?? new List<PresetVariant>()).FirstOrDefault(v => v.IsFavorite) ?? p.Variants?.FirstOrDefault();
                sb.Append(p.Id).Append(':').Append(p.Category).Append(':').Append(p.Title).Append(':').Append(p.Code)
                  .Append(':').Append(defVar?.Id).Append(':').Append(defVar?.Label).Append(':').Append(defVar?.ItemCount ?? 0).Append(';');
            }
            return sb.ToString();
        }

        private void UpdateActivePresetCardHighlight(string prevPresetId, string nextPresetId)
        {
            if (string.Equals(prevPresetId, nextPresetId, StringComparison.OrdinalIgnoreCase)) return;

            if (!string.IsNullOrEmpty(prevPresetId) && _presetCards.TryGetValue(prevPresetId, out PresetCardRef? oldRef))
            {
                SetPresetCardVisual(oldRef, false);
            }
            if (!string.IsNullOrEmpty(nextPresetId) && _presetCards.TryGetValue(nextPresetId, out PresetCardRef? newRef))
            {
                SetPresetCardVisual(newRef, true);
            }
            _highlightedPresetId = nextPresetId ?? "";
        }

        private static void SetPresetCardVisual(PresetCardRef r, bool isActive)
        {
            r.Card.Classes.Set("active", isActive);
            r.IcoBadge.Bind(Border.BackgroundProperty, Dyn(isActive ? "AccentBrush" : "ChipBrush"));
            r.IcoBadge.Child = Icons.MakeRes(r.PresetId, 16, isActive ? "AccentFgBrush" : "DimBrush", false, 2.0);
            r.CodePill.Bind(Border.BackgroundProperty, Dyn(isActive ? "BedHoverBrush" : "ChipBrush"));
            r.CodeTb.Bind(TextBlock.ForegroundProperty, Dyn(isActive ? "TimeBrush" : "DimBrush"));
        }

        private void RenderPresetsGrid()
        {
            string sig = ComputePresetsSignature();
            if (sig == _lastPresetsSignature && _presetCards.Count == _presets.Count && _presets.Count > 0)
            {
                UpdateActivePresetCardHighlight(_highlightedPresetId, _standState.ActivePresetId ?? "");
                return;
            }
            _lastPresetsSignature = sig;
            _presetCards.Clear();
            PresetsHost.Children.Clear();
            if (_presets.Count == 0)
            {
                Border empty = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Padding = new Thickness(22) };
                empty.Bind(Border.BorderBrushProperty, Dyn("BorderStrongBrush"));
                empty.Child = new TextBlock { Text = "Пресеты не найдены (проверьте media/presets.json).", Classes = { "dim" }, HorizontalAlignment = HorizontalAlignment.Center };
                PresetsHost.Children.Add(empty);
                return;
            }

            List<DetectorPreset> detectors = _presets.Where(p => !string.Equals(p.Category, "extra", StringComparison.OrdinalIgnoreCase)).ToList();
            List<DetectorPreset> extras = _presets.Where(p => string.Equals(p.Category, "extra", StringComparison.OrdinalIgnoreCase)).ToList();

            if (detectors.Count > 0)
            {
                PresetsHost.Children.Add(MakeSectionHeader("target", "Детекторы", detectors.Count, false));
                PresetsHost.Children.Add(MakePresetUniformGrid(detectors));
            }

            if (extras.Count > 0)
            {
                Border div = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Margin = new Thickness(0, 18, 0, 0), Padding = new Thickness(0, 14, 0, 0) };
                div.Bind(Border.BorderBrushProperty, Dyn("BorderSubtleBrush"));
                div.Child = MakeSectionHeader("settings", "Атрибуты", extras.Count, false);
                PresetsHost.Children.Add(div);
                PresetsHost.Children.Add(MakePresetUniformGrid(extras));
            }
            _highlightedPresetId = _standState.ActivePresetId ?? "";
        }

        private Control MakeSectionHeader(string iconKey, string title, int count, bool topMargin)
        {
            Grid g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, topMargin ? 12 : 0, 0, 12) };
            StackPanel left = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
            left.Children.Add(Icons.MakeRes(iconKey, 15, "TimeBrush", false, 1.85));
            TextBlock tb = new TextBlock { Text = title, FontSize = 13, FontWeight = FontWeight.Bold };
            tb.Bind(TextBlock.ForegroundProperty, Dyn("FgBrush"));
            left.Children.Add(tb);

            Border pill = new Border { Classes = { "pill" } };
            pill.Child = new TextBlock { Text = count.ToString() };
            Grid.SetColumn(pill, 1);

            g.Children.Add(left);
            g.Children.Add(pill);
            return g;
        }

        private Control MakePresetUniformGrid(List<DetectorPreset> list)
        {
            UniformGrid ug = new UniformGrid { Columns = Math.Max(2, _lastGridCols) };
            foreach (DetectorPreset p in list)
            {
                Button card = MakePresetCard(p);
                card.Margin = new Thickness(0, 0, 12, 12);
                ug.Children.Add(card);
            }
            return ug;
        }

        private Button MakePresetCard(DetectorPreset p)
        {
            bool isActive = string.Equals(_standState.ActivePresetId, p.Id, StringComparison.OrdinalIgnoreCase);
            PresetVariant? defVar = (p.Variants ?? new List<PresetVariant>()).FirstOrDefault(v => v.IsFavorite) ?? p.Variants?.FirstOrDefault();

            int cCount = Math.Max(0, (_lprCatalog.Countries ?? new List<LprCountryInfo>()).Count(c => c.Id != "all"));
            int pCount = _lprCatalog.Plates?.Count ?? 0;
            string countBadge = p.Id == "lpr"
                ? (cCount > 0 ? (cCount + " стран · " + pCount + " фото") : "Номера")
                : (defVar != null && defVar.ItemCount > 1 ? (defVar.ItemCount + " шт.")
                : (p.Kind == "video" ? "Видео ∞" : p.Kind == "audio" ? "Звук" : "Слайд"));

            string rawDefLabel = defVar?.Label ?? "";
            string defLabel = CleanVariantLabel(rawDefLabel);

            // Icon badge
            Border icoBadge = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(8) };
            icoBadge.Bind(Border.BackgroundProperty, Dyn(isActive ? "AccentBrush" : "ChipBrush"));
            icoBadge.Child = Icons.MakeRes(p.Id, 16, isActive ? "AccentFgBrush" : "DimBrush", false, 2.0);

            // Code pill
            Border codePill = new Border { CornerRadius = new CornerRadius(999), Padding = new Thickness(7, 2), VerticalAlignment = VerticalAlignment.Center };
            codePill.Bind(Border.BackgroundProperty, Dyn(isActive ? "BedHoverBrush" : "ChipBrush"));
            TextBlock codeTb = new TextBlock { Text = p.Code, FontSize = 10, FontWeight = FontWeight.Bold, LetterSpacing = 0.4 };
            codeTb.Bind(TextBlock.ForegroundProperty, Dyn(isActive ? "TimeBrush" : "DimBrush"));
            codePill.Child = codeTb;

            Grid head = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
            Grid.SetColumn(codePill, 2);
            head.Children.Add(icoBadge);
            head.Children.Add(codePill);

            TextBlock titleTb = new TextBlock
            {
                Text = p.Title,
                FontSize = 13,
                FontWeight = FontWeight.Bold,
                TextWrapping = TextWrapping.Wrap,
                MaxLines = 2,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            titleTb.Bind(TextBlock.ForegroundProperty, Dyn("FgBrush"));

            TextBlock footTb = new TextBlock
            {
                Text = defLabel + " · " + countBadge,
                FontSize = 11.5,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Bottom
            };
            footTb.Bind(TextBlock.ForegroundProperty, Dyn("DimBrush"));

            Grid layout = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
            titleTb.Margin = new Thickness(0, 9, 0, 6);
            Grid.SetRow(titleTb, 1);
            Grid.SetRow(footTb, 2);
            layout.Children.Add(head);
            layout.Children.Add(titleTb);
            layout.Children.Add(footTb);

            Button btn = new Button { Content = layout, Classes = { "preset-card" } };
            btn.Classes.Set("active", isActive);
            ToolTip.SetTip(btn, string.IsNullOrEmpty(p.Description) ? (rawDefLabel + " · " + countBadge) : p.Description);
            string pid = p.Id;
            btn.Click += (_, __) => _ = LaunchPresetAsync(pid, "");

            _presetCards[pid] = new PresetCardRef
            {
                PresetId = pid,
                Card = btn,
                IcoBadge = icoBadge,
                CodePill = codePill,
                CodeTb = codeTb
            };
            return btn;
        }

        private async Task LaunchPresetAsync(string presetId, string variantId)
        {
            if (ChkAutoOpenStand.IsChecked == true) OpenOrFocusStandWindow();
            await SendStandCmdAsync(new Dictionary<string, object>
            {
                { "action", "launch_preset" },
                { "presetId", presetId },
                { "variantId", variantId ?? "" }
            });
        }

        private async Task SetFavoriteVariantAsync(string presetId, string variantId, string label)
        {
            try
            {
                _presets = await _api.SetFavoriteVariantAsync(presetId, variantId);
                InvalidateConsoleCache();
                RenderPresetsGrid();
                RenderActivePresetConsole(_standState);
                Toast("Избранное: " + label, "ok");
            }
            catch (Exception ex) { Toast("Ошибка сохранения избранного: " + ex.Message, "err"); }
        }

        private async Task SendStandCmdAsync(Dictionary<string, object> payload)
        {
            try
            {
                StandEnvelope env = await _api.SendStandCommandAsync(payload);
                if (env.Items != null) _standItems = env.Items;
                ApplyStandState(env.State);
            }
            catch (Exception ex) { Toast("Ошибка стенда: " + ex.Message, "err"); }
        }

        private void ApplyStandState(StandState? st)
        {
            st ??= new StandState();
            string prevPreset = _standState.ActivePresetId ?? "";
            _standState = st;
            _standWindow?.ApplyState(st);

            bool isIdle = string.IsNullOrEmpty(st.Mode) || st.Mode == "idle";
            bool isPaused = !isIdle && st.Paused;
            bool isAutoRunning = !isIdle && !isPaused && (st.AutoPlay || st.ActiveKind == "video" || st.ActiveKind == "audio");

            // Badge
            StandPhaseBadge.Classes.Remove("pill-green");
            StandPhaseBadge.Classes.Remove("pill-yellow");
            StandPhaseBadge.Classes.Remove("pill-blue");
            if (isPaused) { StandPhaseBadge.Classes.Add("pill-yellow"); StandPhaseBadgeText.Text = "Пауза"; }
            else if (st.Mode == "show" && st.AutoPlay) { StandPhaseBadge.Classes.Add("pill-green"); StandPhaseBadgeText.Text = st.ActiveKind == "lpr_animator" ? "Анимация" : "Авто-показ"; }
            else if (st.Mode == "show") { StandPhaseBadge.Classes.Add("pill-blue"); StandPhaseBadgeText.Text = st.ActiveKind == "video" ? "Видео ∞" : "Показ"; }
            else if (st.Mode == "black") { StandPhaseBadge.Classes.Add("pill-yellow"); StandPhaseBadgeText.Text = "Пауза экрана"; }
            else { StandPhaseBadgeText.Text = "Ожидание"; }

            // Transport buttons
            BtnStandPlay.Classes.Set("btn-primary", isAutoRunning);
            IcoStandAuto.Content = Icons.MakeRes("play", 12, isAutoRunning ? "AccentFgBrush" : "FgBrush", true);
            BtnStandStop.Classes.Set("active", isIdle);
            BtnStandPausePlay.IsEnabled = !isIdle;
            BtnStandPausePlay.Classes.Set("is-paused", isPaused);
            if (_lastPauseIconState != isPaused)
            {
                _lastPauseIconState = isPaused;
                if (isPaused)
                {
                    BtnStandPausePlay.Content = Icons.MakeRes("play", 17, "WarnFgBrush", true);
                    ToolTip.SetTip(BtnStandPausePlay, "Продолжить");
                }
                else
                {
                    BtnStandPausePlay.Content = Icons.Make("pause", 17, PauseIconBrush, true);
                    ToolTip.SetTip(BtnStandPausePlay, "Пауза");
                }
            }

            // Index text
            string idxText = "0 / 0";
            if (st.TotalItems > 1 && st.CurrentIndex >= 0)
            {
                idxText = (st.CurrentIndex + 1) + " / " + st.TotalItems;
            }
            else if (!string.IsNullOrEmpty(st.ActivePresetId))
            {
                DetectorPreset? ap = _presets.FirstOrDefault(p => p.Id == st.ActivePresetId);
                List<PresetVariant> av = ap?.Variants?.Where(v => v.Available).ToList() ?? new List<PresetVariant>();
                if (av.Count > 1)
                {
                    int vi = Math.Max(0, av.FindIndex(v => v.Id == st.ActiveVariantId));
                    idxText = (vi + 1) + " / " + av.Count;
                }
                else if (st.TotalItems > 0 && st.CurrentIndex >= 0) idxText = (st.CurrentIndex + 1) + " / " + st.TotalItems;
            }
            else if (st.TotalItems > 0 && st.CurrentIndex >= 0) idxText = (st.CurrentIndex + 1) + " / " + st.TotalItems;

            StandCurIndex.Text = idxText;
            StandCurFile.Text = st.CurrentItem?.FileName ?? "—";
            MetaFileRow.IsVisible = !isIdle || st.CurrentItem != null;

            _suppressTimingEvents = true;
            if (!InpSlideSec.IsFocused) InpSlideSec.Text = (st.SlideDurationSec > 0 ? st.SlideDurationSec : 5).ToString(CultureInfo.InvariantCulture);
            if (!InpBlackSec.IsFocused) InpBlackSec.Text = st.BlackGapSec.ToString(CultureInfo.InvariantCulture);
            ChkLoopVideo.IsChecked = st.LoopVideo;
            ChkShowLabel.IsChecked = st.ShowOverlayLabel;
            _suppressTimingEvents = false;

            string kind = st.ActiveKind ?? "";
            bool showSlide = !isIdle && (kind == "slideshow" || kind == "lpr_animator");
            bool showLoop = isIdle || kind == "video" || kind == "audio";
            WrapSlideSec.IsVisible = showSlide;
            WrapBlackSec.IsVisible = showSlide;
            ChkLoopVideo.IsVisible = showLoop;

            UpdatePreview(st, isIdle, isPaused);

            if (!string.Equals(prevPreset, st.ActivePresetId ?? "", StringComparison.OrdinalIgnoreCase))
            {
                UpdateActivePresetCardHighlight(prevPreset, st.ActivePresetId ?? "");
            }
            RenderActivePresetConsole(st);
        }

        private void UpdatePreview(StandState st, bool isIdle, bool isPaused)
        {
            MediaItem? cur = st.CurrentItem;
            string nextKey = isIdle ? "idle" : st.Mode == "black" ? "black" : cur == null ? "empty" : (cur.Kind + ":" + cur.Id);
            if (nextKey == _previewKey)
            {
                if (cur != null && cur.Kind == "video" && !isIdle && st.Mode != "black")
                {
                    PreviewVideo.SetPaused(isPaused);
                }
                return;
            }

            _previewKey = nextKey;
            PreviewImage.IsVisible = false;
            PreviewImage.Source = null;
            PreviewVideo.IsVisible = false;
            PreviewVideo.StopMedia();
            PreviewPlaceholder.IsVisible = false;

            if (isIdle)
            {
                DisposePreviewBitmap();
                PreviewPlaceholderIcon.Content = Icons.MakeRes("camera", 24, "DimBrush", false, 1.75);
                PreviewPlaceholderText.Text = (!string.IsNullOrEmpty(st.ActivePresetId) || !string.IsNullOrEmpty(st.ActiveFolderId)) ? "Остановлено" : "Выберите детектор";
                PreviewPlaceholder.IsVisible = true;
            }
            else if (st.Mode == "black")
            {
                DisposePreviewBitmap();
                PreviewPlaceholderIcon.Content = Icons.MakeRes("pause", 22, "DimBrush", false, 1.8);
                PreviewPlaceholderText.Text = "Пауза между кадрами";
                PreviewPlaceholder.IsVisible = true;
            }
            else if (cur == null)
            {
                DisposePreviewBitmap();
                PreviewPlaceholderIcon.Content = Icons.MakeRes("camera", 24, "DimBrush", false, 1.75);
                PreviewPlaceholderText.Text = "Выберите детектор";
                PreviewPlaceholder.IsVisible = true;
            }
            else if (cur.Kind == "image")
            {
                string path = _api.ResolveMediaPath(cur);
                string keySnap = nextKey;
                PreviewImage.IsVisible = true;
                Task.Run(async () =>
                {
                    Bitmap? bmp = null;
                    try
                    {
                        if (File.Exists(path))
                        {
                            using FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                            bmp = Bitmap.DecodeToWidth(fs, 640);
                        }
                        else
                        {
                            byte[] bytes = await _api.DownloadBytesAsync(path).ConfigureAwait(false);
                            using MemoryStream ms = new MemoryStream(bytes);
                            bmp = Bitmap.DecodeToWidth(ms, 640);
                        }
                    }
                    catch { }
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (_previewKey != keySnap || _isShuttingDown) { bmp?.Dispose(); return; }
                        DisposePreviewBitmap();
                        _previewBitmap = bmp;
                        PreviewImage.Source = bmp;
                    });
                });
            }
            else if (cur.Kind == "video")
            {
                DisposePreviewBitmap();
                PreviewVideo.IsVisible = true;
                PreviewVideo.PlayMedia(_api.ResolveMediaPath(cur), true, false, isPaused);
            }
            else
            {
                DisposePreviewBitmap();
                PreviewPlaceholderIcon.Content = Icons.MakeRes("rsd", 24, "TimeBrush", false, 1.75);
                PreviewPlaceholderText.Text = "Аудио · " + cur.FileName;
                PreviewPlaceholder.IsVisible = true;
            }
        }

        private void DisposePreviewBitmap()
        {
            Bitmap? old = _previewBitmap;
            _previewBitmap = null;
            VlcVideoSurface.ScheduleBitmapDispose(old);
        }

        private void RenderActivePresetConsole(StandState st)
        {
            bool isLpr = st.ActiveKind == "lpr_animator";
            string consoleKey = (st.ActivePresetId ?? "") + "|" + (st.ActiveVariantId ?? "") + "|" + (st.ActiveFolderName ?? "") + "|" + (st.ActiveKind ?? "");
            if (consoleKey == _lastConsoleKey)
            {
                if (isLpr) RenderLprControls(st);
                return;
            }
            _lastConsoleKey = consoleKey;

            VariantsWrap.Children.Clear();
            DetectorPreset? preset = _presets.FirstOrDefault(p => string.Equals(p.Id, st.ActivePresetId, StringComparison.OrdinalIgnoreCase));
            if (preset != null)
            {
                ConsoleTitle.Text = preset.Title;
                string modeTxt = preset.Kind == "lpr_animator" ? "Анимация номеров"
                    : preset.Kind == "video" ? "Видео ∞"
                    : preset.Kind == "audio" ? "Аудио"
                    : "Слайд-шоу";
                ConsoleSub.Text = preset.Code + " · " + modeTxt;

                if (preset.Id != "lpr")
                {
                    List<PresetVariant> vars = preset.Variants ?? new List<PresetVariant>();
                    bool showStars = vars.Count > 1;
                    foreach (PresetVariant v in vars)
                    {
                        string cleanLbl = CleanVariantLabel(v.Label);
                        string dispLbl = cleanLbl + (v.ItemCount > 1 ? (" (" + v.ItemCount + ")") : "");
                        bool isActive = string.Equals(st.ActiveVariantId, v.Id, StringComparison.OrdinalIgnoreCase);

                        if (showStars || v.IsCustom)
                        {
                            StackPanel chipWrap = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 6, 6) };
                            Button vb = new Button { Content = dispLbl, Classes = { "variant-btn", "has-side" }, IsEnabled = v.Available };
                            vb.Classes.Set("active", isActive);
                            ToolTip.SetTip(vb, v.Label);
                            string pid = preset.Id, vid = v.Id;
                            vb.Click += (_, __) => _ = LaunchPresetAsync(pid, vid);
                            chipWrap.Children.Add(vb);

                            if (showStars)
                            {
                                string starBrush = isActive ? (v.IsFavorite ? "StarActiveBrush" : "AccentFgBrush") : (v.IsFavorite ? "StarGoldBrush" : "MutedBrush");
                                Button sb = new Button { Content = Icons.MakeStar(12, v.IsFavorite, starBrush), Classes = { "variant-side" } };
                                sb.Classes.Set("parent-active", isActive);
                                sb.Classes.Set("mid", v.IsCustom);
                                ToolTip.SetTip(sb, v.IsFavorite ? "Избранное видео по умолчанию" : "Сделать избранным по умолчанию");
                                sb.Click += (_, __) => _ = SetFavoriteVariantAsync(pid, vid, cleanLbl);
                                chipWrap.Children.Add(sb);
                            }

                            if (v.IsCustom)
                            {
                                Button db = new Button { Content = Icons.MakeRes("x", 12, "MutedBrush"), Classes = { "variant-side" } };
                                ToolTip.SetTip(db, "Удалить свой вариант");
                                string vLbl = v.Label;
                                db.Click += async (_, __) =>
                                {
                                    try
                                    {
                                        if (await HelperDialogs.ConfirmAsync(this, "Удалить вариант", "Удалить вариант «" + vLbl + "»?"))
                                        {
                                            _presets = await _api.DeleteCustomVariantAsync(pid, vid);
                                            InvalidateConsoleCache();
                                            RenderPresetsGrid();
                                            RenderActivePresetConsole(_standState);
                                            Toast("Вариант удалён", "ok");
                                        }
                                    }
                                    catch (Exception ex) { Toast("Ошибка удаления: " + ex.Message, "err"); }
                                };
                                chipWrap.Children.Add(db);
                            }
                            VariantsWrap.Children.Add(chipWrap);
                        }
                        else
                        {
                            Button vb = new Button { Content = dispLbl, Classes = { "variant-btn" }, IsEnabled = v.Available, Margin = new Thickness(0, 0, 6, 6) };
                            vb.Classes.Set("active", isActive);
                            ToolTip.SetTip(vb, v.Label);
                            string pid = preset.Id, vid = v.Id;
                            vb.Click += (_, __) => _ = LaunchPresetAsync(pid, vid);
                            VariantsWrap.Children.Add(vb);
                        }
                    }

                    Button addV = new Button { Content = "+ Видео", Classes = { "variant-btn" }, Margin = new Thickness(0, 0, 6, 6) };
                    ToolTip.SetTip(addV, "Добавить свои файлы к этому детектору");
                    string targetPid = preset.Id;
                    addV.Click += async (_, __) => await OpenCustomFilesAsync("custom-add-variant", targetPid);
                    VariantsWrap.Children.Add(addV);
                }
            }
            else if (!string.IsNullOrEmpty(st.ActiveFolderName))
            {
                ConsoleTitle.Text = st.ActiveFolderName;
                ConsoleSub.Text = "Пользовательская папка";
            }
            else
            {
                ConsoleTitle.Text = "QA Стенд";
                ConsoleSub.Text = "ART Spot";
            }

            VariantsWrap.IsVisible = VariantsWrap.Children.Count > 0;

            StandPreviewBox.Height = isLpr ? 156 : 246;
            LprAnimatorPanel.IsVisible = isLpr;
            if (isLpr) RenderLprControls(st);
        }

        private void RenderLprControls(StandState st)
        {
            string lprKey = string.Join("|", new object?[]
            {
                st.LprCountry ?? "ru",
                st.LprPlateType ?? "all",
                st.LprAnimMode ?? "approach",
                st.LprAnimDurationSec,
                st.LprPlateScale,
                st.LprBgColor ?? "road",
                st.LprLoopSingle,
                _lprCatalog.Countries?.Count ?? 0
            });
            if (lprKey == _lastLprKey) return;
            _lastLprKey = lprKey;

            _suppressLprSelectEvents = true;
            string curCountry = string.IsNullOrEmpty(st.LprCountry) ? "ru" : st.LprCountry;

            // Regions
            LprRegionPills.Children.Clear();
            foreach (var rg in LprRegions)
            {
                Button b = new Button { Content = rg.label, Classes = { "variant-btn" }, Margin = new Thickness(0, 0, 6, 6) };
                b.Classes.Set("active", string.Equals(curCountry, rg.id, StringComparison.OrdinalIgnoreCase));
                string rid = rg.id;
                b.Click += (_, __) => _ = SendStandCmdAsync(new Dictionary<string, object> { { "action", "set_lpr_options" }, { "lprCountry", rid }, { "lprPlateType", "all" } });
                LprRegionPills.Children.Add(b);
            }

            // Countries ComboBox
            List<LprCountryInfo> countries = _lprCatalog.Countries ?? new List<LprCountryInfo>();
            if (LprCountrySelect.Items.Count == 0 && countries.Count > 0)
            {
                foreach (string g in new[] { "regions", "cis", "arab", "europe" })
                {
                    foreach (LprCountryInfo c in countries.Where(x => string.Equals(x.Group, g, StringComparison.OrdinalIgnoreCase)))
                    {
                        LprCountrySelect.Items.Add(new ComboBoxItem { Content = c.Label + " (" + c.Count + ")", Tag = c.Id });
                    }
                }
            }
            foreach (object item in LprCountrySelect.Items)
            {
                if (item is ComboBoxItem ci && string.Equals(ci.Tag as string, curCountry, StringComparison.OrdinalIgnoreCase))
                {
                    LprCountrySelect.SelectedItem = ci;
                    break;
                }
            }

            // Plate types
            LprTypeSelect.Items.Clear();
            LprCountryInfo? cInfo = countries.FirstOrDefault(c => string.Equals(c.Id, curCountry, StringComparison.OrdinalIgnoreCase));
            List<string> allowedTypes = cInfo?.Types ?? new List<string>();
            string curType = string.IsNullOrEmpty(st.LprPlateType) ? "all" : st.LprPlateType;
            ComboBoxItem? selTypeItem = null;
            foreach (LprPlateTypeInfo pt in _lprCatalog.PlateTypes ?? new List<LprPlateTypeInfo>())
            {
                if (pt.Id == "all")
                {
                    ComboBoxItem allIt = new ComboBoxItem { Content = pt.Label + (cInfo != null ? (" (" + cInfo.Count + ")") : ""), Tag = "all" };
                    LprTypeSelect.Items.Add(allIt);
                    if (curType == "all") selTypeItem = allIt;
                    continue;
                }
                if (allowedTypes.Count > 0 && !allowedTypes.Contains(pt.Id)) continue;
                int count = (_lprCatalog.Plates ?? new List<LprPlateEntry>()).Count(p =>
                {
                    if (p.PlateType != pt.Id) return false;
                    if (curCountry == "all") return true;
                    if (curCountry.StartsWith("group:", StringComparison.OrdinalIgnoreCase))
                        return string.Equals(p.RegionGroup, curCountry.Substring(6), StringComparison.OrdinalIgnoreCase);
                    return string.Equals(p.CountryId, curCountry, StringComparison.OrdinalIgnoreCase);
                });
                if (count == 0) continue;
                ComboBoxItem it = new ComboBoxItem { Content = pt.Label + " (" + count + ")", Tag = pt.Id };
                LprTypeSelect.Items.Add(it);
                if (string.Equals(pt.Id, curType, StringComparison.OrdinalIgnoreCase)) selTypeItem = it;
            }
            if (selTypeItem != null) LprTypeSelect.SelectedItem = selTypeItem;
            else if (LprTypeSelect.Items.Count > 0) LprTypeSelect.SelectedIndex = 0;

            // Modes (4 snug pills in 1 row)
            LprModePills.Children.Clear();
            string curMode = string.IsNullOrEmpty(st.LprAnimMode) ? "approach" : st.LprAnimMode;
            foreach (var m in LprModes)
            {
                Button b = new Button { Content = m.label, Classes = { "variant-btn" }, Padding = new Thickness(10, 0) };
                b.Classes.Set("active", curMode == m.id);
                string mid = m.id;
                b.Click += (_, __) => _ = SendStandCmdAsync(new Dictionary<string, object> { { "action", "set_lpr_options" }, { "lprAnimMode", mid } });
                LprModePills.Children.Add(b);
            }

            // Speeds
            LprSpeedPills.Children.Clear();
            double curDur = st.LprAnimDurationSec > 0 ? st.LprAnimDurationSec : 5.0;
            foreach (var s in LprSpeeds)
            {
                Button b = new Button { Content = s.label, Classes = { "variant-btn" } };
                b.Classes.Set("active", Math.Abs(curDur - s.val) < 0.2);
                double dv = s.val;
                b.Click += (_, __) => _ = SendStandCmdAsync(new Dictionary<string, object> { { "action", "set_lpr_options" }, { "lprAnimDurationSec", dv } });
                LprSpeedPills.Children.Add(b);
            }

            // Scales
            LprScalePills.Children.Clear();
            double curScale = st.LprPlateScale > 0 ? st.LprPlateScale : 1.0;
            foreach (var sc in LprScales)
            {
                Button b = new Button { Content = sc.label, Classes = { "variant-btn" } };
                b.Classes.Set("active", Math.Abs(curScale - sc.val) < 0.1);
                double sv = sc.val;
                b.Click += (_, __) => _ = SendStandCmdAsync(new Dictionary<string, object> { { "action", "set_lpr_options" }, { "lprPlateScale", sv } });
                LprScalePills.Children.Add(b);
            }

            // Backdrops (default road / Асфальт)
            LprBackdropPills.Children.Clear();
            string curBg = string.IsNullOrEmpty(st.LprBgColor) ? "road" : st.LprBgColor;
            foreach (var bg in LprBackdrops)
            {
                Button b = new Button { Content = bg.label, Classes = { "variant-btn" } };
                b.Classes.Set("active", string.Equals(curBg, bg.id, StringComparison.OrdinalIgnoreCase));
                string bid = bg.id;
                b.Click += (_, __) => _ = SendStandCmdAsync(new Dictionary<string, object> { { "action", "set_lpr_options" }, { "lprBgColor", bid } });
                LprBackdropPills.Children.Add(b);
            }
            if (curBg.StartsWith("#"))
            {
                try { LprCustomSwatch.Background = new SolidColorBrush(Color.Parse(curBg)); } catch { }
            }

            ChkLprLoopSingle.IsChecked = st.LprLoopSingle;
            _suppressLprSelectEvents = false;
        }
    }
}
