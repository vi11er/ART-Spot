using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using DetectorQALab;
using DetectorQALab.Gui.Controls;

namespace DetectorQALab.Gui.Views
{
    public partial class MainWindow
    {
        private sealed class RuleTargetDef
        {
            public string Key, Label, SubtypeHint, PresetId;
            public RuleTargetDef(string k, string l, string s, string p) { Key = k; Label = l; SubtypeHint = s; PresetId = p; }
        }

        private static readonly RuleTargetDef[] RuleTargets =
        {
            new RuleTargetDef("PID", "PID (Периметр)", "pid", "intrusion"),
            new RuleTargetDef("LCD", "LCD (Линия)", "lcd", "lcd"),
            new RuleTargetDef("SOD", "SOD (Предметы)", "sod", "sod"),
            new RuleTargetDef("INTRUSION", "Intrusion (Вторжение)", "intrusion", "intrusion"),
            new RuleTargetDef("ENTER_REGION", "Entrance (Вход)", "region_entrance", "enter_exit"),
            new RuleTargetDef("EXIT_REGION", "Exiting (Выход)", "region_exiting", "enter_exit"),
            new RuleTargetDef("PD_VD", "PD&VD (Люди и авто)", "pd_vd", "pd_vd")
        };

        private readonly Dictionary<string, CameraDetectorCap> _caps = new Dictionary<string, CameraDetectorCap>(StringComparer.OrdinalIgnoreCase);
        private string? _selectedLprId;
        private StoredEvent? _selectedLprDetail;
        private bool _lprAbsent = false;
        private bool _lprShowBox = true;
        private Bitmap? _lprBgBitmap;
        private Bitmap? _lprCropBitmap;

        private string _selectedRuleKey = "LCD";
        private string? _selectedRuleEvId;
        private StoredEvent? _selectedRuleDetail;

        private void WireCheckEvents()
        {
            BtnLprProbe.Click += (_, __) => _ = ProbeCameraAsync(false);
            BtnRuleProbe.Click += (_, __) => _ = ProbeCameraAsync(false);
            BtnLprLaunchStand.Click += (_, __) => _ = LaunchPresetAsync("lpr", "");
            BtnLprTogglePoll.Click += async (_, __) => await TogglePollSafeAsync();
            BtnRuleTogglePoll.Click += async (_, __) => await TogglePollSafeAsync();

            BtnLprImportPcap.Click += async (_, __) => await ImportPcapAsync("lpr_bbox");
            BtnRuleImportPcap.Click += async (_, __) => await ImportPcapAsync("rule_check");
            BtnLprPasteJson.Click += async (_, __) => await OpenPasteJsonAsync("lpr_bbox");
            BtnRulePasteJson.Click += async (_, __) => await OpenPasteJsonAsync("rule_check");
            BtnLprDemo.Click += async (_, __) => await RunDemoAsync("lpr_bbox");
            BtnRuleDemo.Click += async (_, __) => await RunDemoAsync("rule_check");
            BtnLprClear.Click += async (_, __) => await ClearScopeAsync("lpr");
            BtnRuleClear.Click += async (_, __) => await ClearScopeAsync("rules");

            ChkLprAbsent.IsCheckedChanged += (_, __) => { _lprAbsent = ChkLprAbsent.IsChecked == true; RenderLprSuite(); };
            ChkLprFilledOnly.IsCheckedChanged += (_, __) => RenderLprSuite();
            ChkRuleFilledOnly.IsCheckedChanged += (_, __) => RenderRuleDetail();
            BtnLprToggleBox.Click += (_, __) => { _lprShowBox = !_lprShowBox; RenderLprDetail(); };

            BtnLprSaveProof.Click += async (_, __) => await SaveLprProofAsync();
            BtnRuleSaveProof.Click += async (_, __) => await SaveRuleProofAsync();
        }

        private void WireLogsEvents()
        {
            LogLevelFilter.SelectionChanged += (_, __) => _ = LoadLogsAsync();
            LogSearchInput.TextChanged += (_, __) => _ = LoadLogsAsync();
            BtnLogsRefresh.Click += (_, __) => _ = LoadLogsAsync();
            BtnLogsDownload.Click += async (_, __) =>
            {
                try
                {
                    string txt = await _api.DownloadLogsTextAsync();
                    var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                    {
                        Title = "Сохранить журнал логов",
                        SuggestedFileName = "art_spot_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".log",
                        DefaultExtension = "log"
                    });
                    if (file != null)
                    {
                        await using Stream s = await file.OpenWriteAsync();
                        byte[] bytes = Encoding.UTF8.GetBytes(txt);
                        await s.WriteAsync(bytes, 0, bytes.Length);
                        Toast("Файл лога сохранён", "ok");
                    }
                }
                catch (Exception ex) { Toast("Ошибка скачивания: " + ex.Message, "err"); }
            };
            BtnLogsClear.Click += async (_, __) =>
            {
                try
                {
                    await _api.ClearLogsAsync();
                    Toast("Журнал логов очищен", "ok");
                    await LoadLogsAsync();
                }
                catch (Exception ex) { Toast("Ошибка очистки логов: " + ex.Message, "err"); }
            };
        }

        private bool UpsertEvent(NormalizedEvent? ev)
        {
            if (ev == null || string.IsNullOrEmpty(ev.Id)) return false;
            if (_events.Any(x => x.Id == ev.Id)) return false;
            _events.Insert(0, ev);
            if (_events.Count > 500) _events.RemoveRange(500, _events.Count - 500);
            return true;
        }

        private List<NormalizedEvent> GetLprEvents()
            => _events.Where(e => e.Detector == "LPR" && !e.IsNoise).ToList();

        private List<NormalizedEvent> GetRuleEvents(string key)
            => _events.Where(e => e.Detector == key && !e.IsNoise &&
                (string.IsNullOrEmpty(e.SourceKey) || e.SourceKey == "int_alarm" || e.SourceKey == "int_alarm_ex")).ToList();

