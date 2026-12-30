using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using DetectorQALab;

namespace DetectorQALab.Gui.Services
{
    public sealed class ConfigEnvelope
    {
        public AppConfig Config { get; set; } = new AppConfig();
        public string ConfigPath { get; set; } = "";
        public bool PortableMode { get; set; }
    }

    public sealed class LogsEnvelope
    {
        public List<LogEntry> Entries { get; set; } = new List<LogEntry>();
        public int Total { get; set; }
        public string LogPath { get; set; } = "";
    }

    public sealed class MediaTreeEnvelope
    {
        public List<string> Roots { get; set; } = new List<string>();
        public List<MediaFolderNode> Tree { get; set; } = new List<MediaFolderNode>();
    }

    public sealed class StandEnvelope
    {
        public StandState State { get; set; } = new StandState();
        public List<MediaItem> Items { get; set; } = new List<MediaItem>();
    }

    public sealed class ApiClient : IDisposable
    {
        private readonly HttpClient _http;
        private readonly HttpClient _sseHttp;
        public string BaseUrl { get; }

        public event Action<CameraSessionStatus>? StatusReceived;
        public event Action<NormalizedEvent>? DetectorEventReceived;
        public event Action<StandState>? StandStateReceived;

        public ApiClient(string baseUrl)
        {
            BaseUrl = string.IsNullOrEmpty(baseUrl)
                ? ("http://127.0.0.1:" + DetectorQALab.LocalServer.DefaultPort + "/")
                : (baseUrl.EndsWith("/") ? baseUrl : baseUrl + "/");

            _http = new HttpClient
            {
                BaseAddress = new Uri(BaseUrl),
                Timeout = TimeSpan.FromSeconds(120)
            };
            _sseHttp = new HttpClient
            {
                BaseAddress = new Uri(BaseUrl),
                Timeout = Timeout.InfiniteTimeSpan
            };
        }

        public string ResolveMediaPath(MediaItem? item)
        {
            if (item == null) return "";
            if (!string.IsNullOrEmpty(item.FolderPath) && File.Exists(item.FolderPath))
            {
                return item.FolderPath;
            }
            return BaseUrl + "api/media/file/" + Uri.EscapeDataString(item.Id ?? "");
        }

        public Task<byte[]> DownloadBytesAsync(string url)
        {
            return _http.GetByteArrayAsync(url);
        }

        public async Task<string> GetRawAsync(string path)
        {
            using HttpResponseMessage resp = await _http.GetAsync(path).ConfigureAwait(false);
            string text = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                throw new InvalidOperationException(ExtractError(text, (int)resp.StatusCode));
            }
            return text;
        }