        private string GetEnvLabel(TextBox tb)
        {
            if (!string.IsNullOrWhiteSpace(tb.Text)) return tb.Text.Trim();
            string s = string.Join(" ", new[] { _status.DeviceModel ?? _status.DeviceType ?? "", _status.FirmwareVersion ?? "" }.Where(x => !string.IsNullOrEmpty(x))).Trim();
            if (!string.IsNullOrEmpty(s)) return s;
            return !string.IsNullOrEmpty(_status.SiteVersion) ? _status.SiteVersion : (!string.IsNullOrEmpty(_status.CameraIp) ? _status.CameraIp : "Устройство не указано");
        }

        private async Task ProbeCameraAsync(bool silent)
        {
            if (!_status.Connected)
            {
                if (!silent) Toast("Сначала подключитесь к камере", "err");
                return;
            }
            try
            {
                CameraProbeResult res = await _api.ProbeCameraAsync("CH1");
                if (!res.Ok)
                {
                    if (!silent) Toast(res.Error ?? "Не удалось опросить камеру", "err");
                    return;
                }
                string envLbl = string.Join(" ", new[] { res.DeviceModel ?? "", res.FirmwareVersion ?? "" }.Where(x => !string.IsNullOrEmpty(x))).Trim();
                if (string.IsNullOrEmpty(envLbl)) envLbl = res.SiteVersion ?? "";
                if (!string.IsNullOrEmpty(envLbl))
                {
                    if (string.IsNullOrWhiteSpace(LprEnvInput.Text)) LprEnvInput.Text = envLbl;
                    if (string.IsNullOrWhiteSpace(RuleEnvInput.Text)) RuleEnvInput.Text = envLbl;
                }
                foreach (CameraDetectorCap d in res.Detectors ?? new List<CameraDetectorCap>())
                {
                    _caps[d.Key] = d;
                    if (d.Key == "LPR")
                    {
                        _lprAbsent = d.Supported == "no";
                        ChkLprAbsent.IsChecked = _lprAbsent;
                    }
                }
                RenderCheckSuites();
                if (!silent) Toast("Возможности камеры и активные зоны обновлены", "ok");
            }
            catch (Exception ex) { if (!silent) Toast("Ошибка опроса камеры: " + ex.Message, "err"); }
        }