        public async Task<string> PostJsonRawAsync(string path, object? body)
        {
            string json = JsonUtil.Serialize(body ?? new Dictionary<string, object>());
            using StringContent content = new StringContent(json, Encoding.UTF8, "application/json");
            using HttpResponseMessage resp = await _http.PostAsync(path, content).ConfigureAwait(false);
            string text = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                throw new InvalidOperationException(ExtractError(text, (int)resp.StatusCode));
            }
            return text;
        }

        public async Task<string> DeleteRawAsync(string path)
        {
            using HttpResponseMessage resp = await _http.DeleteAsync(path).ConfigureAwait(false);
            string text = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                throw new InvalidOperationException(ExtractError(text, (int)resp.StatusCode));
            }
            return text;
        }

        private static string ExtractError(string body, int code)
        {
            try
            {
                Dictionary<string, object>? d = JsonUtil.AsDict(JsonUtil.DeserializeObj(body));
                if (d != null && d.ContainsKey("error"))
                {
                    string err = JsonUtil.GetString(d, "error", "");
                    if (!string.IsNullOrEmpty(err)) return err;
                }
            }
            catch { }
            return "HTTP " + code;
        }

        public async Task<Dictionary<string, object>> GetServerInfoAsync()
        {
            string raw = await GetRawAsync("api/server/info").ConfigureAwait(false);
            return JsonUtil.AsDict(JsonUtil.DeserializeObj(raw)) ?? new Dictionary<string, object>();
        }

        public async Task<ConfigEnvelope> GetConfigAsync()
        {
            string raw = await GetRawAsync("api/config").ConfigureAwait(false);
            Dictionary<string, object>? d = JsonUtil.AsDict(JsonUtil.DeserializeObj(raw));
            ConfigEnvelope env = new ConfigEnvelope();
            if (d != null)
            {
                env.ConfigPath = JsonUtil.GetString(d, "configPath", "");
                env.PortableMode = JsonUtil.GetBool(d, "portableMode", false);
                if (d.ContainsKey("config") && d["config"] != null)
                {
                    env.Config = JsonUtil.Deserialize<AppConfig>(JsonUtil.Serialize(d["config"])) ?? new AppConfig();
                }
            }
            return env;
        }

        public async Task<AppConfig> SaveConfigAsync(object payload)
        {
            string raw = await PostJsonRawAsync("api/config", payload).ConfigureAwait(false);
            Dictionary<string, object>? d = JsonUtil.AsDict(JsonUtil.DeserializeObj(raw));
            if (d != null && d.ContainsKey("config") && d["config"] != null)
            {
                return JsonUtil.Deserialize<AppConfig>(JsonUtil.Serialize(d["config"])) ?? new AppConfig();
            }
            return new AppConfig();
        }

        public Task SaveUiPrefsAsync(string? theme = null, bool? newYearMode = null, bool? autoOpenStand = null, string? snowHintSeenSeason = null)
        {
            Dictionary<string, object> p = new Dictionary<string, object>();
            if (theme != null) p["theme"] = theme;
            if (newYearMode.HasValue) p["newYearMode"] = newYearMode.Value;
            if (autoOpenStand.HasValue) p["autoOpenStand"] = autoOpenStand.Value;
            if (snowHintSeenSeason != null) p["snowHintSeenSeason"] = snowHintSeenSeason;
            return PostJsonRawAsync("api/ui/prefs", p);
        }

        public async Task<(CameraProfile? saved, List<CameraProfile> list)> UpsertCameraAsync(CameraProfile cam)
        {
            string raw = await PostJsonRawAsync("api/cameras", cam).ConfigureAwait(false);
            Dictionary<string, object>? d = JsonUtil.AsDict(JsonUtil.DeserializeObj(raw));
            CameraProfile? saved = null;
            List<CameraProfile> list = new List<CameraProfile>();
            if (d != null)
            {
                if (d.ContainsKey("camera") && d["camera"] != null)
                    saved = JsonUtil.Deserialize<CameraProfile>(JsonUtil.Serialize(d["camera"]));
                if (d.ContainsKey("cameras") && d["cameras"] != null)
                    list = JsonUtil.Deserialize<List<CameraProfile>>(JsonUtil.Serialize(d["cameras"])) ?? new List<CameraProfile>();
            }
            return (saved, list);
        }

        public async Task<List<CameraProfile>> DeleteCameraAsync(string id)
        {
            string raw = await DeleteRawAsync("api/cameras/" + Uri.EscapeDataString(id)).ConfigureAwait(false);
            Dictionary<string, object>? d = JsonUtil.AsDict(JsonUtil.DeserializeObj(raw));
            if (d != null && d.ContainsKey("cameras") && d["cameras"] != null)
                return JsonUtil.Deserialize<List<CameraProfile>>(JsonUtil.Serialize(d["cameras"])) ?? new List<CameraProfile>();
            return new List<CameraProfile>();
        }

        public Task<string> ExportCamerasRawAsync(bool includePasswords)
        {
            return GetRawAsync("api/cameras/export?passwords=" + (includePasswords ? "1" : "0"));
        }

        public async Task<(int added, List<CameraProfile> list)> ImportCamerasRawAsync(string jsonText)
        {
            using StringContent content = new StringContent(jsonText, Encoding.UTF8, "application/json");
            using HttpResponseMessage resp = await _http.PostAsync("api/cameras/import", content).ConfigureAwait(false);
            string text = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) throw new InvalidOperationException(ExtractError(text, (int)resp.StatusCode));
            Dictionary<string, object>? d = JsonUtil.AsDict(JsonUtil.DeserializeObj(text));
            int added = d != null ? JsonUtil.GetInt(d, "added", 0) : 0;
            List<CameraProfile> list = new List<CameraProfile>();
            if (d != null && d.ContainsKey("cameras") && d["cameras"] != null)
                list = JsonUtil.Deserialize<List<CameraProfile>>(JsonUtil.Serialize(d["cameras"])) ?? new List<CameraProfile>();
            return (added, list);
        }

        public async Task<CameraSessionStatus> GetStatusAsync()
        {
            string raw = await GetRawAsync("api/status").ConfigureAwait(false);
            return JsonUtil.Deserialize<CameraSessionStatus>(raw) ?? new CameraSessionStatus();
        }

        public async Task<CameraSessionStatus> ConnectCameraAsync(string ip, int port, string proto, string user, string pass, bool startMonitor = true)
        {
            string raw = await PostJsonRawAsync("api/camera/connect", new Dictionary<string, object>
            {
                { "ip", ip }, { "port", port }, { "protocol", proto },
                { "username", user }, { "password", pass }, { "startMonitor", startMonitor }
            }).ConfigureAwait(false);
            return JsonUtil.Deserialize<CameraSessionStatus>(raw) ?? new CameraSessionStatus();
        }

        public async Task<CameraSessionStatus> DisconnectCameraAsync()
        {
            string raw = await PostJsonRawAsync("api/camera/disconnect", null).ConfigureAwait(false);
            return JsonUtil.Deserialize<CameraSessionStatus>(raw) ?? new CameraSessionStatus();
        }

        public async Task<CameraSessionStatus> SetMonitorPollingAsync(bool start)
        {
            string raw = await PostJsonRawAsync(start ? "api/monitor/start" : "api/monitor/stop", null).ConfigureAwait(false);
            return JsonUtil.Deserialize<CameraSessionStatus>(raw) ?? new CameraSessionStatus();
        }

        public Task ClearEventsAsync(string scope)
        {
            return PostJsonRawAsync("api/monitor/clear", new Dictionary<string, object> { { "scope", scope } });
        }

        public async Task<List<NormalizedEvent>> InjectRawJsonAsync(string rawJson)
        {
            string raw = await PostJsonRawAsync("api/monitor/inject", new Dictionary<string, object> { { "rawJson", rawJson } }).ConfigureAwait(false);
            return ParseEventsList(raw);
        }

        public async Task<List<NormalizedEvent>> RunDemoAsync()
        {
            string raw = await PostJsonRawAsync("api/monitor/demo", null).ConfigureAwait(false);
            return ParseEventsList(raw);
        }

        public async Task<List<NormalizedEvent>> GetEventsAsync(bool hideNoise = false)
        {
            string raw = await GetRawAsync("api/events?hideNoise=" + (hideNoise ? "1" : "0")).ConfigureAwait(false);
            return ParseEventsList(raw);
        }

        public async Task<StoredEvent?> GetEventByIdAsync(string id)
        {
            string raw = await GetRawAsync("api/events/" + Uri.EscapeDataString(id)).ConfigureAwait(false);
            return JsonUtil.Deserialize<StoredEvent>(raw);
        }

        private static List<NormalizedEvent> ParseEventsList(string raw)
        {
            Dictionary<string, object>? d = JsonUtil.AsDict(JsonUtil.DeserializeObj(raw));
            if (d != null && d.ContainsKey("events") && d["events"] != null)
            {
                return JsonUtil.Deserialize<List<NormalizedEvent>>(JsonUtil.Serialize(d["events"])) ?? new List<NormalizedEvent>();
            }
            return new List<NormalizedEvent>();
        }

        public async Task<CameraProbeResult> ProbeCameraAsync(string channel = "CH1")
        {
            string raw = await PostJsonRawAsync("api/checks/probe", new Dictionary<string, object> { { "channel", channel } }).ConfigureAwait(false);
            return JsonUtil.Deserialize<CameraProbeResult>(raw) ?? new CameraProbeResult();
        }

        public async Task<Dictionary<string, object>> ImportPcapFilesAsync(List<string> paths)
        {
            string raw = await PostJsonRawAsync("api/pcap/import", new Dictionary<string, object> { { "paths", paths } }).ConfigureAwait(false);
            return JsonUtil.AsDict(JsonUtil.DeserializeObj(raw)) ?? new Dictionary<string, object>();
        }

        public async Task<string> SaveLprProofAsync(string eventId, string modelInfo)
        {
            string raw = await PostJsonRawAsync("api/checks/lpr/save-proof", new Dictionary<string, object>
            {
                { "eventId", eventId }, { "modelInfo", modelInfo }
            }).ConfigureAwait(false);
            Dictionary<string, object>? d = JsonUtil.AsDict(JsonUtil.DeserializeObj(raw));
            return d != null ? JsonUtil.GetString(d, "path", "") : "";
        }

        public async Task<string> SaveRuleProofAsync(string modelInfo, List<Dictionary<string, object>> rows, List<string> eventIds)
        {
            string raw = await PostJsonRawAsync("api/checks/rules/save-proof", new Dictionary<string, object>
            {
                { "modelInfo", modelInfo }, { "rows", rows }, { "eventIds", eventIds }
            }).ConfigureAwait(false);
            Dictionary<string, object>? d = JsonUtil.AsDict(JsonUtil.DeserializeObj(raw));
            return d != null ? JsonUtil.GetString(d, "path", "") : "";
        }

        public async Task<List<DetectorPreset>> GetPresetsAsync()
        {
            string raw = await GetRawAsync("api/presets").ConfigureAwait(false);
            return ParsePresets(raw);
        }

        public async Task<List<DetectorPreset>> SetFavoriteVariantAsync(string presetId, string variantId)
        {
            string raw = await PostJsonRawAsync("api/presets/favorite", new Dictionary<string, object>
            {
                { "presetId", presetId }, { "variantId", variantId }
            }).ConfigureAwait(false);
            return ParsePresets(raw);
        }

        public async Task<List<DetectorPreset>> AddCustomVariantAsync(string presetId, string label, string kind, List<string> filePaths, string folderPath)
        {
            string raw = await PostJsonRawAsync("api/presets/custom-variant", new Dictionary<string, object>
            {
                { "presetId", presetId },
                { "label", label },
                { "kind", kind },
                { "filePaths", filePaths },
                { "folderPath", folderPath }
            }).ConfigureAwait(false);
            return ParsePresets(raw);
        }

        public async Task<List<DetectorPreset>> DeleteCustomVariantAsync(string presetId, string variantId)
        {
            string raw = await DeleteRawAsync("api/presets/custom-variant/" + Uri.EscapeDataString(presetId) + "/" + Uri.EscapeDataString(variantId)).ConfigureAwait(false);
            return ParsePresets(raw);
        }

        public async Task<List<DetectorPreset>> AddCustomPresetAsync(string title, string code, string category, string kind, bool playAudio, List<string> filePaths, string folderPath)
        {
            string raw = await PostJsonRawAsync("api/presets/custom", new Dictionary<string, object>
            {
                { "title", title },
                { "code", code },
                { "category", category },
                { "kind", kind },
                { "playAudio", playAudio },
                { "filePaths", filePaths },
                { "folderPath", folderPath }
            }).ConfigureAwait(false);
            return ParsePresets(raw);
        }

        public async Task<List<DetectorPreset>> DeleteCustomPresetAsync(string presetId)
        {
            string raw = await DeleteRawAsync("api/presets/custom/" + Uri.EscapeDataString(presetId)).ConfigureAwait(false);
            return ParsePresets(raw);
        }

        private static List<DetectorPreset> ParsePresets(string raw)
        {
            Dictionary<string, object>? d = JsonUtil.AsDict(JsonUtil.DeserializeObj(raw));
            if (d != null && d.ContainsKey("presets") && d["presets"] != null)
            {
                return JsonUtil.Deserialize<List<DetectorPreset>>(JsonUtil.Serialize(d["presets"])) ?? new List<DetectorPreset>();
            }
            return new List<DetectorPreset>();
        }

        public async Task<LprCatalog> GetLprCatalogAsync()
        {
            string raw = await GetRawAsync("api/lpr/catalog").ConfigureAwait(false);
            return JsonUtil.Deserialize<LprCatalog>(raw) ?? new LprCatalog();
        }

        public async Task<MediaTreeEnvelope> GetMediaTreeAsync()
        {
            string raw = await GetRawAsync("api/media/tree").ConfigureAwait(false);
            return ParseMediaTree(raw);
        }

        public async Task<MediaTreeEnvelope> AddMediaRootAsync(string path)
        {
            string raw = await PostJsonRawAsync("api/media/roots/add", new Dictionary<string, object> { { "path", path } }).ConfigureAwait(false);
            return ParseMediaTree(raw);
        }

        public async Task<MediaTreeEnvelope> RemoveMediaRootAsync(string path)
        {
            string raw = await PostJsonRawAsync("api/media/roots/remove", new Dictionary<string, object> { { "path", path } }).ConfigureAwait(false);
            return ParseMediaTree(raw);
        }

        public async Task<MediaTreeEnvelope> RescanMediaAsync()
        {
            string raw = await PostJsonRawAsync("api/media/rescan", null).ConfigureAwait(false);
            return ParseMediaTree(raw);
        }

        private static MediaTreeEnvelope ParseMediaTree(string raw)
        {
            MediaTreeEnvelope env = new MediaTreeEnvelope();
            Dictionary<string, object>? d = JsonUtil.AsDict(JsonUtil.DeserializeObj(raw));
            if (d != null)
            {
                if (d.ContainsKey("roots") && d["roots"] != null)
                    env.Roots = JsonUtil.Deserialize<List<string>>(JsonUtil.Serialize(d["roots"])) ?? new List<string>();
                if (d.ContainsKey("tree") && d["tree"] != null)
                    env.Tree = JsonUtil.Deserialize<List<MediaFolderNode>>(JsonUtil.Serialize(d["tree"])) ?? new List<MediaFolderNode>();
            }
            return env;
        }

        public async Task<StandEnvelope> GetStandStateAsync()
        {
            string raw = await GetRawAsync("api/stand/state").ConfigureAwait(false);
            return ParseStand(raw);
        }

        public async Task<StandEnvelope> SendStandCommandAsync(Dictionary<string, object> payload)
        {
            string raw = await PostJsonRawAsync("api/stand/command", payload).ConfigureAwait(false);
            return ParseStand(raw);
        }

        private static StandEnvelope ParseStand(string raw)
        {
            StandEnvelope env = new StandEnvelope();
            Dictionary<string, object>? d = JsonUtil.AsDict(JsonUtil.DeserializeObj(raw));
            if (d != null)
            {
                if (d.ContainsKey("state") && d["state"] != null)
                    env.State = JsonUtil.Deserialize<StandState>(JsonUtil.Serialize(d["state"])) ?? new StandState();
                if (d.ContainsKey("items") && d["items"] != null)
                    env.Items = JsonUtil.Deserialize<List<MediaItem>>(JsonUtil.Serialize(d["items"])) ?? new List<MediaItem>();
            }
            return env;
        }

        public async Task<LogsEnvelope> GetLogsAsync(string level, string query)
        {
            string url = "api/logs?level=" + Uri.EscapeDataString(level ?? "ALL") + "&q=" + Uri.EscapeDataString(query ?? "");
            string raw = await GetRawAsync(url).ConfigureAwait(false);
            Dictionary<string, object>? d = JsonUtil.AsDict(JsonUtil.DeserializeObj(raw));
            LogsEnvelope env = new LogsEnvelope();
            if (d != null)
            {
                env.Total = JsonUtil.GetInt(d, "total", 0);
                env.LogPath = JsonUtil.GetString(d, "logPath", "");
                if (d.ContainsKey("entries") && d["entries"] != null)
                {
                    env.Entries = JsonUtil.Deserialize<List<LogEntry>>(JsonUtil.Serialize(d["entries"])) ?? new List<LogEntry>();
                }
            }
            return env;
        }

        public Task<string> DownloadLogsTextAsync()
        {
            return GetRawAsync("api/logs/download");
        }

        public Task ClearLogsAsync()
        {
            return PostJsonRawAsync("api/logs/clear", null);
        }

        public void StartSse(CancellationToken ct)
        {
            Task.Run(async () =>
            {
                while (!ct.IsCancellationRequested)
                {
                    try
                    {
                        using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, "api/stream");
                        using HttpResponseMessage resp = await _sseHttp.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
                        if (!resp.IsSuccessStatusCode)
                        {
                            await Task.Delay(1500, ct).ConfigureAwait(false);
                            continue;
                        }

                        using Stream stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                        using StreamReader reader = new StreamReader(stream, Encoding.UTF8);

                        string eventName = "";
                        StringBuilder dataBuf = new StringBuilder();
                        while (!ct.IsCancellationRequested)
                        {
                            string? line = await reader.ReadLineAsync().ConfigureAwait(false);
                            if (line == null) break;

                            if (line.Length == 0)
                            {
                                if (!string.IsNullOrEmpty(eventName) && dataBuf.Length > 0)
                                {
                                    DispatchSse(eventName, dataBuf.ToString().TrimEnd('\r', '\n'));
                                }
                                eventName = "";
                                dataBuf.Clear();
                                continue;
                            }

                            if (line.StartsWith(":")) continue;
                            if (line.StartsWith("event:"))
                            {
                                eventName = line.Substring(6).Trim();
                            }
                            else if (line.StartsWith("data:"))
                            {
                                if (dataBuf.Length > 0) dataBuf.Append('\n');
                                dataBuf.Append(line.Substring(5).TrimStart());
                            }
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                    catch
                    {
                        try { await Task.Delay(1500, ct).ConfigureAwait(false); }
                        catch (OperationCanceledException) { break; }
                    }
                }
            }, ct);
        }

        private void DispatchSse(string eventName, string json)
        {
            try
            {
                if (eventName == "status")
                {
                    CameraSessionStatus? st = JsonUtil.Deserialize<CameraSessionStatus>(json);
                    if (st != null) StatusReceived?.Invoke(st);
                }
                else if (eventName == "detector_event")
                {
                    NormalizedEvent? ev = JsonUtil.Deserialize<NormalizedEvent>(json);
                    if (ev != null) DetectorEventReceived?.Invoke(ev);
                }
                else if (eventName == "stand_state")
                {
                    StandState? ss = JsonUtil.Deserialize<StandState>(json);
                    if (ss != null) StandStateReceived?.Invoke(ss);
                }
            }
            catch
            {
            }
        }

        public void Dispose()
        {
            try { _http.Dispose(); } catch { }
            try { _sseHttp.Dispose(); } catch { }
        }
    }
}