        private async Task ImportPcapAsync(string targetTab)
        {
            try
            {
                var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                {
                    Title = "Выберите файлы Wireshark (.pcapng / .pcap)",
                    AllowMultiple = true,
                    FileTypeFilter = new[]
                    {
                        new FilePickerFileType("Wireshark") { Patterns = new[] { "*.pcapng", "*.pcap" } },
                        new FilePickerFileType("Все файлы") { Patterns = new[] { "*.*" } }
                    }
                });
                List<string> paths = files?.Select(f => f.TryGetLocalPath()).Where(p => !string.IsNullOrEmpty(p)).Cast<string>().ToList() ?? new List<string>();
                if (paths.Count == 0) return;

                Toast("Разбираю .pcapng...", "info");
                var res = await _api.ImportPcapFilesAsync(paths);
                if (res.ContainsKey("events") && res["events"] != null)
                {
                    var evs = JsonUtil.Deserialize<List<NormalizedEvent>>(JsonUtil.Serialize(res["events"])) ?? new List<NormalizedEvent>();
                    foreach (NormalizedEvent ne in evs) UpsertEvent(ne);
                }
                AutoSelectLatestEvents(targetTab);
                RenderCheckSuites();
                int added = JsonUtil.GetInt(res, "eventsAdded", 0);
                int fCount = JsonUtil.GetInt(res, "filesProcessed", paths.Count);
                int pCount = JsonUtil.GetInt(res, "payloadsFound", 0);
                bool ts = JsonUtil.GetBool(res, "tsharkUsed", false);
                Toast($"Файлов: {fCount}, HTTP-ответов: {pCount}, событий: {added} ({(ts ? "tshark" : "scan")})", added > 0 ? "ok" : "err");
            }
            catch (Exception ex) { Toast("Ошибка разбора .pcapng: " + ex.Message, "err"); }
        }

        private async Task OpenPasteJsonAsync(string targetTab)
        {
            string? raw = await HelperDialogs.PasteJsonAsync(this);
            if (string.IsNullOrWhiteSpace(raw)) return;
            try
            {
                var evs = await _api.InjectRawJsonAsync(raw.Trim());
                if (evs.Count > 0)
                {
                    foreach (NormalizedEvent ne in evs) UpsertEvent(ne);
                    AutoSelectLatestEvents(targetTab);
                    RenderCheckSuites();
                    Toast("Разобрано событий: " + evs.Count, "ok");
                }
                else
                {
                    Toast("В JSON не найдено распознаваемых событий", "err");
                }
            }
            catch (Exception ex) { Toast("Ошибка разбора: " + ex.Message, "err"); }
        }

        private async Task RunDemoAsync(string targetTab)
        {
            try
            {
                var evs = await _api.RunDemoAsync();
                foreach (NormalizedEvent ne in evs) UpsertEvent(ne);
                AutoSelectLatestEvents(targetTab);
                RenderCheckSuites();
                Toast("Загружены демо-сработки LPR и Rule", "ok");
            }
            catch (Exception ex) { Toast("Ошибка демо: " + ex.Message, "err"); }
        }

        private async Task ClearScopeAsync(string scope)
        {
            try
            {
                await _api.ClearEventsAsync(scope);
                if (scope == "lpr")
                {
                    _events = _events.Where(e => e.Detector != "LPR").ToList();
                    _selectedLprId = null; _selectedLprDetail = null;
                    Toast("События LPR очищены", "ok");
                }
                else if (scope == "rules")
                {
                    HashSet<string> rs = new HashSet<string>(RuleTargets.Select(r => r.Key), StringComparer.OrdinalIgnoreCase);
                    _events = _events.Where(e => !rs.Contains(e.Detector)).ToList();
                    _selectedRuleEvId = null; _selectedRuleDetail = null;
                    Toast("События Rule очищены", "ok");
                }
                RenderCheckSuites();
            }
            catch (Exception ex) { Toast("Ошибка очистки: " + ex.Message, "err"); }
        }

        private async Task SaveLprProofAsync()
        {
            if (string.IsNullOrEmpty(_selectedLprId)) return;
            try
            {
                string path = await _api.SaveLprProofAsync(_selectedLprId, GetEnvLabel(LprEnvInput));
                Toast("Пруфы LPR сохранены", "ok", "Открыть папку", () => OpenFolder(path));
            }
            catch (Exception ex) { Toast("Ошибка сохранения пруфов: " + ex.Message, "err"); }
        }

        private async Task SaveRuleProofAsync()
        {
            try
            {
                List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
                List<string> evIds = new List<string>();
                foreach (RuleTargetDef t in RuleTargets)
                {
                    var r = ComputeRuleSummary(t);
                    rows.Add(new Dictionary<string, object>
                    {
                        { "label", t.Label },
                        { "status", r.status },
                        { "statusText", r.statusText },
                        { "rules", string.Join(", ", r.rules) },
                        { "snippet", r.snippet }
                    });
                    if (r.sampleEv != null && !string.IsNullOrEmpty(r.sampleEv.Id)) evIds.Add(r.sampleEv.Id);
                }
                string path = await _api.SaveRuleProofAsync(GetEnvLabel(RuleEnvInput), rows, evIds);
                Toast("Пруфы Rule сохранены", "ok", "Открыть папку", () => OpenFolder(path));
            }
            catch (Exception ex) { Toast("Ошибка сохранения пруфов: " + ex.Message, "err"); }
        }

        private void AutoSelectLatestEvents(string preferredTab)
        {
            List<NormalizedEvent> lprEvs = GetLprEvents();
            if (lprEvs.Count > 0 && (string.IsNullOrEmpty(_selectedLprId) || !lprEvs.Any(x => x.Id == _selectedLprId) || preferredTab == "lpr_bbox"))
            {
                _ = SelectLprEventAsync(lprEvs[0].Id);
            }

            List<NormalizedEvent> rEvs = GetRuleEvents(_selectedRuleKey);
            if (rEvs.Count > 0 && (string.IsNullOrEmpty(_selectedRuleEvId) || !rEvs.Any(x => x.Id == _selectedRuleEvId)))
            {
                _ = SelectRuleEventAsync(rEvs[0].Id);
            }
            else if (rEvs.Count == 0)
            {
                RuleTargetDef? first = RuleTargets.FirstOrDefault(t => GetRuleEvents(t.Key).Count > 0);
                if (first != null)
                {
                    _selectedRuleKey = first.Key;
                    _ = SelectRuleEventAsync(GetRuleEvents(first.Key)[0].Id);
                }
            }
        }

        private void RenderCheckSuites()
        {
            RenderLprSuite();
            RenderRuleSuite();
            UpdateNavBadges();
        }

        private void UpdateNavBadges()
        {
            int lprCount = GetLprEvents().Count;
            NavLprBadge.IsVisible = lprCount > 0;
            NavLprBadgeText.Text = lprCount.ToString();

            int okCount = 0, avail = 0, anyEv = 0;
            foreach (RuleTargetDef t in RuleTargets)
            {
                if (_caps.TryGetValue(t.Key, out CameraDetectorCap? cap) && cap.Supported == "no") continue;
                avail++;
                List<NormalizedEvent> evs = GetRuleEvents(t.Key);
                if (evs.Count > 0) anyEv++;
                if (evs.Any(e => e.Rules != null && e.Rules.Count > 0)) okCount++;
            }
            NavRuleBadge.IsVisible = okCount > 0 || anyEv > 0;
            NavRuleBadgeText.Text = okCount + "/" + (avail > 0 ? avail : RuleTargets.Length);

            string evTxt = _events.Count > 0 ? ("Событий: " + _events.Count) : "";
            StandEventStat.Text = evTxt;
            if (!_status.Connected) ReaderText.Text = evTxt;
        }

        // ---- LPR BBox ----
        private void RenderLprSuite()
        {
            List<NormalizedEvent> allEvs = GetLprEvents();
            bool filledOnly = ChkLprFilledOnly.IsChecked == true;
            List<NormalizedEvent> evs = filledOnly
                ? allEvs.Where(e => e.BBox != null && e.BBox.HasBox && !e.BBox.HasEmptyCoords).ToList()
                : allEvs;

            LprEvCount.Text = (filledOnly && allEvs.Count != evs.Count) ? (evs.Count + " / " + allEvs.Count) : evs.Count.ToString();

            SetPill(LprCapBadge, LprCapBadgeText,
                _lprAbsent || (_caps.TryGetValue("LPR", out CameraDetectorCap? lc) && lc.Supported == "no") ? "LPR: нет на камере"
                : (_caps.TryGetValue("LPR", out CameraDetectorCap? lc2) && lc2.Supported == "yes") ? (lc2.Enabled ? "LPR: есть (ON)" : "LPR: есть (OFF)") : "LPR: —",
                (_caps.TryGetValue("LPR", out CameraDetectorCap? lc3) && lc3.Supported == "yes" && !_lprAbsent) ? (lc3.Enabled ? "pill-green" : "pill-yellow") : "");

            LprEventListHost.Children.Clear();
            if (evs.Count == 0)
            {
                LprEventListHost.Children.Add(MakeEmptyBox(allEvs.Count > 0 && filledOnly
                    ? $"Нет заполненных сработок (всего: {allEvs.Count})."
                    : "Запустите стенд с номерами, загрузите .pcapng или нажмите «Демо»."));
            }
            else
            {
                foreach (NormalizedEvent ev in evs)
                {
                    BBoxInfo b = ev.BBox ?? new BBoxInfo();
                    string snapId = (ev.Attributes != null && ev.Attributes.TryGetValue("SnapId", out string? s)) ? s : "LPR";
                    string stTxt = b.HasBox ? "BBox OK" : b.HasEmptyCoords ? "( , ) пусто" : "нет BR";
                    string stCls = b.HasBox ? "pill-green" : b.HasEmptyCoords ? "pill-red" : "pill-yellow";

                    Button row = new Button { Classes = { "row-btn" } };
                    row.Classes.Set("active", ev.Id == _selectedLprId);
                    string evId = ev.Id;
                    row.Click += (_, __) => _ = SelectLprEventAsync(evId);

                    StackPanel sp = new StackPanel { Spacing = 4 };
                    Grid top = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
                    StackPanel badges = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
                    badges.Children.Add(MakePill(snapId, "pill-blue"));
                    badges.Children.Add(MakePill(stTxt, stCls));
                    TextBlock tm = new TextBlock { Text = ev.ReceivedAt, Classes = { "mono", "dim" }, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
                    Grid.SetColumn(tm, 1);
                    top.Children.Add(badges);
                    top.Children.Add(tm);

                    string sumTxt = (b.HasBox ? $"({b.X1},{b.Y1}) → ({b.X2},{b.Y2})" : (b.HasEmptyCoords ? "Пустые координаты в ответе" : "Нет полного BBox"))
                        + (ev.DeclaredWidth > 0 ? $" · Bg {ev.DeclaredWidth}×{ev.DeclaredHeight}" : "");
                    TextBlock sum = new TextBlock { Text = sumTxt, FontSize = 12.5, TextWrapping = TextWrapping.Wrap };
                    sum.Bind(TextBlock.ForegroundProperty, Dyn("FgBrush"));
                    sp.Children.Add(top);
                    sp.Children.Add(sum);
                    if (!string.IsNullOrEmpty(ev.SourceTag))
                    {
                        sp.Children.Add(new TextBlock { Text = ev.SourceTag, Classes = { "mono", "dim" }, FontSize = 11 });
                    }
                    row.Content = sp;

                    Border wrap = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Child = row };
                    wrap.Bind(Border.BorderBrushProperty, Dyn("BorderSubtleBrush"));
                    LprEventListHost.Children.Add(wrap);
                }
            }

            if (evs.Count > 0 && (string.IsNullOrEmpty(_selectedLprId) || !evs.Any(x => x.Id == _selectedLprId)))
            {
                _ = SelectLprEventAsync(evs[0].Id);
                return;
            }
            RenderLprDetail();
        }

        private async Task SelectLprEventAsync(string id)
        {
            _selectedLprId = id;
            try { _selectedLprDetail = await _api.GetEventByIdAsync(id); }
            catch { _selectedLprDetail = null; }
            RenderLprSuite();
        }

        private void RenderLprDetail()
        {
            StoredEvent? se = _selectedLprDetail;
            RenderLprChecklist(se);

            if (se == null || se.Meta == null)
            {
                DisposeLprBitmaps();
                LprBBoxCanvas.SetData(null, null, _lprShowBox);
                LprBBoxCanvas.IsVisible = false;
                LprSnapEmpty.IsVisible = true;
                BtnLprToggleBox.IsEnabled = false;
                SetPill(LprResBadge, LprResBadgeText, "—", "");
                LprCropImage.IsVisible = false;
                LprCropImage.Source = null;
                LprCropEmpty.IsVisible = true;
                LprCropSize.Text = "—";
                JsonHighlighter.RenderLprCoords(LprCoordsText, null);
                LprRawJsonText.Text = "{}";
                return;
            }

            NormalizedEvent m = se.Meta;
            BBoxInfo b = m.BBox ?? new BBoxInfo();
            BtnLprToggleBox.IsEnabled = !string.IsNullOrEmpty(se.BgImgBase64);
            SetBtnIconText(BtnLprToggleBox, _lprShowBox ? "eye_off" : "eye", _lprShowBox ? "Скрыть рамку" : "Показать рамку", "FgBrush", false, 14);

            if (m.ActualWidth > 0)
            {
                string txt = m.ActualWidth + "×" + m.ActualHeight + (b.ResolutionMatch ? "" : $" ≠ {m.DeclaredWidth}×{m.DeclaredHeight}");
                SetPill(LprResBadge, LprResBadgeText, txt, b.ResolutionMatch ? "pill-green" : "pill-red");
            }
            else
            {
                SetPill(LprResBadge, LprResBadgeText, "Без BgImg", "");
            }

            DisposeLprBitmaps();
            if (!string.IsNullOrEmpty(se.BgImgBase64))
            {
                try
                {
                    using MemoryStream ms = new MemoryStream(Convert.FromBase64String(se.BgImgBase64));
                    _lprBgBitmap = new Bitmap(ms);
                    LprBBoxCanvas.SetData(_lprBgBitmap, b, _lprShowBox);
                    LprBBoxCanvas.IsVisible = true;
                    LprSnapEmpty.IsVisible = false;
                }
                catch
                {
                    LprBBoxCanvas.IsVisible = false;
                    LprSnapEmpty.IsVisible = true;
                }
            }
            else
            {
                LprBBoxCanvas.IsVisible = false;
                LprSnapEmpty.IsVisible = true;
            }

            if (!string.IsNullOrEmpty(se.CropImgBase64))
            {
                try
                {
                    using MemoryStream ms = new MemoryStream(Convert.FromBase64String(se.CropImgBase64));
                    _lprCropBitmap = new Bitmap(ms);
                    LprCropImage.Source = _lprCropBitmap;
                    LprCropImage.IsVisible = true;
                    LprCropEmpty.IsVisible = false;
                    LprCropSize.Text = (m.CropWidth > 0 ? m.CropWidth.ToString() : "?") + " × " + (m.CropHeight > 0 ? m.CropHeight.ToString() : "?");
                }
                catch
                {
                    LprCropImage.IsVisible = false;
                    LprCropEmpty.IsVisible = true;
                    LprCropSize.Text = "—";
                }
            }
            else
            {
                LprCropImage.IsVisible = false;
                LprCropEmpty.IsVisible = true;
                LprCropSize.Text = "—";
            }

            JsonHighlighter.RenderLprCoords(LprCoordsText, m);
            LprRawJsonText.Text = string.IsNullOrEmpty(se.RawJson) ? "{}" : se.RawJson;
        }

        private async Task TogglePollSafeAsync()
        {
            try { ApplyStatus(await _api.SetMonitorPollingAsync(!_status.Polling)); }
            catch (Exception ex) { Toast("Ошибка переключения опроса: " + ex.Message, "err"); }
        }

        private void DisposeLprBitmaps()
        {
            Bitmap? bg = _lprBgBitmap;
            Bitmap? crop = _lprCropBitmap;
            _lprBgBitmap = null;
            _lprCropBitmap = null;
            VlcVideoSurface.ScheduleBitmapDispose(bg);
            VlcVideoSurface.ScheduleBitmapDispose(crop);
        }

        private void RenderLprChecklist(StoredEvent? se)
        {
            LprChecklistHost.Children.Clear();
            if (_lprAbsent)
            {
                LprChecklistHost.Children.Add(MakeCheckRow("info", "DimBrush", "На этой камере нет детектора LPR", "N/A", "DimBrush", false));
                SetPill(LprOverallBadge, LprOverallBadgeText, "Нет LPR", "");
                BtnLprSaveProof.IsEnabled = false;
                return;
            }

            if (se == null || se.Meta == null)
            {
                LprChecklistHost.Children.Add(MakeCheckRow("", "MutedBrush", "1. Сработка PlateInfo", "ожидание", "DimBrush", true));
                LprChecklistHost.Children.Add(MakeCheckRow("", "MutedBrush", "2. TopLeft + BottomRight", "—", "DimBrush", true));
                LprChecklistHost.Children.Add(MakeCheckRow("", "MutedBrush", "3. Рамка в пределах кадра", "—", "DimBrush", true));
                LprChecklistHost.Children.Add(MakeCheckRow("", "MutedBrush", "4. BgImg == Width × Height", "—", "DimBrush", true));
                LprChecklistHost.Children.Add(MakeCheckRow("", "MutedBrush", "5. PlateImg (256×256)", "—", "DimBrush", false));
                SetPill(LprOverallBadge, LprOverallBadgeText, "Ожидание", "");
                BtnLprSaveProof.IsEnabled = false;
                return;
            }

            NormalizedEvent m = se.Meta;
            BBoxInfo b = m.BBox ?? new BBoxInfo();
            string snapId = (m.Attributes != null && m.Attributes.TryGetValue("SnapId", out string? s)) ? s : "OK";

            var r1 = ("check", "OkFgBrush", snapId);
            var r2 = (b.HasBox && b.Format == "TopLeft+BottomRight") ? ("check", "OkFgBrush", b.RawTopLeft + " → " + b.RawBottomRight)
                : b.HasEmptyCoords ? ("x", "DangerFgBrush", "Пусто: " + (string.IsNullOrEmpty(b.RawTopLeft) ? "( , )" : b.RawTopLeft))
                : b.Format == "SinglePoint" ? ("x", "DangerFgBrush", "Только старый PicCoordinate")
                : ("x", "DangerFgBrush", "Нет полей TL/BR");
            var r3 = b.HasBox
                ? (b.InBounds ? ("check", "OkFgBrush", b.Width + "×" + b.Height + " px") : ("x", "DangerFgBrush", "Выход за кадр"))
                : ("", "MutedBrush", "—");
            bool hasBothBg = m.DeclaredWidth > 0 && m.ActualWidth > 0;
            var r4 = !m.HasSnapshot ? ("warn", "WarnFgBrush", "Нет BgImg")
                : (hasBothBg && b.ResolutionMatch) ? ("check", "OkFgBrush", m.ActualWidth + "×" + m.ActualHeight)
                : hasBothBg ? ("x", "DangerFgBrush", $"{m.DeclaredWidth}×{m.DeclaredHeight} ≠ {m.ActualWidth}×{m.ActualHeight}")
                : ("warn", "WarnFgBrush", $"{m.DeclaredWidth}×{m.DeclaredHeight}");
            var r5 = !m.HasCrop ? ("warn", "WarnFgBrush", "Нет PlateImg")
                : (m.CropWidth == 256 && m.CropHeight == 256) ? ("check", "OkFgBrush", "256×256")
                : ("warn", "WarnFgBrush", $"{m.CropWidth}×{m.CropHeight}");

            LprChecklistHost.Children.Add(MakeCheckRow(r1.Item1, r1.Item2, "1. Сработка PlateInfo", r1.Item3, r1.Item2, true));
            LprChecklistHost.Children.Add(MakeCheckRow(r2.Item1, r2.Item2, "2. TopLeft + BottomRight", r2.Item3, r2.Item2, true));
            LprChecklistHost.Children.Add(MakeCheckRow(r3.Item1, r3.Item2, "3. Рамка в пределах кадра", r3.Item3, r3.Item2, true));
            LprChecklistHost.Children.Add(MakeCheckRow(r4.Item1, r4.Item2, "4. BgImg == Width × Height", r4.Item3, r4.Item2, true));
            LprChecklistHost.Children.Add(MakeCheckRow(r5.Item1, r5.Item2, "5. PlateImg (256×256)", r5.Item3, r5.Item2, false));

            BtnLprSaveProof.IsEnabled = true;
            bool anyFail = r2.Item2 == "DangerFgBrush" || r3.Item2 == "DangerFgBrush" || r4.Item2 == "DangerFgBrush";
            bool allPass = r1.Item2 == "OkFgBrush" && r2.Item2 == "OkFgBrush" && r3.Item2 == "OkFgBrush" && r4.Item2 == "OkFgBrush";
            if (anyFail) SetPill(LprOverallBadge, LprOverallBadgeText, "Есть проблема", "pill-red");
            else if (allPass) SetPill(LprOverallBadge, LprOverallBadgeText, "BBox OK", "pill-green");
            else SetPill(LprOverallBadge, LprOverallBadgeText, "Частично", "pill-yellow");
        }

        private Control MakeCheckRow(string icon, string brushKey, string name, string val, string valBrushKey, bool bottomLine)
        {
            Grid g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(4, 8) };
            StackPanel left = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
            if (!string.IsNullOrEmpty(icon)) left.Children.Add(Icons.MakeRes(icon, 14, brushKey, false, 2.1));
            TextBlock tbName = new TextBlock { Text = name, FontSize = 12.5 };
            tbName.Bind(TextBlock.ForegroundProperty, Dyn("FgBrush"));
            left.Children.Add(tbName);

            TextBlock tbVal = new TextBlock { Text = val, Classes = { "mono" }, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
            tbVal.Bind(TextBlock.ForegroundProperty, Dyn(valBrushKey));
            Grid.SetColumn(tbVal, 1);
            g.Children.Add(left);
            g.Children.Add(tbVal);

            Border wrap = new Border { BorderThickness = new Thickness(0, 0, 0, bottomLine ? 1 : 0), Child = g };
            wrap.Bind(Border.BorderBrushProperty, Dyn("BorderSubtleBrush"));
            return wrap;
        }

        // ---- Rule Check ----
        private (CameraDetectorCap cap, List<NormalizedEvent> evs, List<string> rules, string status, string statusText, NormalizedEvent? sampleEv, string snippet) ComputeRuleSummary(RuleTargetDef t)
        {
            CameraDetectorCap cap = _caps.TryGetValue(t.Key, out CameraDetectorCap? c) ? c : new CameraDetectorCap { Key = t.Key, Supported = "unknown" };
            List<NormalizedEvent> evs = GetRuleEvents(t.Key);
            HashSet<string> rs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (NormalizedEvent e in evs)
            {
                if (e.Rules == null) continue;
                foreach (string rv in e.Rules) if (!string.IsNullOrEmpty(rv)) rs.Add(rv);
            }
            List<string> rules = rs.OrderBy(x => x).ToList();

            string status = "wait", statusText = "Ожидание";
            if (cap.Supported == "no") { status = "na"; statusText = "Нет на камере"; }
            else if (evs.Count > 0 && rules.Count > 0) { status = "ok"; statusText = "OK · rule"; }
            else if (evs.Count > 0 && rules.Count == 0) { status = "fail"; statusText = "Нет rule!"; }
            else if (cap.Supported == "yes" && !cap.Enabled) { status = "off"; statusText = "Выкл"; }

            NormalizedEvent? sample = evs.FirstOrDefault(e => e.Rules != null && e.Rules.Count > 0) ?? evs.FirstOrDefault();
            string snippet = sample != null
                ? ("\"int_subtype\":\"" + (sample.RawSubtype ?? t.SubtypeHint) + "\"" + (rules.Count > 0 ? (",\"rule\":[" + string.Join(",", rules.Select(x => "\"" + x + "\"")) + "]") : "  (no rule)"))
                : "—";
            return (cap, evs, rules, status, statusText, sample, snippet);
        }

        private void RenderRuleSuite()
        {
            RuleMatrixHost.Children.Clear();
            int okCount = 0, availCount = 0, failCount = 0;

            for (int i = 0; i < RuleTargets.Length; i++)
            {
                RuleTargetDef t = RuleTargets[i];
                var r = ComputeRuleSummary(t);
                if (r.status != "na") availCount++;
                if (r.status == "ok") okCount++;
                if (r.status == "fail") failCount++;

                bool active = t.Key == _selectedRuleKey;
                Grid rowGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,84,96,96,134,58"), Margin = new Thickness(12, 10) };

                StackPanel detCell = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
                TextBlock dName = new TextBlock { Text = t.Label, FontSize = 13, FontWeight = FontWeight.SemiBold };
                dName.Bind(TextBlock.ForegroundProperty, Dyn("FgBrush"));
                detCell.Children.Add(dName);
                detCell.Children.Add(new TextBlock { Text = t.SubtypeHint, Classes = { "mono", "muted" }, FontSize = 11 });

                string capTxt = r.cap.Supported == "yes" ? (r.cap.Enabled ? "ON" : "OFF") : (r.cap.Supported == "no" ? "Нет" : "?");
                string capBg = r.cap.Supported == "yes" ? (r.cap.Enabled ? "OkBgBrush" : "WarnBgBrush") : "ChipBrush";
                string capFg = r.cap.Supported == "yes" ? (r.cap.Enabled ? "OkFgBrush" : "WarnFgBrush") : "MutedBrush";
                Button capBtn = new Button
                {
                    Content = capTxt,
                    Height = 24,
                    Padding = new Thickness(9, 0),
                    CornerRadius = new CornerRadius(999),
                    BorderThickness = new Thickness(0),
                    FontSize = 11,
                    FontWeight = FontWeight.Bold,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Center,
                    Cursor = Avalonia.Input.Cursor.Default
                };
                capBtn.Bind(Button.BackgroundProperty, Dyn(capBg));
                capBtn.Bind(Button.ForegroundProperty, Dyn(capFg));
                string tk = t.Key;
                capBtn.Click += (_, __) =>
                {
                    if (!_caps.TryGetValue(tk, out CameraDetectorCap? cur)) cur = new CameraDetectorCap { Key = tk, Supported = "unknown" };
                    cur.Supported = cur.Supported == "no" ? "yes" : "no";
                    _caps[tk] = cur;
                    RenderRuleSuite();
                    UpdateNavBadges();
                };
                Grid.SetColumn(capBtn, 1);

                string zonesTxt = (r.cap.ActiveRules != null && r.cap.ActiveRules.Count > 0) ? string.Join(", ", r.cap.ActiveRules) : "—";
                TextBlock zonesTb = new TextBlock { Text = zonesTxt, Classes = { "mono", "dim" }, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
                Grid.SetColumn(zonesTb, 2);

                string rulesTxt = r.rules.Count > 0 ? string.Join(", ", r.rules) : "—";
                TextBlock rulesTb = new TextBlock { Text = rulesTxt, Classes = { "mono" }, FontSize = 12, FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
                rulesTb.Bind(TextBlock.ForegroundProperty, Dyn(r.status == "ok" ? "OkFgBrush" : r.status == "fail" ? "DangerFgBrush" : "FgBrush"));
                Grid.SetColumn(rulesTb, 3);

                string stCls = r.status == "ok" ? "pill-green" : r.status == "fail" ? "pill-red" : r.status == "na" ? "" : "pill-yellow";
                Border stPill = MakePill(r.statusText, stCls);
                stPill.HorizontalAlignment = HorizontalAlignment.Left;
                Grid.SetColumn(stPill, 4);

                Button playBtn = new Button { Content = Icons.MakeRes("stand_play", 13, "FgBrush", false, 2.0), Classes = { "icon-btn", "sq-34" }, HorizontalAlignment = HorizontalAlignment.Center };
                ToolTip.SetTip(playBtn, "Открыть видео на стенде");
                string presetId = t.PresetId;
                playBtn.Click += (_, __) => _ = LaunchPresetAsync(presetId, "");
                Grid.SetColumn(playBtn, 5);

                rowGrid.Children.Add(detCell);
                rowGrid.Children.Add(capBtn);
                rowGrid.Children.Add(zonesTb);
                rowGrid.Children.Add(rulesTb);
                rowGrid.Children.Add(stPill);
                rowGrid.Children.Add(playBtn);

                Border rowWrap = new Border
                {
                    BorderThickness = new Thickness(0, 0, 0, i < RuleTargets.Length - 1 ? 1 : 0),
                    Child = rowGrid,
                    Cursor = Avalonia.Input.Cursor.Default
                };
                rowWrap.Bind(Border.BorderBrushProperty, Dyn("BorderSubtleBrush"));
                rowWrap.Bind(Border.BackgroundProperty, Dyn(active ? "BedBrush" : "PanelBrush"));
                rowWrap.PointerPressed += (_, __) =>
                {
                    _selectedRuleKey = tk;
                    List<NormalizedEvent> evs = GetRuleEvents(tk);
                    if (evs.Count > 0) _ = SelectRuleEventAsync(evs[0].Id);
                    else { _selectedRuleEvId = null; _selectedRuleDetail = null; RenderRuleSuite(); }
                };
                RuleMatrixHost.Children.Add(rowWrap);
            }

            if (failCount > 0) SetPill(RuleOverallBadge, RuleOverallBadgeText, $"Баг: {failCount} без rule", "pill-red");
            else if (availCount > 0 && okCount == availCount) SetPill(RuleOverallBadge, RuleOverallBadgeText, $"{okCount} / {availCount} OK", "pill-green");
            else SetPill(RuleOverallBadge, RuleOverallBadgeText, $"{okCount} / {availCount}", "");

            RenderRuleDetail();
        }

        private async Task SelectRuleEventAsync(string id)
        {
            _selectedRuleEvId = id;
            try { _selectedRuleDetail = await _api.GetEventByIdAsync(id); }
            catch { _selectedRuleDetail = null; }
            RenderRuleSuite();
        }

        private void RenderRuleDetail()
        {
            RuleTargetDef t = RuleTargets.FirstOrDefault(x => x.Key == _selectedRuleKey) ?? RuleTargets[0];
            var r = ComputeRuleSummary(t);

            RuleDetailTitle.Text = t.Label;
            RuleDetailBadgesHost.Children.Clear();
            string stCls = r.status == "ok" ? "pill-green" : r.status == "fail" ? "pill-red" : r.status == "na" ? "" : "pill-yellow";
            RuleDetailBadgesHost.Children.Add(MakePill(r.statusText, stCls));
            RuleDetailBadgesHost.Children.Add(MakePill("Событий: " + r.evs.Count, ""));

            RuleDetailHint.Text = r.status == "ok" ? ("Найдены значения rule: " + string.Join(", ", r.rules))
                : r.status == "fail" ? "В полученных сработках отсутствует поле rule — баг воспроизводится."
                : r.status == "na" ? "Отмечено, что детектор отсутствует на данной модели камеры."
                : "Вызовите сработку через стенд или загрузите .pcapng.";

            bool filledOnly = ChkRuleFilledOnly.IsChecked == true;
            List<NormalizedEvent> evs = filledOnly ? r.evs.Where(e => e.Rules != null && e.Rules.Count > 0).ToList() : r.evs;
            RuleEvCount.Text = (filledOnly && r.evs.Count != evs.Count) ? (evs.Count + " / " + r.evs.Count) : evs.Count.ToString();

            RuleEventListHost.Children.Clear();
            if (evs.Count == 0)
            {
                RuleEventListHost.Children.Add(MakeEmptyBox(r.evs.Count > 0 && filledOnly
                    ? $"Нет событий с полем rule (всего: {r.evs.Count})."
                    : $"Событий для {t.Key} пока нет."));
            }
            else
            {
                foreach (NormalizedEvent ev in evs.Take(60))
                {
                    bool hasRule = ev.Rules != null && ev.Rules.Count > 0;
                    Button row = new Button { Classes = { "row-btn" } };
                    row.Classes.Set("active", ev.Id == _selectedRuleEvId);
                    string eid = ev.Id;
                    row.Click += (_, __) => _ = SelectRuleEventAsync(eid);

                    StackPanel sp = new StackPanel { Spacing = 4 };
                    Grid top = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
                    StackPanel badges = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
                    badges.Children.Add(MakePill(hasRule ? ("rule: " + string.Join(", ", ev.Rules)) : "нет rule", hasRule ? "pill-green" : "pill-red"));
                    badges.Children.Add(MakePill(string.IsNullOrEmpty(ev.SourceKey) ? "int_alarm" : ev.SourceKey, ""));
                    TextBlock tm = new TextBlock { Text = ev.ReceivedAt, Classes = { "mono", "dim" }, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
                    Grid.SetColumn(tm, 1);
                    top.Children.Add(badges);
                    top.Children.Add(tm);

                    Grid foot = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
                    TextBlock sum = new TextBlock { Text = string.IsNullOrEmpty(ev.Summary) ? ev.DetectorLabel : ev.Summary, FontSize = 12.5, TextWrapping = TextWrapping.Wrap };
                    sum.Bind(TextBlock.ForegroundProperty, Dyn("FgBrush"));
                    foot.Children.Add(sum);
                    if (!string.IsNullOrEmpty(ev.SourceTag))
                    {
                        TextBlock src = new TextBlock { Text = ev.SourceTag, Classes = { "mono", "dim" }, FontSize = 11, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                        Grid.SetColumn(src, 1);
                        foot.Children.Add(src);
                    }
                    sp.Children.Add(top);
                    sp.Children.Add(foot);
                    row.Content = sp;

                    Border wrap = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Child = row };
                    wrap.Bind(Border.BorderBrushProperty, Dyn("BorderSubtleBrush"));
                    RuleEventListHost.Children.Add(wrap);
                }
            }

            StoredEvent? se = _selectedRuleDetail;
            if (se != null && se.Meta != null && se.Meta.Detector == t.Key && evs.Any(x => x.Id == se.Meta.Id))
            {
                bool hasRule = se.Meta.Rules != null && se.Meta.Rules.Count > 0;
                JsonHighlighter.RenderRuleJson(RuleRawJsonText, se.RawJson ?? "{}", hasRule);
            }
            else
            {
                JsonHighlighter.RenderRuleJson(RuleRawJsonText, "{}", true);
            }
        }

        // ---- Logs Tab ----
        private async Task LoadLogsAsync()
        {
            try
            {
                string lvl = (LogLevelFilter.SelectedItem as ComboBoxItem)?.Tag as string ?? "ALL";
                string q = LogSearchInput.Text?.Trim() ?? "";
                var env = await _api.GetLogsAsync(lvl, q);
                LogFilePathText.Text = "Файл лога: " + (string.IsNullOrEmpty(env.LogPath) ? "—" : env.LogPath);
                LogTotalText.Text = "Записей в буфере: " + env.Total;

                LogRowsHost.Children.Clear();
                if (env.Entries.Count == 0)
                {
                    TextBlock empty = new TextBlock { Text = "Записей по выбранному фильтру нет.", Classes = { "dim" }, Padding = new Thickness(20), HorizontalAlignment = HorizontalAlignment.Center };
                    LogRowsHost.Children.Add(empty);
                    return;
                }

                foreach (LogEntry e in env.Entries)
                {
                    Grid row = new Grid { ColumnDefinitions = new ColumnDefinitions("172,78,128,*"), Margin = new Thickness(14, 7) };
                    TextBlock tm = new TextBlock { Text = e.Time ?? "", Classes = { "mono", "dim" }, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Top };

                    string l = (e.Level ?? "INFO").ToUpperInvariant();
                    string lBg = l == "ERROR" ? "DangerBgBrush" : l == "WARN" ? "WarnBgBrush" : "InfoBgBrush";
                    string lFg = l == "ERROR" ? "DangerFgBrush" : l == "WARN" ? "WarnFgBrush" : "InfoFgBrush";
                    Border lvlBadge = new Border { CornerRadius = new CornerRadius(5), Padding = new Thickness(7, 2), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
                    lvlBadge.Bind(Border.BackgroundProperty, Dyn(lBg));
                    TextBlock lvlTb = new TextBlock { Text = l, FontSize = 10.5, FontWeight = FontWeight.Bold };
                    lvlTb.Bind(TextBlock.ForegroundProperty, Dyn(lFg));
                    lvlBadge.Child = lvlTb;
                    Grid.SetColumn(lvlBadge, 1);

                    TextBlock src = new TextBlock { Text = e.Source ?? "", Classes = { "mono" }, FontSize = 12, VerticalAlignment = VerticalAlignment.Top, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 8, 0) };
                    src.Bind(TextBlock.ForegroundProperty, Dyn("FgBrush"));
                    Grid.SetColumn(src, 2);

                    TextBlock msg = new TextBlock { Text = e.Message ?? "", FontSize = 12.5, TextWrapping = TextWrapping.Wrap, LineHeight = 18 };
                    msg.Bind(TextBlock.ForegroundProperty, Dyn("FgBrush"));
                    Grid.SetColumn(msg, 3);

                    row.Children.Add(tm);
                    row.Children.Add(lvlBadge);
                    row.Children.Add(src);
                    row.Children.Add(msg);

                    Border wrap = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Child = row };
                    wrap.Bind(Border.BorderBrushProperty, Dyn("BorderSubtleBrush"));
                    LogRowsHost.Children.Add(wrap);
                }
            }
            catch (Exception ex)
            {
                LogRowsHost.Children.Clear();
                LogRowsHost.Children.Add(new TextBlock { Text = "Ошибка загрузки логов: " + ex.Message, Classes = { "dim" }, Padding = new Thickness(20) });
            }
        }

        private static Border MakePill(string text, string cls)
        {
            Border b = new Border { Classes = { "pill" } };
            if (!string.IsNullOrEmpty(cls)) b.Classes.Add(cls);
            b.Child = new TextBlock { Text = text };
            return b;
        }

        private static void SetPill(Border b, TextBlock tb, string text, string cls)
        {
            b.Classes.Remove("pill-green");
            b.Classes.Remove("pill-red");
            b.Classes.Remove("pill-yellow");
            b.Classes.Remove("pill-blue");
            if (!string.IsNullOrEmpty(cls)) b.Classes.Add(cls);
            tb.Text = text;
        }

        private static Border MakeEmptyBox(string text)
        {
            Border b = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Padding = new Thickness(18), Margin = new Thickness(0, 4) };
            b.Bind(Border.BorderBrushProperty, Dyn("BorderStrongBrush"));
            b.Child = new TextBlock { Text = text, Classes = { "dim" }, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
            return b;
        }
    }
}
