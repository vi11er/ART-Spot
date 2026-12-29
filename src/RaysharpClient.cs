using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace DetectorQALab
{
    public class RaysharpClient : IDisposable
    {
        private readonly object _stateLock = new object();
        private readonly object _eventsLock = new object();
        private readonly object _diagLock = new object();

        private CameraSessionStatus _status = new CameraSessionStatus();
        private string _username = "";
        private string _password = "";
        private string _cookie = "";
        private string _csrfToken = "";
        private int _nextSeqNum = 1;
        private bool _disposed = false;

        private Thread _hbThread;
        private Thread _pollThread;
        private volatile bool _stopThreads = false;

        private bool _filterEnabledOnly = true;
        private bool _hasEnabledSnapshot = false;
        private readonly HashSet<string> _enabledDetectors = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private DateTime _lastCapsRefreshUtc = DateTime.MinValue;

        private readonly List<StoredEvent> _events = new List<StoredEvent>();
        private readonly List<DiagnosticEntry> _diagnostics = new List<DiagnosticEntry>();
        private const int MaxEvents = 500;
        private const int MaxSnapshotsInMemory = 150;
        private const int MaxDiagnostics = 200;

        public Func<StandState> GetStandStateCallback { get; set; }
        public Action<NormalizedEvent> OnNewEvent { get; set; }
        public Action<CameraSessionStatus> OnStatusChanged { get; set; }
        public Action<DiagnosticEntry> OnDiagnostic { get; set; }

        static RaysharpClient()
        {
#if !NET8_0_OR_GREATER
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls | SecurityProtocolType.Ssl3;
            }
            catch
            {
            }
#endif
            ServicePointManager.ServerCertificateValidationCallback = delegate(object sender, X509Certificate cert, X509Chain chain, SslPolicyErrors errors)
            {
                return true;
            };
            ServicePointManager.Expect100Continue = false;
            ServicePointManager.DefaultConnectionLimit = 32;
        }

        public CameraSessionStatus GetStatus()
        {
            lock (_stateLock)
            {
                return CloneStatus(_status);
            }
        }

        private static CameraSessionStatus CloneStatus(CameraSessionStatus s)
        {
            CameraSessionStatus c = new CameraSessionStatus();
            c.Connected = s.Connected;
            c.Connecting = s.Connecting;
            c.Polling = s.Polling;
            c.CameraIp = s.CameraIp;
            c.Port = s.Port;
            c.Protocol = s.Protocol;
            c.SiteVersion = s.SiteVersion;
            c.DeviceType = s.DeviceType;
            c.DeviceModel = s.DeviceModel;
            c.FirmwareVersion = s.FirmwareVersion;
            c.CustomName = s.CustomName;
            c.LoginExclusivity = s.LoginExclusivity;
            c.LastError = s.LastError;
            c.HeartbeatOkCount = s.HeartbeatOkCount;
            c.LastHeartbeatAt = s.LastHeartbeatAt;
            c.ReaderId = s.ReaderId;
            c.Sequence = s.Sequence;
            c.LapNumber = s.LapNumber;
            c.HasLapNumber = s.HasLapNumber;
            c.EventCount = s.EventCount;
            c.SubscribeMode = s.SubscribeMode;
            c.PollIntervalMs = s.PollIntervalMs;
            c.FilterEnabledOnly = s.FilterEnabledOnly;
            c.HasEnabledSnapshot = s.HasEnabledSnapshot;
            c.EnabledDetectors = s.EnabledDetectors != null ? new List<string>(s.EnabledDetectors) : new List<string>();
            return c;
        }

        public void UpdateEnabledDetectors(IEnumerable<string> enabledKeys, bool validSnapshot)
        {
            bool changed = false;
            lock (_stateLock)
            {
                HashSet<string> next = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (enabledKeys != null)
                {
                    foreach (string k in enabledKeys)
                    {
                        if (!string.IsNullOrEmpty(k)) next.Add(k.Trim().ToUpperInvariant());
                    }
                }
                if (_hasEnabledSnapshot != validSnapshot || !_enabledDetectors.SetEquals(next))
                {
                    changed = true;
                }
                _enabledDetectors.Clear();
                foreach (string k in next) _enabledDetectors.Add(k);
                _hasEnabledSnapshot = validSnapshot;
                _status.HasEnabledSnapshot = validSnapshot;
                _status.FilterEnabledOnly = _filterEnabledOnly;
                _status.EnabledDetectors = new List<string>(_enabledDetectors);
                _status.EnabledDetectors.Sort(StringComparer.OrdinalIgnoreCase);
            }
            if (changed) NotifyStatus();
        }

        public void SetFilterEnabledOnly(bool enabled)
        {
            lock (_stateLock)
            {
                _filterEnabledOnly = enabled;
                _status.FilterEnabledOnly = enabled;
            }
            NotifyStatus();
        }

        private bool ShouldAcceptLiveDetector(string det)
        {
            lock (_stateLock)
            {
                if (!_filterEnabledOnly || !_hasEnabledSnapshot) return true;
                return _enabledDetectors.Contains((det ?? "").Trim());
            }
        }

        private void TryRefreshEnabledDetectors()
        {
            bool connected;
            bool needRefresh;
            lock (_stateLock)
            {
                connected = _status.Connected;
                needRefresh = !_hasEnabledSnapshot || (DateTime.UtcNow - _lastCapsRefreshUtc).TotalSeconds >= 8.0;
            }
            if (!connected || !needRefresh) return;

            lock (_stateLock) { _lastCapsRefreshUtc = DateTime.UtcNow; }

            int code;
            string body;
            Dictionary<string, string> hdrs;
            string err;
            bool isTimeout;
            if (SendSessionPost("/API/Event/ChnSmart/Get", "{\"version\":\"1.0\",\"data\":{\"no_need_items\":[\"switch\"]}}", 4000, out code, out body, out hdrs, out err, out isTimeout))
            {
                if (code == 200 && !string.IsNullOrEmpty(body))
                {
                    List<string> enabledKeys;
                    if (CheckSuiteService.TryExtractEnabledDetectorsFromChnSmart(body, "CH1", out enabledKeys))
                    {
                        UpdateEnabledDetectors(enabledKeys, true);
                    }
                }
            }
        }

        private void NotifyStatus()
        {
            Action<CameraSessionStatus> cb = OnStatusChanged;
            if (cb != null)
            {
                try { cb(GetStatus()); }
                catch { }
            }
        }

        public void UpdatePollerSettings(int pollIntervalMs, string subscribeMode)
        {
            lock (_stateLock)
            {
                if (pollIntervalMs >= 250 && pollIntervalMs <= 30000)
                {
                    _status.PollIntervalMs = pollIntervalMs;
                }
                if (!string.IsNullOrEmpty(subscribeMode))
                {
                    string mode = (subscribeMode == "standard") ? "standard" : "extended";
                    if (_status.SubscribeMode != mode)
                    {
                        _status.SubscribeMode = mode;
                        _status.ReaderId = -1;
                        _status.Sequence = 0;
                        _status.HasLapNumber = false;
                    }
                }
            }
            NotifyStatus();
        }

        public CameraSessionStatus Connect(string ip, int port, string protocol, string username, string password, int pollIntervalMs, string subscribeMode, bool startMonitor)
        {
            Disconnect();

            string cleanIp = (ip ?? "").Trim();
            if (cleanIp.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) cleanIp = cleanIp.Substring(7);
            if (cleanIp.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) cleanIp = cleanIp.Substring(8);
            cleanIp = cleanIp.TrimEnd('/');

            if (string.IsNullOrEmpty(cleanIp))
            {
                lock (_stateLock)
                {
                    _status.LastError = "Не указан IP-адрес камеры";
                }
                NotifyStatus();
                return GetStatus();
            }

            if (port <= 0) port = 80;
            string proto = (string.Equals(protocol, "https", StringComparison.OrdinalIgnoreCase)) ? "https" : "http";

            lock (_stateLock)
            {
                _status = new CameraSessionStatus();
                _status.Connecting = true;
                _status.CameraIp = cleanIp;
                _status.Port = port;
                _status.Protocol = proto;
                _status.PollIntervalMs = pollIntervalMs >= 250 ? pollIntervalMs : 1000;
                _status.SubscribeMode = (subscribeMode == "standard") ? "standard" : "extended";
                _status.FilterEnabledOnly = _filterEnabledOnly;
                _status.HasEnabledSnapshot = false;
                _status.EnabledDetectors = new List<string>();
                _enabledDetectors.Clear();
                _hasEnabledSnapshot = false;
                _lastCapsRefreshUtc = DateTime.MinValue;
                _username = username ?? "";
                _password = password ?? "";
                _cookie = "";
                _csrfToken = "";
                lock (_eventsLock)
                {
                    _status.EventCount = _events.Count;
                }
            }
            NotifyStatus();

            string err;
            bool ok = PerformLoginFlow(out err);
            lock (_stateLock)
            {
                _status.Connecting = false;
                _status.Connected = ok;
                _status.LastError = ok ? "" : err;
                if (ok && startMonitor) _status.Polling = true;
            }
            NotifyStatus();

            if (ok)
            {
                _stopThreads = false;
                _hbThread = new Thread(HeartbeatLoop);
                _hbThread.IsBackground = true;
                _hbThread.Start();

                if (startMonitor)
                {
                    _pollThread = new Thread(PollLoop);
                    _pollThread.IsBackground = true;
                    _pollThread.Start();
                }
            }

            return GetStatus();
        }

        public void Disconnect()
        {
            _stopThreads = true;
            Thread hb = _hbThread;
            Thread pl = _pollThread;
            _hbThread = null;
            _pollThread = null;

            if (hb != null && hb.IsAlive) { try { hb.Join(1200); } catch { } }
            if (pl != null && pl.IsAlive) { try { pl.Join(1200); } catch { } }

            lock (_stateLock)
            {
                _status.Connected = false;
                _status.Connecting = false;
                _status.Polling = false;
                _status.ReaderId = -1;
                _status.Sequence = 0;
                _status.HasLapNumber = false;
                _status.HasEnabledSnapshot = false;
                _status.EnabledDetectors = new List<string>();
                _enabledDetectors.Clear();
                _hasEnabledSnapshot = false;
                _lastCapsRefreshUtc = DateTime.MinValue;
                _cookie = "";
                _csrfToken = "";
            }
            NotifyStatus();
        }

        public void StartMonitor()
        {
            lock (_stateLock)
            {
                if (!_status.Connected) return;
                if (_status.Polling && _pollThread != null && _pollThread.IsAlive) return;
                _status.Polling = true;
                _status.ReaderId = -1;
                _status.Sequence = 0;
                _status.HasLapNumber = false;
            }
            _stopThreads = false;
            if (_pollThread == null || !_pollThread.IsAlive)
            {
                _pollThread = new Thread(PollLoop);
                _pollThread.IsBackground = true;
                _pollThread.Start();
            }
            NotifyStatus();
        }

        public void StopMonitor()
        {
            lock (_stateLock)
            {
                _status.Polling = false;
                _status.ReaderId = -1;
            }
            NotifyStatus();
        }

        private string BaseUrl()
        {
            lock (_stateLock)
            {
                bool defaultPort = (_status.Protocol == "http" && _status.Port == 80) ||
                                   (_status.Protocol == "https" && _status.Port == 443);
                if (defaultPort)
                {
                    return string.Format("{0}://{1}", _status.Protocol, _status.CameraIp);
                }
                return string.Format("{0}://{1}:{2}", _status.Protocol, _status.CameraIp, _status.Port);
            }
        }

        private bool PerformLoginFlow(out string errMsg)
        {
            errMsg = "";
            string baseUrl = BaseUrl();

            // Step A: /API/Login/Range (non-fatal)
            int rangeCode;
            string rangeBody;
            Dictionary<string, string> rangeHeaders;
            string rangeErr;
            bool rangeTimeout;
            if (SendHttpPost(baseUrl + "/API/Login/Range", "{\"version\":\"1.0\"}", null, 6000, out rangeCode, out rangeBody, out rangeHeaders, out rangeErr, out rangeTimeout))
            {
                AddDiag("POST", "/API/Login/Range", rangeCode, rangeCode == 200 ? "ok" : "warn", rangeCode == 200 ? "Range получен" : rangeErr, rangeBody);
                if (rangeCode == 200 && !string.IsNullOrEmpty(rangeBody))
                {
                    try
                    {
                        Dictionary<string, object> root = JsonUtil.AsDict(JsonUtil.DeserializeObj(rangeBody));
                        Dictionary<string, object> data = JsonUtil.GetDict(root, "data");
                        if (data != null)
                        {
                            lock (_stateLock)
                            {
                                string sv = JsonUtil.GetString(data, "site_version", "");
                                if (!string.IsNullOrEmpty(sv)) _status.SiteVersion = sv;
                                string dt = JsonUtil.GetString(data, "device_type", "");
                                if (!string.IsNullOrEmpty(dt)) _status.DeviceType = dt;
                                _status.LoginExclusivity = JsonUtil.GetBool(data, "login_exclusivity", false);
                                string cn = JsonUtil.GetString(data, "custom_name", "");
                                if (!string.IsNullOrEmpty(cn)) _status.CustomName = cn;
                            }
                        }
                    }
                    catch
                    {
                    }
                }
            }
            else
            {
                AddDiag("POST", "/API/Login/Range", rangeCode, "warn", "Не удалось запросить Range: " + rangeErr, rangeBody);
            }

            // Step B: /API/Web/Login with Digest Auth
            string loginBody = BuildWebLoginBody(false);
            int code1;
            string body1;
            Dictionary<string, string> hdr1;
            string err1;
            bool timeout1;
            if (!SendHttpPost(baseUrl + "/API/Web/Login", loginBody, null, 7000, out code1, out body1, out hdr1, out err1, out timeout1))
            {
                errMsg = "Камера недоступна: " + err1;
                AddDiag("POST", "/API/Web/Login", code1, "error", errMsg, body1);
                return false;
            }

            if (code1 == 200)
            {
                if (TryApplySessionHeaders(hdr1))
                {
                    AddDiag("POST", "/API/Web/Login", 200, "ok", "Авторизация успешна (без Digest)", body1);
                    TryFetchSystemBaseInfo();
                    return true;
                }
            }

            string wwwAuth = GetHeaderCI(hdr1, "WWW-Authenticate");
            if (string.IsNullOrEmpty(wwwAuth))
            {
                errMsg = string.Format("HTTP {0}: отсутствует WWW-Authenticate", code1);
                AddDiag("POST", "/API/Web/Login", code1, "error", errMsg, body1);
                return false;
            }

            string authHeader = BuildDigestHeader("POST", "/API/Web/Login", wwwAuth, _username, _password);
            Dictionary<string, string> authHdrs = new Dictionary<string, string>();
            authHdrs["Authorization"] = authHeader;

            int code2;
            string body2;
            Dictionary<string, string> hdr2;
            string err2;
            bool timeout2;
            SendHttpPost(baseUrl + "/API/Web/Login", loginBody, authHdrs, 7000, out code2, out body2, out hdr2, out err2, out timeout2);

            if (code2 == 400)
            {
                // Fallback body {"version":"1.0"}
                string fallbackBody = BuildWebLoginBody(true);
                string www2 = GetHeaderCI(hdr2, "WWW-Authenticate");
                if (!string.IsNullOrEmpty(www2)) wwwAuth = www2;
                authHdrs["Authorization"] = BuildDigestHeader("POST", "/API/Web/Login", wwwAuth, _username, _password);
                SendHttpPost(baseUrl + "/API/Web/Login", fallbackBody, authHdrs, 7000, out code2, out body2, out hdr2, out err2, out timeout2);
            }

            if (code2 == 200 && TryApplySessionHeaders(hdr2))
            {
                AddDiag("POST", "/API/Web/Login", 200, "ok", "Digest-логин успешен", body2);
                TryFetchSystemBaseInfo();
                return true;
            }

            if (code2 == 401)
            {
                errMsg = "Ошибка авторизации (401): проверьте логин и пароль";
            }
            else
            {
                errMsg = string.Format("Ошибка входа HTTP {0}: {1}", code2, string.IsNullOrEmpty(err2) ? TrimSnippet(body2, 160) : err2);
            }
            AddDiag("POST", "/API/Web/Login", code2, "error", errMsg, body2);
            return false;
        }

        private string BuildWebLoginBody(bool minimalFallback)
        {
            if (minimalFallback) return "{\"version\":\"1.0\"}";

            bool excl;
            string customName;
            lock (_stateLock)
            {
                excl = _status.LoginExclusivity;
                customName = _status.CustomName;
            }

            if (excl && !string.IsNullOrEmpty(customName))
            {
                int oemNum;
                if (int.TryParse(customName, out oemNum))
                {
                    return string.Format("{{\"version\":\"1.0\",\"data\":{{\"oem_type\":{0},\"remote_terminal_info\":\"CGI,RaysharpApiClient\"}}}}", oemNum);
                }
                return string.Format("{{\"version\":\"1.0\",\"data\":{{\"oem_type\":\"{0}\",\"remote_terminal_info\":\"CGI,RaysharpApiClient\"}}}}", customName.Replace("\"", ""));
            }

            return "{\"version\":\"1.0\",\"data\":{}}";
        }

        private bool TryApplySessionHeaders(Dictionary<string, string> headers)
        {
            string rawCookie = GetHeaderCI(headers, "Set-Cookie");
            string token = GetHeaderCI(headers, "X-csrftoken");

            string cookieVal = "";
            if (!string.IsNullOrEmpty(rawCookie))
            {
                int semi = rawCookie.IndexOf(';');
                cookieVal = (semi > 0 ? rawCookie.Substring(0, semi) : rawCookie).Trim();
            }

            if (!string.IsNullOrEmpty(cookieVal) && !string.IsNullOrEmpty(token))
            {
                lock (_stateLock)
                {
                    _cookie = cookieVal;
                    _csrfToken = token.Trim();
                }
                return true;
            }
            return false;
        }

        private void TryFetchSystemBaseInfo()
        {
            int code;
            string body;
            Dictionary<string, string> hdrs;
            string err;
            bool isTimeout;
            if (SendSessionPost("/API/SystemInfo/Base/Get", "{\"version\":\"1.0\",\"data\":{}}", 5000, out code, out body, out hdrs, out err, out isTimeout))
            {
                if (code == 200 && !string.IsNullOrEmpty(body))
                {
                    try
                    {
                        Dictionary<string, object> root = JsonUtil.AsDict(JsonUtil.DeserializeObj(body));
                        Dictionary<string, object> data = JsonUtil.GetDict(root, "data");
                        if (data != null)
                        {
                            string devModel = JsonUtil.GetString(data, "device_type", "");
                            if (string.IsNullOrEmpty(devModel)) devModel = JsonUtil.GetString(data, "device_model", "");
                            if (string.IsNullOrEmpty(devModel)) devModel = JsonUtil.GetString(data, "device_name", "");

                            string fw = JsonUtil.GetString(data, "firmware_version", "");
                            if (string.IsNullOrEmpty(fw)) fw = JsonUtil.GetString(data, "software_version", "");
                            if (string.IsNullOrEmpty(fw)) fw = JsonUtil.GetString(data, "app_version", "");

                            string hw = JsonUtil.GetString(data, "hardware_version", "");
                            string combined = (devModel + " " + fw).Trim();
                            if (string.IsNullOrEmpty(combined)) combined = hw;

                            lock (_stateLock)
                            {
                                if (!string.IsNullOrEmpty(devModel)) _status.DeviceModel = devModel;
                                if (!string.IsNullOrEmpty(fw)) _status.FirmwareVersion = fw;
                                if (!string.IsNullOrEmpty(combined)) _status.SiteVersion = combined;
                            }
                            NotifyStatus();
                        }
                    }
                    catch
                    {
                    }
                }
            }
        }

        private void HeartbeatLoop()
        {
            while (!_stopThreads && !_disposed)
            {
                for (int i = 0; i < 150; i++)
                {
                    if (_stopThreads || _disposed) return;
                    Thread.Sleep(100);
                }

                bool connected;
                lock (_stateLock) { connected = _status.Connected; }
                if (!connected) return;

                int code;
                string body;
                Dictionary<string, string> hdrs;
                string err;
                bool isTimeout;
                bool sent = SendSessionPost("/API/Login/Heartbeat", "{\"version\":\"1.0\",\"data\":{\"keep_alive\":true}}", 6000, out code, out body, out hdrs, out err, out isTimeout);

                bool hbOk = false;
                if (sent && code == 200 && !string.IsNullOrEmpty(body))
                {
                    if (body.IndexOf("\"success\"", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        hbOk = true;
                    }
                }

                if (hbOk)
                {
                    lock (_stateLock)
                    {
                        _status.HeartbeatOkCount++;
                        _status.LastHeartbeatAt = DateTime.Now.ToString("HH:mm:ss");
                        _status.LastError = "";
                    }
                    NotifyStatus();
                }
                else
                {
                    AddDiag("POST", "/API/Login/Heartbeat", code, "warn", "Heartbeat не прошёл, переподключение...", body);
                    string reErr;
                    bool reOk = PerformLoginFlow(out reErr);
                    lock (_stateLock)
                    {
                        _status.Connected = reOk;
                        _status.ReaderId = -1;
                        _status.Sequence = 0;
                        _status.HasLapNumber = false;
                        _status.LastError = reOk ? "" : reErr;
                    }
                    NotifyStatus();
                }
            }
        }

        private void PollLoop()
        {
            while (!_stopThreads && !_disposed)
            {
                bool polling;
                bool connected;
                int readerId;
                int seq;
                int lap;
                bool hasLap;
                string subMode;
                int intervalMs;

                lock (_stateLock)
                {
                    polling = _status.Polling;
                    connected = _status.Connected;
                    readerId = _status.ReaderId;
                    seq = _status.Sequence;
                    lap = _status.LapNumber;
                    hasLap = _status.HasLapNumber;
                    subMode = _status.SubscribeMode;
                    intervalMs = _status.PollIntervalMs;
                }

                if (!polling || !connected)
                {
                    Thread.Sleep(200);
                    continue;
                }

                TryRefreshEnabledDetectors();

                string reqBody = BuildEventCheckBody(readerId, seq, lap, hasLap, subMode);
                int code;
                string body;
                Dictionary<string, string> hdrs;
                string err;
                bool isTimeout;
                bool sent = SendSessionPost("/API/Event/Check", reqBody, 35000, out code, out body, out hdrs, out err, out isTimeout);

                if (!sent)
                {
                    if (isTimeout)
                    {
                        // Normal long-poll idle timeout when camera has no events yet
                        lock (_stateLock) { _status.LastError = ""; }
                        SleepInterruptible(200);
                        continue;
                    }
                    lock (_stateLock) { _status.LastError = "Event/Check: " + err; }
                    AddDiag("POST", "/API/Event/Check", code, "error", err, body);
                    NotifyStatus();
                    SleepInterruptible(Math.Max(1500, intervalMs));
                    continue;
                }

                if (code == 401 || code == 403 || (!string.IsNullOrEmpty(body) && (body.IndexOf("no_login", StringComparison.OrdinalIgnoreCase) >= 0 || body.IndexOf("session_expired", StringComparison.OrdinalIgnoreCase) >= 0)))
                {
                    AddDiag("POST", "/API/Event/Check", code, "warn", "Сессия истекла, перелогин...", body);
                    string reErr;
                    bool reOk = PerformLoginFlow(out reErr);
                    lock (_stateLock)
                    {
                        _status.Connected = reOk;
                        _status.ReaderId = -1;
                        _status.Sequence = 0;
                        _status.HasLapNumber = false;
                        _status.LastError = reOk ? "" : reErr;
                    }
                    NotifyStatus();
                    SleepInterruptible(500);
                    continue;
                }

                if (code == 400 || (!string.IsNullOrEmpty(body) && (body.IndexOf("Not found reader", StringComparison.OrdinalIgnoreCase) >= 0 || body.IndexOf("readerID_invalid", StringComparison.OrdinalIgnoreCase) >= 0 || body.IndexOf("illegal string length", StringComparison.OrdinalIgnoreCase) >= 0)))
                {
                    bool fallbackStd = (code == 400 && readerId < 0 && subMode == "extended") || (body != null && body.IndexOf("plus_eventchk", StringComparison.OrdinalIgnoreCase) >= 0);
                    AddDiag("POST", "/API/Event/Check", code, "warn", fallbackStd ? "Сброс reader_id и авто-переключение в стандартный режим" : "Сброс reader_id", body);
                    lock (_stateLock)
                    {
                        _status.ReaderId = -1;
                        _status.Sequence = 0;
                        _status.HasLapNumber = false;
                        if (fallbackStd)
                        {
                            _status.SubscribeMode = "standard";
                        }
                    }
                    NotifyStatus();
                    SleepInterruptible(400);
                    continue;
                }

                if (code == 200 && !string.IsNullOrEmpty(body))
                {
                    int newReader = readerId;
                    int newSeq = seq;
                    int newLap = lap;
                    bool newHasLap = hasLap;
                    IngestRawEventCheckJson(body, false, out newReader, out newSeq, out newLap, out newHasLap);

                    lock (_stateLock)
                    {
                        if (newReader >= 0) _status.ReaderId = newReader;
                        _status.Sequence = newSeq;
                        _status.LapNumber = newLap;
                        _status.HasLapNumber = newHasLap;
                        _status.LastError = "";
                        lock (_eventsLock)
                        {
                            _status.EventCount = _events.Count;
                        }
                    }
                    NotifyStatus();
                }
                else
                {
                    AddDiag("POST", "/API/Event/Check", code, "warn", "Неожиданный ответ: HTTP " + code, body);
                }

                SleepInterruptible(intervalMs);
            }
        }

        private void SleepInterruptible(int ms)
        {
            int steps = Math.Max(1, ms / 100);
            for (int i = 0; i < steps; i++)
            {
                if (_stopThreads || _disposed) return;
                bool polling;
                lock (_stateLock) { polling = _status.Polling; }
                if (!polling) return;
                Thread.Sleep(100);
            }
        }

        private static string BuildEventCheckBody(int readerId, int seq, int lap, bool hasLap, string subMode)
        {
            Dictionary<string, object> data = new Dictionary<string, object>();
            if (subMode == "extended")
            {
                data["plus_eventchk"] = "eventAiPushPic";
                Dictionary<string, object> ev = new Dictionary<string, object>();
                ev["event"] = new string[] { "all" };
                Dictionary<string, object> ext = new Dictionary<string, object>();
                ext["subscribe_type"] = new object[] { ev };
                data["ext_data"] = ext;
            }
            if (readerId >= 0)
            {
                data["reader_id"] = readerId;
                data["sequence"] = seq;
                if (hasLap)
                {
                    data["lap_number"] = lap;
                }
            }
            Dictionary<string, object> root = new Dictionary<string, object>();
            root["version"] = "1.0";
            root["data"] = data;
            return JsonUtil.Serialize(root);
        }

        public bool SendSessionRequest(string path, string jsonBody, int timeoutMs, out int code, out string respBody, out Dictionary<string, string> respHeaders, out string err, out bool isTimeout)
        {
            return SendSessionPost(path, jsonBody, timeoutMs, out code, out respBody, out respHeaders, out err, out isTimeout);
        }

        public bool FetchCameraSnapshotDataUrl(string channel, out string dataUrl, out string err)
        {
            dataUrl = "";
            err = "";
            bool connected;
            string c;
            string t;
            lock (_stateLock)
            {
                connected = _status.Connected;
                c = _cookie;
                t = _csrfToken;
            }
            if (!connected)
            {
                err = "Камера не подключена";
                return false;
            }

            string ch = string.IsNullOrEmpty(channel) ? "CH1" : channel.Trim().ToUpperInvariant();
            if (!ch.StartsWith("CH")) ch = "CH" + ch;

            string[] bodies = new string[]
            {
                "{\"version\":\"1.0\",\"data\":{\"channel\":\"" + ch.Replace("\"", "") + "\"}}",
                "{\"version\":\"1.0\",\"data\":{}}"
            };

            string baseUrl = BaseUrl();
            string lastErr = "";
            for (int i = 0; i < bodies.Length; i++)
            {
                byte[] rawBytes;
                string contentType;
                int code;
                string reqErr;
                if (SendHttpPostRaw(baseUrl + "/API/Snapshot/Get", bodies[i], c, t, 8000, out code, out rawBytes, out contentType, out reqErr))
                {
                    if (code == 200 && rawBytes != null && rawBytes.Length > 32)
                    {
                        bool isJpeg = (rawBytes[0] == 0xFF && rawBytes[1] == 0xD8);
                        bool isPng = (rawBytes[0] == 0x89 && rawBytes[1] == 0x50);
                        if (isJpeg || isPng || (contentType != null && contentType.IndexOf("image/", StringComparison.OrdinalIgnoreCase) >= 0))
                        {
                            string mime = isPng ? "image/png" : "image/jpeg";
                            dataUrl = "data:" + mime + ";base64," + Convert.ToBase64String(rawBytes);
                            AddDiag("POST", "/API/Snapshot/Get", code, "ok", "Снапшот получен (" + rawBytes.Length + " байт)", "");
                            return true;
                        }

                        string text = Encoding.UTF8.GetString(rawBytes);
                        string foundB64 = TryExtractSnapshotBase64(text);
                        if (!string.IsNullOrEmpty(foundB64))
                        {
                            if (foundB64.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase))
                            {
                                dataUrl = foundB64;
                            }
                            else
                            {
                                dataUrl = "data:image/jpeg;base64," + foundB64;
                            }
                            AddDiag("POST", "/API/Snapshot/Get", code, "ok", "Снапшот из JSON получен", "");
                            return true;
                        }
                        lastErr = "Ответ 200, но изображение не найдено: " + TrimSnippet(text, 140);
                    }
                    else
                    {
                        lastErr = string.IsNullOrEmpty(reqErr) ? ("HTTP " + code) : reqErr;
                    }
                }
                else
                {
                    lastErr = string.IsNullOrEmpty(reqErr) ? "Нет ответа от /API/Snapshot/Get" : reqErr;
                }
            }

            err = lastErr;
            AddDiag("POST", "/API/Snapshot/Get", 0, "warn", "Не удалось получить кадр: " + err, "");
            return false;
        }

        private static bool SendHttpPostRaw(string url, string jsonBody, string cookie, string csrf, int timeoutMs, out int statusCode, out byte[] responseBytes, out string contentType, out string errorMsg)
        {
            statusCode = 0;
            responseBytes = null;
            contentType = "";
            errorMsg = "";
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "POST";
                req.ContentType = "application/json";
                req.Timeout = timeoutMs;
                req.ReadWriteTimeout = timeoutMs;
                req.KeepAlive = true;
                if (!string.IsNullOrEmpty(cookie)) req.Headers["Cookie"] = cookie;
                if (!string.IsNullOrEmpty(csrf)) req.Headers["X-csrftoken"] = csrf;

                byte[] payload = Encoding.UTF8.GetBytes(jsonBody ?? "{}");
                req.ContentLength = payload.Length;
                using (Stream s = req.GetRequestStream())
                {
                    s.Write(payload, 0, payload.Length);
                }

                try
                {
                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    {
                        statusCode = (int)resp.StatusCode;
                        contentType = resp.ContentType ?? "";
                        responseBytes = ReadStreamBytes(resp.GetResponseStream());
                        return true;
                    }
                }
                catch (WebException wex)
                {
                    if (wex.Response != null)
                    {
                        HttpWebResponse errResp = (HttpWebResponse)wex.Response;
                        statusCode = (int)errResp.StatusCode;
                        contentType = errResp.ContentType ?? "";
                        responseBytes = ReadStreamBytes(errResp.GetResponseStream());
                        errorMsg = wex.Message;
                        return true;
                    }
                    errorMsg = wex.Message;
                    return false;
                }
            }
            catch (Exception ex)
            {
                errorMsg = ex.Message;
                return false;
            }
        }

        private static byte[] ReadStreamBytes(Stream s)
        {
            if (s == null) return new byte[0];
            using (MemoryStream ms = new MemoryStream())
            {
                byte[] buf = new byte[16384];
                int n;
                while ((n = s.Read(buf, 0, buf.Length)) > 0)
                {
                    ms.Write(buf, 0, n);
                }
                return ms.ToArray();
            }
        }

        private static string TryExtractSnapshotBase64(string json)
        {
            if (string.IsNullOrEmpty(json)) return "";
            try
            {
                Dictionary<string, object> root = JsonUtil.AsDict(JsonUtil.DeserializeObj(json));
                if (root == null) return "";
                string[] keys = new string[] { "snapshot", "image", "pic", "img", "bg_img", "picture", "snap_pic", "data" };
                Dictionary<string, object> data = JsonUtil.GetDict(root, "data");
                if (data != null)
                {
                    foreach (string k in keys)
                    {
                        if (data.ContainsKey(k) && data[k] is string)
                        {
                            string s = ((string)data[k]).Trim();
                            if (s.Length > 100) return s;
                        }
                    }
                    Dictionary<string, object> chInfo = JsonUtil.GetDict(data, "channel_info");
                    if (chInfo != null)
                    {
                        foreach (KeyValuePair<string, object> kv in chInfo)
                        {
                            Dictionary<string, object> chObj = kv.Value as Dictionary<string, object>;
                            if (chObj == null) continue;
                            foreach (string k in keys)
                            {
                                if (chObj.ContainsKey(k) && chObj[k] is string)
                                {
                                    string s = ((string)chObj[k]).Trim();
                                    if (s.Length > 100) return s;
                                }
                            }
                        }
                    }
                }
                foreach (string k in keys)
                {
                    if (root.ContainsKey(k) && root[k] is string)
                    {
                        string s = ((string)root[k]).Trim();
                        if (s.Length > 100) return s;
                    }
                }
            }
            catch
            {
            }
            return "";
        }

        private bool SendSessionPost(string path, string jsonBody, int timeoutMs, out int code, out string respBody, out Dictionary<string, string> respHeaders, out string err, out bool isTimeout)
        {
            string c;
            string t;
            lock (_stateLock)
            {
                c = _cookie;
                t = _csrfToken;
            }
            Dictionary<string, string> hdrs = new Dictionary<string, string>();
            if (!string.IsNullOrEmpty(c)) hdrs["Cookie"] = c;
            if (!string.IsNullOrEmpty(t)) hdrs["X-csrftoken"] = t;
            return SendHttpPost(BaseUrl() + path, jsonBody, hdrs, timeoutMs, out code, out respBody, out respHeaders, out err, out isTimeout);
        }

        private static bool SendHttpPost(string url, string jsonBody, Dictionary<string, string> headers, int timeoutMs, out int statusCode, out string responseBody, out Dictionary<string, string> responseHeaders, out string errorMsg, out bool isTimeout)
        {
            statusCode = 0;
            responseBody = "";
            responseHeaders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            errorMsg = "";
            isTimeout = false;

            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "POST";
                req.ContentType = "application/json";
                req.Timeout = timeoutMs;
                req.ReadWriteTimeout = timeoutMs;
                req.KeepAlive = true;
                try { req.ServicePoint.ConnectionLimit = 32; } catch { }

                if (headers != null)
                {
                    foreach (KeyValuePair<string, string> kv in headers)
                    {
                        if (string.Equals(kv.Key, "Cookie", StringComparison.OrdinalIgnoreCase))
                        {
                            req.Headers["Cookie"] = kv.Value;
                        }
                        else if (!string.Equals(kv.Key, "Content-Type", StringComparison.OrdinalIgnoreCase))
                        {
                            req.Headers[kv.Key] = kv.Value;
                        }
                    }
                }

                byte[] payload = Encoding.UTF8.GetBytes(jsonBody ?? "{}");
                req.ContentLength = payload.Length;
                using (Stream s = req.GetRequestStream())
                {
                    s.Write(payload, 0, payload.Length);
                }

                try
                {
                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    {
                        statusCode = (int)resp.StatusCode;
                        CopyHeaders(resp.Headers, responseHeaders);
                        responseBody = ReadStreamUtf8(resp.GetResponseStream());
                        return true;
                    }
                }
                catch (WebException wex)
                {
                    if (wex.Status == WebExceptionStatus.Timeout)
                    {
                        isTimeout = true;
                    }
                    if (wex.Response != null)
                    {
                        HttpWebResponse errResp = (HttpWebResponse)wex.Response;
                        statusCode = (int)errResp.StatusCode;
                        CopyHeaders(errResp.Headers, responseHeaders);
                        responseBody = ReadStreamUtf8(errResp.GetResponseStream());
                        errorMsg = wex.Message;
                        return true;
                    }
                    errorMsg = wex.Message;
                    return false;
                }
            }
            catch (Exception ex)
            {
                errorMsg = ex.Message;
                return false;
            }
        }

        private static void CopyHeaders(WebHeaderCollection src, Dictionary<string, string> dst)
        {
            if (src == null) return;
            foreach (string key in src.AllKeys)
            {
                if (!string.IsNullOrEmpty(key))
                {
                    dst[key] = src[key];
                }
            }
        }

        private static string ReadStreamUtf8(Stream s)
        {
            if (s == null) return "";
            using (StreamReader sr = new StreamReader(s, Encoding.UTF8))
            {
                return sr.ReadToEnd();
            }
        }

        private static string GetHeaderCI(Dictionary<string, string> headers, string name)
        {
            if (headers == null) return "";
            string val;
            if (headers.TryGetValue(name, out val)) return val ?? "";
            foreach (KeyValuePair<string, string> kv in headers)
            {
                if (string.Equals(kv.Key, name, StringComparison.OrdinalIgnoreCase))
                {
                    return kv.Value ?? "";
                }
            }
            return "";
        }

        private static string BuildDigestHeader(string method, string uri, string wwwAuth, string user, string pass)
        {
            Dictionary<string, string> p = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            MatchCollection mc = Regex.Matches(wwwAuth, @"(\w+)=(?:""([^""]*)""|([^,\s]+))");
            foreach (Match m in mc)
            {
                string k = m.Groups[1].Value;
                string v = m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value;
                p[k] = v;
            }

            string realm = p.ContainsKey("realm") ? p["realm"] : "";
            string nonce = p.ContainsKey("nonce") ? p["nonce"] : "";
            string qopRaw = p.ContainsKey("qop") ? p["qop"] : "";
            string opaque = p.ContainsKey("opaque") ? p["opaque"] : "";
            string algo = p.ContainsKey("algorithm") ? p["algorithm"] : "MD5";

            bool useSha256 = algo.IndexOf("SHA-256", StringComparison.OrdinalIgnoreCase) >= 0;
            bool isSess = algo.IndexOf("-sess", StringComparison.OrdinalIgnoreCase) >= 0;
            string cnonce = Guid.NewGuid().ToString("N").Substring(0, 16);
            string nc = "00000001";

            string ha1 = HashHex(user + ":" + realm + ":" + pass, useSha256);
            if (isSess)
            {
                ha1 = HashHex(ha1 + ":" + nonce + ":" + cnonce, useSha256);
            }
            string ha2 = HashHex(method + ":" + uri, useSha256);

            bool hasAuthQop = qopRaw.IndexOf("auth", StringComparison.OrdinalIgnoreCase) >= 0;
            string digestResp;
            if (hasAuthQop)
            {
                digestResp = HashHex(ha1 + ":" + nonce + ":" + nc + ":" + cnonce + ":auth:" + ha2, useSha256);
            }
            else
            {
                digestResp = HashHex(ha1 + ":" + nonce + ":" + ha2, useSha256);
            }

            StringBuilder sb = new StringBuilder();
            sb.AppendFormat("Digest username=\"{0}\", realm=\"{1}\", nonce=\"{2}\", uri=\"{3}\", response=\"{4}\"",
                user, realm, nonce, uri, digestResp);
            if (hasAuthQop)
            {
                sb.AppendFormat(", qop=auth, nc={0}, cnonce=\"{1}\"", nc, cnonce);
            }
            if (!string.IsNullOrEmpty(opaque))
            {
                sb.AppendFormat(", opaque=\"{0}\"", opaque);
            }
            if (p.ContainsKey("algorithm"))
            {
                sb.AppendFormat(", algorithm={0}", algo);
            }
            return sb.ToString();
        }

        private static string HashHex(string input, bool sha256)
        {
            byte[] data = Encoding.UTF8.GetBytes(input);
            byte[] hash;
            if (sha256)
            {
                using (SHA256 s = SHA256.Create()) hash = s.ComputeHash(data);
            }
            else
            {
                using (MD5 m = MD5.Create()) hash = m.ComputeHash(data);
            }
            StringBuilder sb = new StringBuilder(hash.Length * 2);
            for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
            return sb.ToString();
        }

        public List<NormalizedEvent> IngestRawJsonManual(string rawJson)
        {
            return IngestRawJsonManual(rawJson, "");
        }

        public List<NormalizedEvent> IngestRawJsonManual(string rawJson, string sourceTag)
        {
            int r, s, l;
            bool hl;
            return IngestRawEventCheckJson(rawJson, true, sourceTag, out r, out s, out l, out hl);
        }

        public List<NormalizedEvent> IngestRawEventCheckJson(string rawJson, bool isManual, out int outReaderId, out int outSeq, out int outLap, out bool outHasLap)
        {
            return IngestRawEventCheckJson(rawJson, isManual, "live", out outReaderId, out outSeq, out outLap, out outHasLap);
        }

        public List<NormalizedEvent> IngestRawEventCheckJson(string rawJson, bool isManual, string sourceTag, out int outReaderId, out int outSeq, out int outLap, out bool outHasLap)
        {
            outReaderId = -1;
            outSeq = 0;
            outLap = 0;
            outHasLap = false;
            List<NormalizedEvent> added = new List<NormalizedEvent>();

            if (string.IsNullOrEmpty(rawJson)) return added;

            Dictionary<string, object> root;
            try
            {
                root = JsonUtil.AsDict(JsonUtil.DeserializeObj(rawJson));
            }
            catch (Exception ex)
            {
                AddDiag(isManual ? "INJECT" : "PARSE", "/API/Event/Check", 0, "error", "Ошибка разбора JSON: " + ex.Message, rawJson);
                return added;
            }
            if (root == null) return added;

            Dictionary<string, object> data = JsonUtil.GetDict(root, "data");
            if (data == null) data = root;

            if (data.ContainsKey("reader_id")) outReaderId = JsonUtil.GetInt(data, "reader_id", -1);
            if (data.ContainsKey("sequence")) outSeq = JsonUtil.GetInt(data, "sequence", 0);
            if (data.ContainsKey("lap_number"))
            {
                outLap = JsonUtil.GetInt(data, "lap_number", 0);
                outHasLap = true;
            }

            StandState stand = null;
            if (GetStandStateCallback != null)
            {
                try { stand = GetStandStateCallback(); }
                catch { stand = null; }
            }

            // 1. Parse ai_snap_picture (PlateInfo, FaceInfo, ObjInfo, etc.)
            Dictionary<string, object> snapRoot = JsonUtil.GetDict(data, "ai_snap_picture");
            if (snapRoot != null)
            {
                foreach (KeyValuePair<string, object> kv in snapRoot)
                {
                    IList list = JsonUtil.AsIList(kv.Value);
                    if (list == null) continue;
                    foreach (object itemObj in list)
                    {
                        Dictionary<string, object> snap = JsonUtil.AsDict(itemObj);
                        if (snap == null) continue;
                        StoredEvent se = ParseSnapEvent(kv.Key, snap, stand);
                        if (!string.IsNullOrEmpty(sourceTag)) se.Meta.SourceTag = sourceTag;
                        if (!isManual && !ShouldAcceptLiveDetector(se.Meta.Detector)) continue;
                        AddStoredEvent(se);
                        added.Add(se.Meta);
                    }
                }
            }

            // 2. Parse alarm_list
            IList alarmList = data.ContainsKey("alarm_list") ? JsonUtil.AsIList(data["alarm_list"]) : null;
            if (alarmList != null)
            {
                foreach (object alObj in alarmList)
                {
                    Dictionary<string, object> al = JsonUtil.AsDict(alObj);
                    if (al == null) continue;
                    string camTime = JsonUtil.GetString(al, "time", "");

                    IList sysAlarms = al.ContainsKey("system_alarm") ? JsonUtil.AsIList(al["system_alarm"]) : null;
                    if (sysAlarms != null)
                    {
                        foreach (object saObj in sysAlarms)
                        {
                            Dictionary<string, object> sa = JsonUtil.AsDict(saObj);
                            if (sa == null) continue;
                            StoredEvent se = CreateBaseEvent("SYSTEM", "Система", true, camTime, "SYS", sa, stand);
                            if (!string.IsNullOrEmpty(sourceTag)) se.Meta.SourceTag = sourceTag;
                            string dev = JsonUtil.GetString(sa, "device_name", "");
                            se.Meta.Summary = string.IsNullOrEmpty(dev) ? "Системное событие" : ("Система: " + dev);
                            AddStoredEvent(se);
                            added.Add(se.Meta);
                        }
                    }

                    IList chAlarms = al.ContainsKey("channel_alarm") ? JsonUtil.AsIList(al["channel_alarm"]) : null;
                    if (chAlarms != null)
                    {
                        foreach (object caObj in chAlarms)
                        {
                            Dictionary<string, object> ca = JsonUtil.AsDict(caObj);
                            if (ca == null) continue;
                            string ch = JsonUtil.GetString(ca, "channel", "CH1");

                            foreach (KeyValuePair<string, object> kv in ca)
                            {
                                if (kv.Key == "channel") continue;
                                ParseChannelAlarmEntry(kv.Key, kv.Value, camTime, ch, stand, sourceTag, isManual, added);
                            }
                        }
                    }
                }
            }

            if (!isManual && added.Count > 0)
            {
                int nonNoise = 0;
                foreach (NormalizedEvent ne in added)
                {
                    if (!ne.IsNoise) nonNoise++;
                }
                if (nonNoise > 0)
                {
                    AddDiag("POST", "/API/Event/Check", 200, "ok", string.Format("Получено событий: {0} (полезных: {1})", added.Count, nonNoise), "");
                }
            }

            if (isManual && added.Count > 0)
            {
                lock (_stateLock)
                {
                    lock (_eventsLock) { _status.EventCount = _events.Count; }
                }
                NotifyStatus();
            }

            return added;
        }

        private StoredEvent ParseSnapEvent(string groupKey, Dictionary<string, object> snap, StandState stand)
        {
            string det = "AI_SNAP";
            string detLabel = groupKey;
            if (groupKey.IndexOf("Plate", StringComparison.OrdinalIgnoreCase) >= 0) { det = "LPR"; detLabel = "LPR (Номера)"; }
            else if (groupKey.IndexOf("Face", StringComparison.OrdinalIgnoreCase) >= 0) { det = "FD"; detLabel = "FD (Лица)"; }
            else if (groupKey.IndexOf("Fire", StringComparison.OrdinalIgnoreCase) >= 0 || groupKey.IndexOf("Flame", StringComparison.OrdinalIgnoreCase) >= 0 || groupKey.IndexOf("Smoke", StringComparison.OrdinalIgnoreCase) >= 0)
            { det = "FIRE"; detLabel = "Fire/Smoke (Пожар и дым)"; }
            else if (groupKey.IndexOf("Fall", StringComparison.OrdinalIgnoreCase) >= 0) { det = "FALL"; detLabel = "Fall (Падение)"; }
            else if (groupKey.IndexOf("Crowd", StringComparison.OrdinalIgnoreCase) >= 0) { det = "CD"; detLabel = "CD (Толпа)"; }
            else if (groupKey.IndexOf("Human", StringComparison.OrdinalIgnoreCase) >= 0 || groupKey.IndexOf("Vehicle", StringComparison.OrdinalIgnoreCase) >= 0 || groupKey.IndexOf("Obj", StringComparison.OrdinalIgnoreCase) >= 0)
            { det = "PD_VD"; detLabel = "PD&VD (Объекты)"; }

            string ch = JsonUtil.GetString(snap, "StrChn", "");
            if (string.IsNullOrEmpty(ch))
            {
                int chNum = JsonUtil.GetInt(snap, "Chn", 0);
                ch = "CH" + (chNum + 1);
            }

            string camTime = FormatUnixOrRawTime(snap);
            StoredEvent se = CreateBaseEvent(det, detLabel, false, camTime, ch, snap, stand);
            se.Meta.SourceKey = groupKey;

            string snapId = JsonUtil.GetString(snap, "SnapId", "");
            string carColor = JsonUtil.GetString(snap, "CarColor", "");
            string carType = JsonUtil.GetString(snap, "CarType", "");
            string carBrand = JsonUtil.GetString(snap, "CarBrand", "");
            string plateColor = JsonUtil.GetString(snap, "PlateColor", "");
            string sex = JsonUtil.GetString(snap, "Sex", "");
            string age = JsonUtil.GetString(snap, "Age", "");
            string mask = JsonUtil.GetString(snap, "Mask", "");
            string glass = JsonUtil.GetString(snap, "Glasses", "");

            AddAttrIfVal(se.Meta.Attributes, "SnapId", snapId);
            AddAttrIfVal(se.Meta.Attributes, "CarColor", carColor);
            AddAttrIfVal(se.Meta.Attributes, "CarType", carType);
            AddAttrIfVal(se.Meta.Attributes, "CarBrand", carBrand);
            AddAttrIfVal(se.Meta.Attributes, "PlateColor", plateColor == "-1" ? "" : plateColor);
            AddAttrIfVal(se.Meta.Attributes, "Sex", sex == "-1" ? "" : sex);
            AddAttrIfVal(se.Meta.Attributes, "Age", age == "-1" ? "" : age);
            AddAttrIfVal(se.Meta.Attributes, "Mask", mask == "-1" ? "" : mask);
            AddAttrIfVal(se.Meta.Attributes, "Glasses", glass == "-1" ? "" : glass);

            // Copy extra scalar attributes
            foreach (KeyValuePair<string, object> kv in snap)
            {
                if (kv.Key == "BgImg" || kv.Key == "PlateImg" || kv.Key == "FaceImg" || kv.Key == "ObjImg" || kv.Key == "FireImg" || kv.Key == "SmokeImg" || kv.Key == "ImageAllInfo") continue;
                if (kv.Value != null && !(kv.Value is IDictionary) && !(kv.Value is IList))
                {
                    if (!se.Meta.Attributes.ContainsKey(kv.Key))
                    {
                        string v = Convert.ToString(kv.Value);
                        if (!string.IsNullOrEmpty(v)) se.Meta.Attributes[kv.Key] = v;
                    }
                }
            }

            List<string> sumParts = new List<string>();
            if (!string.IsNullOrEmpty(snapId)) sumParts.Add(snapId);
            if (!string.IsNullOrEmpty(carColor)) sumParts.Add("Цвет: " + carColor);
            if (!string.IsNullOrEmpty(carType)) sumParts.Add("Тип: " + carType);
            if (!string.IsNullOrEmpty(carBrand)) sumParts.Add("Марка: " + carBrand);
            if (sumParts.Count == 0)
            {
                if (!string.IsNullOrEmpty(sex) && sex != "-1" && sex != "0") sumParts.Add("Пол: " + sex);
                if (!string.IsNullOrEmpty(age) && age != "-1" && age != "0") sumParts.Add("Возраст: " + age);
            }
            se.Meta.Summary = sumParts.Count > 0 ? string.Join(" | ", sumParts.ToArray()) : (detLabel + " снапшот");

            // Decode images & validate BBox
            se.Meta.DeclaredWidth = JsonUtil.GetInt(snap, "BgImgWidth", 0);
            se.Meta.DeclaredHeight = JsonUtil.GetInt(snap, "BgImgHeight", 0);

            string rawBg = JsonUtil.GetString(snap, "BgImg", "");
            string rawCrop = JsonUtil.GetString(snap, "PlateImg", "");
            if (string.IsNullOrEmpty(rawCrop)) rawCrop = JsonUtil.GetString(snap, "FaceImg", "");
            if (string.IsNullOrEmpty(rawCrop)) rawCrop = JsonUtil.GetString(snap, "ObjImg", "");
            if (string.IsNullOrEmpty(rawCrop)) rawCrop = JsonUtil.GetString(snap, "FireImg", "");
            if (string.IsNullOrEmpty(rawCrop)) rawCrop = JsonUtil.GetString(snap, "SmokeImg", "");

            if (!string.IsNullOrEmpty(rawBg))
            {
                byte[] bgBytes = DecodeSanitizedBase64Image(rawBg);
                if (bgBytes != null && bgBytes.Length > 0)
                {
                    se.BgImgBase64 = Convert.ToBase64String(bgBytes);
                    se.Meta.HasSnapshot = true;
                    int aw, ah;
                    if (TryGetImageDimensions(bgBytes, out aw, out ah))
                    {
                        se.Meta.ActualWidth = aw;
                        se.Meta.ActualHeight = ah;
                    }
                }
            }

            if (!string.IsNullOrEmpty(rawCrop))
            {
                byte[] cropBytes = DecodeSanitizedBase64Image(rawCrop);
                if (cropBytes != null && cropBytes.Length > 0)
                {
                    se.CropImgBase64 = Convert.ToBase64String(cropBytes);
                    se.Meta.HasCrop = true;
                    int cw, chImg;
                    if (TryGetImageDimensions(cropBytes, out cw, out chImg))
                    {
                        se.Meta.CropWidth = cw;
                        se.Meta.CropHeight = chImg;
                    }
                }
            }

            se.Meta.BBox = ParseBBox(snap, se.Meta.DeclaredWidth, se.Meta.DeclaredHeight, se.Meta.ActualWidth, se.Meta.ActualHeight);
            return se;
        }

        private void ParseChannelAlarmEntry(string key, object val, string camTime, string ch, StandState stand, string sourceTag, bool isManual, List<NormalizedEvent> added)
        {
            if (key == "record_flag")
            {
                StoredEvent se = CreateBaseEvent("RECORD", "Запись", true, camTime, ch, val, stand);
                se.Meta.SourceKey = key;
                if (!string.IsNullOrEmpty(sourceTag)) se.Meta.SourceTag = sourceTag;
                Dictionary<string, object> d = JsonUtil.AsDict(val);
                se.Meta.Summary = "record_flag: " + (d != null ? JsonUtil.GetString(d, "r", "") : "");
                AddStoredEvent(se);
                added.Add(se.Meta);
                return;
            }

            if (key == "motion_smart_alarm" || key == "motion_alarm")
            {
                StoredEvent se = CreateBaseEvent("MOTION", "Движение", false, camTime, ch, val, stand);
                se.Meta.SourceKey = key;
                if (!string.IsNullOrEmpty(sourceTag)) se.Meta.SourceTag = sourceTag;
                se.Meta.Summary = "Детектор движения (" + key + ")";
                if (isManual || ShouldAcceptLiveDetector(se.Meta.Detector)) { AddStoredEvent(se); added.Add(se.Meta); }
                return;
            }

            if (key == "sound_alarm")
            {
                StoredEvent se = CreateBaseEvent("SOUND", "Звук", false, camTime, ch, val, stand);
                se.Meta.SourceKey = key;
                if (!string.IsNullOrEmpty(sourceTag)) se.Meta.SourceTag = sourceTag;
                se.Meta.Summary = "Детектор звука";
                if (isManual || ShouldAcceptLiveDetector(se.Meta.Detector)) { AddStoredEvent(se); added.Add(se.Meta); }
                return;
            }

            if (key == "io_alarm" || key == "alarm_in" || key == "alarm_out")
            {
                StoredEvent se = CreateBaseEvent("ALARM_IO", "Тревога I/O", false, camTime, ch, val, stand);
                se.Meta.SourceKey = key;
                if (!string.IsNullOrEmpty(sourceTag)) se.Meta.SourceTag = sourceTag;
                se.Meta.Summary = "Тревожный вход/выход (" + key + ")";
                if (isManual || ShouldAcceptLiveDetector(se.Meta.Detector)) { AddStoredEvent(se); added.Add(se.Meta); }
                return;
            }

            if (key == "fire_alarm" || key == "flame_alarm" || key == "smoke_alarm" || key == "fire_smoke_alarm")
            {
                StoredEvent se = CreateBaseEvent("FIRE", "Fire/Smoke", false, camTime, ch, val, stand);
                se.Meta.SourceKey = key;
                if (!string.IsNullOrEmpty(sourceTag)) se.Meta.SourceTag = sourceTag;
                Dictionary<string, object> d = JsonUtil.AsDict(val);
                if (d != null)
                {
                    if (d.ContainsKey("alarm_val") && d["alarm_val"] != null)
                    {
                        se.Meta.AlarmVal = Convert.ToString(d["alarm_val"]);
                    }
                    if (d.ContainsKey("rule") && d["rule"] != null)
                    {
                        IList rList = JsonUtil.AsIList(d["rule"]);
                        if (rList != null)
                        {
                            foreach (object rObj in rList)
                            {
                                if (rObj != null)
                                {
                                    string rv = Convert.ToString(rObj).Trim();
                                    if (!string.IsNullOrEmpty(rv)) se.Meta.Rules.Add(rv);
                                }
                            }
                        }
                        else
                        {
                            string rv = Convert.ToString(d["rule"]).Trim();
                            if (!string.IsNullOrEmpty(rv)) se.Meta.Rules.Add(rv);
                        }
                    }
                }
                se.Meta.Summary = "Пожар / дым (" + key + ")";
                if (isManual || ShouldAcceptLiveDetector(se.Meta.Detector)) { AddStoredEvent(se); added.Add(se.Meta); }
                return;
            }

            if (key == "fall_alarm")
            {
                StoredEvent se = CreateBaseEvent("FALL", "Fall (Падение)", false, camTime, ch, val, stand);
                se.Meta.SourceKey = key;
                if (!string.IsNullOrEmpty(sourceTag)) se.Meta.SourceTag = sourceTag;
                se.Meta.Summary = "Детектор падения (" + key + ")";
                if (isManual || ShouldAcceptLiveDetector(se.Meta.Detector)) { AddStoredEvent(se); added.Add(se.Meta); }
                return;
            }

            if (key == "occlusion_alarm" || key == "od_alarm" || key == "tamper_alarm" || key == "vt_alarm" || key == "video_loss")
            {
                StoredEvent se = CreateBaseEvent("OD", "OD (Саботаж)", false, camTime, ch, val, stand);
                se.Meta.SourceKey = key;
                if (!string.IsNullOrEmpty(sourceTag)) se.Meta.SourceTag = sourceTag;
                se.Meta.Summary = "Саботаж / видео (" + key + ")";
                if (isManual || ShouldAcceptLiveDetector(se.Meta.Detector)) { AddStoredEvent(se); added.Add(se.Meta); }
                return;
            }

            if (key.StartsWith("hdd", StringComparison.OrdinalIgnoreCase) || key == "no_hdd" || key == "disk_alarm")
            {
                StoredEvent se = CreateBaseEvent("HDD", "Диск (HDD)", true, camTime, ch, val, stand);
                se.Meta.SourceKey = key;
                if (!string.IsNullOrEmpty(sourceTag)) se.Meta.SourceTag = sourceTag;
                se.Meta.Summary = "Диск: " + key;
                AddStoredEvent(se);
                added.Add(se.Meta);
                return;
            }

            if (key == "int_alarm" || key == "int_alarm_ex")
            {
                IList arr = JsonUtil.AsIList(val);
                if (arr != null)
                {
                    foreach (object item in arr)
                    {
                        Dictionary<string, object> d = JsonUtil.AsDict(item);
                        if (d != null)
                        {
                            StoredEvent se = ParseIntAlarmObject(d, key, camTime, ch, stand);
                            if (!string.IsNullOrEmpty(sourceTag)) se.Meta.SourceTag = sourceTag;
                            if (!isManual && !ShouldAcceptLiveDetector(se.Meta.Detector)) continue;
                            AddStoredEvent(se);
                            added.Add(se.Meta);
                        }
                    }
                }
                else
                {
                    Dictionary<string, object> d = JsonUtil.AsDict(val);
                    if (d != null)
                    {
                        StoredEvent se = ParseIntAlarmObject(d, key, camTime, ch, stand);
                        if (!string.IsNullOrEmpty(sourceTag)) se.Meta.SourceTag = sourceTag;
                        if (!isManual && !ShouldAcceptLiveDetector(se.Meta.Detector)) return;
                        AddStoredEvent(se);
                        added.Add(se.Meta);
                    }
                }
                return;
            }

            // Unknown channel alarm -> keep visible
            StoredEvent other = CreateBaseEvent("OTHER", key, false, camTime, ch, val, stand);
            other.Meta.SourceKey = key;
            if (!string.IsNullOrEmpty(sourceTag)) other.Meta.SourceTag = sourceTag;
            other.Meta.Summary = "Событие канала: " + key;
            if (isManual || ShouldAcceptLiveDetector(other.Meta.Detector)) { AddStoredEvent(other); added.Add(other.Meta); }
        }

        private StoredEvent ParseIntAlarmObject(Dictionary<string, object> d, string sourceKey, string camTime, string ch, StandState stand)
        {
            string sub = JsonUtil.GetString(d, "int_subtype", "");
            string det;
            string detLabel;
            MapIntSubtype(sub, out det, out detLabel);

            StoredEvent se = CreateBaseEvent(det, detLabel, false, camTime, ch, d, stand);
            se.Meta.SourceKey = sourceKey ?? "int_alarm";
            se.Meta.RawSubtype = sub ?? "";

            if (d.ContainsKey("alarm_val") && d["alarm_val"] != null)
            {
                se.Meta.AlarmVal = Convert.ToString(d["alarm_val"]);
            }

            if (d.ContainsKey("rule") && d["rule"] != null)
            {
                IList rList = JsonUtil.AsIList(d["rule"]);
                if (rList != null)
                {
                    foreach (object rObj in rList)
                    {
                        if (rObj != null)
                        {
                            string rv = Convert.ToString(rObj).Trim();
                            if (!string.IsNullOrEmpty(rv)) se.Meta.Rules.Add(rv);
                        }
                    }
                }
                else
                {
                    string rv = Convert.ToString(d["rule"]).Trim();
                    if (!string.IsNullOrEmpty(rv)) se.Meta.Rules.Add(rv);
                }
            }

            foreach (KeyValuePair<string, object> kv in d)
            {
                if (kv.Value != null && !(kv.Value is IDictionary) && !(kv.Value is IList))
                {
                    se.Meta.Attributes[kv.Key] = Convert.ToString(kv.Value);
                }
            }

            StringBuilder sb = new StringBuilder();
            sb.Append(detLabel);
            if (!string.IsNullOrEmpty(sub)) sb.AppendFormat(" [{0}]", sub);
            if (se.Meta.Rules.Count > 0) sb.AppendFormat(" | Rule: {0}", string.Join(",", se.Meta.Rules.ToArray()));
            if (!string.IsNullOrEmpty(se.Meta.AlarmVal))
            {
                string valWord = string.Equals(se.Meta.AlarmVal, "True", StringComparison.OrdinalIgnoreCase) ? "Тревога"
                    : string.Equals(se.Meta.AlarmVal, "False", StringComparison.OrdinalIgnoreCase) ? "Сброс"
                    : se.Meta.AlarmVal;
                sb.AppendFormat(" | {0}", valWord);
            }
            se.Meta.Summary = sb.ToString();
            return se;
        }

        private static void MapIntSubtype(string sub, out string det, out string detLabel)
        {
            string s = (sub ?? "").ToLowerInvariant();
            if (s == "lpd" || s == "lpr" || s == "license_plate" || s == "lpr_detection" || s == "anpr") { det = "LPR"; detLabel = "LPR (Номера)"; }
            else if (s == "fd" || s == "face" || s == "face_detection") { det = "FD"; detLabel = "FD (Лица)"; }
            else if (s == "pvd" || s == "pd" || s == "vd" || s == "pd_vd" || s == "pdvd" || s == "pd&vd" || s == "human_vehicle" || s == "human_vehicle_detection" || s == "human_and_vehicle" || s == "pedestrian_vehicle" || s == "pedestrian_vehicle_detection" || s == "people_vehicle_detection" || s == "multitarget" || s == "multi_type" || s == "multi_type_detection") { det = "PD_VD"; detLabel = "PD&VD"; }
            else if (s == "lcd" || s == "line_crossing" || s == "line_crossing_detection") { det = "LCD"; detLabel = "LCD (Линия)"; }
            else if (s == "pid" || s == "perimeter" || s == "perimeter_intrusion" || s == "perimeter_intrusion_detection") { det = "PID"; detLabel = "PID (Периметр)"; }
            else if (s == "intrusion" || s == "intrusion_detection" || s == "pea") { det = "INTRUSION"; detLabel = "Intrusion (Вторжение)"; }
            else if (s == "region_entrance" || s == "enter_region" || s == "entrance" || s == "region_entrance_detection") { det = "ENTER_REGION"; detLabel = "Enter Region"; }
            else if (s == "region_exiting" || s == "exit_region" || s == "exiting" || s == "region_exiting_detection") { det = "EXIT_REGION"; detLabel = "Exit Region"; }
            else if (s == "cc" || s == "cross_count" || s == "cross_counting" || s == "cross_counting_detection") { det = "CC"; detLabel = "CC (Подсчёт)"; }
            else if (s == "qd" || s == "queue" || s == "queue_detection" || s == "queue_length" || s == "queue_length_detection" || s == "ql") { det = "QD"; detLabel = "QD (Очередь)"; }
            else if (s == "cd" || s == "crowd" || s == "crowd_density" || s == "crowd_density_detection") { det = "CD"; detLabel = "CD (Толпа)"; }
            else if (s == "sod" || s == "stationary_object" || s == "stationary_object_detection" || s == "object_detection" || s == "legacy" || s == "abandoned" || s == "removed") { det = "SOD"; detLabel = "SOD (Предметы)"; }
            else if (s == "rsd" || s == "rare_sound" || s == "rare_sound_detection") { det = "RSD"; detLabel = "RSD (Редкие звуки)"; }
            else if (s == "fire" || s == "smoke" || s == "fire_smoke" || s == "flame" || s == "flame_detection" || s == "fire_detection" || s == "smoke_detection" || s == "fire_alarm" || s == "flame_alarm" || s == "smoke_alarm") { det = "FIRE"; detLabel = "Fire/Smoke"; }
            else if (s == "fall" || s == "fall_detection" || s == "falling") { det = "FALL"; detLabel = "Fall (Падение)"; }
            else if (s == "od" || s == "vt" || s == "occlusion" || s == "occlusion_detection" || s == "video_tampering" || s == "tamper") { det = "OD"; detLabel = "OD (Саботаж)"; }
            else if (s == "heatmap" || s == "hm" || s == "heat_map") { det = "HEATMAP"; detLabel = "HeatMap"; }
            else { det = string.IsNullOrEmpty(s) ? "OTHER" : s.ToUpperInvariant(); detLabel = string.IsNullOrEmpty(sub) ? "Аналитика" : sub; }
        }

        private StoredEvent CreateBaseEvent(string det, string detLabel, bool isNoise, string camTime, string ch, object rawObj, StandState stand)
        {
            StoredEvent se = new StoredEvent();
            DateTime now = DateTime.Now;
            se.Meta.Id = string.Format("ev_{0}_{1}", now.ToString("HHmmssfff"), Interlocked.Increment(ref _nextSeqNum));
            se.Meta.ReceivedAt = now.ToString("HH:mm:ss.fff");
            se.Meta.ReceivedIso = now.ToString("o");
            se.Meta.CameraTime = camTime;
            se.Meta.Channel = string.IsNullOrEmpty(ch) ? "CH1" : ch;
            se.Meta.Detector = det;
            se.Meta.DetectorLabel = detLabel;
            se.Meta.IsNoise = isNoise;

            if (stand != null && stand.Mode == "show" && stand.CurrentItem != null)
            {
                se.Meta.LinkedMediaId = stand.CurrentItem.Id;
                se.Meta.LinkedMediaName = stand.CurrentItem.FileName;
                se.Meta.LinkedExpected = stand.CurrentItem.ExpectedLabel;
                se.Meta.LinkedExpectedType = stand.CurrentItem.ExpectedType;
                se.Meta.RunId = stand.RunId ?? "";
            }

            try
            {
                string raw = JsonUtil.Serialize(StripHugeFieldsForRaw(rawObj));
                se.RawJson = JsonUtil.PrettyPrint(raw);
            }
            catch
            {
                se.RawJson = "{}";
            }
            return se;
        }

        private static object StripHugeFieldsForRaw(object obj)
        {
            Dictionary<string, object> d = obj as Dictionary<string, object>;
            if (d == null) return obj;
            Dictionary<string, object> copy = new Dictionary<string, object>();
            foreach (KeyValuePair<string, object> kv in d)
            {
                if (kv.Key == "BgImg" || kv.Key == "PlateImg" || kv.Key == "FaceImg" || kv.Key == "ObjImg" || kv.Key == "FireImg" || kv.Key == "SmokeImg")
                {
                    string valStr = kv.Value == null ? "" : Convert.ToString(kv.Value);
                    copy[kv.Key] = string.IsNullOrEmpty(valStr) ? "" : string.Format("<base64 {0} chars>", valStr.Length);
                }
                else
                {
                    copy[kv.Key] = kv.Value;
                }
            }
            return copy;
        }

        private static void AddAttrIfVal(Dictionary<string, string> attrs, string key, string val)
        {
            if (!string.IsNullOrEmpty(val)) attrs[key] = val;
        }

        private static string FormatUnixOrRawTime(Dictionary<string, object> snap)
        {
            if (snap.ContainsKey("StartTime") && snap["StartTime"] != null)
            {
                long ts;
                if (long.TryParse(Convert.ToString(snap["StartTime"]), out ts) && ts > 1000000000)
                {
                    DateTime epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
                    return epoch.AddSeconds(ts).ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
                }
                return Convert.ToString(snap["StartTime"]);
            }
            return "";
        }

        private static byte[] DecodeSanitizedBase64Image(string b64)
        {
            if (string.IsNullOrEmpty(b64)) return null;
            string s = b64.Trim();
            int comma = s.IndexOf(',');
            if (s.StartsWith("data:", StringComparison.OrdinalIgnoreCase) && comma > 0)
            {
                s = s.Substring(comma + 1);
            }
            s = Regex.Replace(s, @"\s+", "");
            // Fix padding if needed
            int mod = s.Length % 4;
            if (mod == 1)
            {
                // Trailing 1 char junk (seen in some Raysharp payloads)
                s = s.Substring(0, s.Length - 1);
            }
            else if (mod == 2) s += "==";
            else if (mod == 3) s += "=";

            byte[] raw;
            try
            {
                raw = Convert.FromBase64String(s);
            }
            catch
            {
                // Fallback: trim chars from end up to 8 chars if corrupt tail
                for (int trim = 1; trim <= 8 && s.Length > 16; trim++)
                {
                    string sub = s.Substring(0, s.Length - trim);
                    int m2 = sub.Length % 4;
                    if (m2 == 2) sub += "==";
                    else if (m2 == 3) sub += "=";
                    else if (m2 == 1) continue;
                    try { raw = Convert.FromBase64String(sub); goto decoded; }
                    catch { }
                }
                return null;
            }

        decoded:
            // Trim trailing garbage after JPEG EOI (FF D9) if SOI is FF D8
            if (raw.Length > 4 && raw[0] == 0xFF && raw[1] == 0xD8)
            {
                for (int i = raw.Length - 2; i >= 2; i--)
                {
                    if (raw[i] == 0xFF && raw[i + 1] == 0xD9)
                    {
                        if (i + 2 < raw.Length)
                        {
                            byte[] trimmed = new byte[i + 2];
                            Buffer.BlockCopy(raw, 0, trimmed, 0, i + 2);
                            return trimmed;
                        }
                        break;
                    }
                }
            }
            return raw;
        }

        private static bool TryGetImageDimensions(byte[] imgBytes, out int w, out int h)
        {
            w = 0; h = 0;
            try
            {
                using (MemoryStream ms = new MemoryStream(imgBytes))
                using (Image img = Image.FromStream(ms, false, false))
                {
                    w = img.Width;
                    h = img.Height;
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        private static BBoxInfo ParseBBox(Dictionary<string, object> snap, int decW, int decH, int actW, int actH)
        {
            BBoxInfo box = new BBoxInfo();
            int refW = actW > 0 ? actW : decW;
            int refH = actH > 0 ? actH : decH;
            box.ResolutionMatch = (decW > 0 && decH > 0 && actW > 0 && actH > 0) ? (decW == actW && decH == actH) : true;

            string tlRaw = JsonUtil.GetString(snap, "PicCoordinateTopLeft", "");
            string brRaw = JsonUtil.GetString(snap, "PicCoordinateBottomRight", "");
            box.HasTopLeftField = snap.ContainsKey("PicCoordinateTopLeft");
            box.HasBottomRightField = snap.ContainsKey("PicCoordinateBottomRight");
            box.RawTopLeft = tlRaw;
            box.RawBottomRight = brRaw;

            int x1, y1, x2, y2;
            bool okTl = TryParsePointTuple(tlRaw, out x1, out y1);
            bool okBr = TryParsePointTuple(brRaw, out x2, out y2);
            if (okTl && okBr)
            {
                if (x1 == 0 && y1 == 0 && x2 == 0 && y2 == 0)
                {
                    box.HasBox = false;
                    box.HasEmptyCoords = true;
                    box.Format = "EmptyCoords";
                    return box;
                }
                box.HasBox = true;
                box.Format = "TopLeft+BottomRight";
                box.X1 = Math.Min(x1, x2);
                box.Y1 = Math.Min(y1, y2);
                box.X2 = Math.Max(x1, x2);
                box.Y2 = Math.Max(y1, y2);
                box.Width = box.X2 - box.X1;
                box.Height = box.Y2 - box.Y1;
                box.InBounds = CheckBounds(box.X1, box.Y1, box.X2, box.Y2, refW, refH);
                return box;
            }
            if (box.HasTopLeftField || box.HasBottomRightField)
            {
                box.HasEmptyCoords = true;
                box.Format = "EmptyCoords";
                return box;
            }

            // Try rect / FaceRect / PlateRect
            foreach (string rectKey in new string[] { "rect", "Rect", "FaceRect", "PlateRect", "ObjRect" })
            {
                Dictionary<string, object> rd = JsonUtil.GetDict(snap, rectKey);
                if (rd != null)
                {
                    int rx = rd.ContainsKey("left") ? JsonUtil.GetInt(rd, "left", 0) : JsonUtil.GetInt(rd, "x", 0);
                    int ry = rd.ContainsKey("top") ? JsonUtil.GetInt(rd, "top", 0) : JsonUtil.GetInt(rd, "y", 0);
                    int rw = rd.ContainsKey("width") ? JsonUtil.GetInt(rd, "width", 0) : JsonUtil.GetInt(rd, "w", 0);
                    int rh = rd.ContainsKey("height") ? JsonUtil.GetInt(rd, "height", 0) : JsonUtil.GetInt(rd, "h", 0);
                    if (rw > 0 && rh > 0)
                    {
                        box.HasBox = true;
                        box.Format = "Rect";
                        box.X1 = rx; box.Y1 = ry;
                        box.X2 = rx + rw; box.Y2 = ry + rh;
                        box.Width = rw; box.Height = rh;
                        box.InBounds = CheckBounds(box.X1, box.Y1, box.X2, box.Y2, refW, refH);
                        return box;
                    }
                }
            }

            // Fallback single point PicCoordinate
            string singleRaw = JsonUtil.GetString(snap, "PicCoordinate", "");
            if (TryParsePointTuple(singleRaw, out x1, out y1))
            {
                box.HasBox = true;
                box.Format = "SinglePoint";
                box.RawTopLeft = singleRaw;
                box.X1 = x1; box.Y1 = y1;
                box.X2 = x1; box.Y2 = y1;
                box.InBounds = CheckBounds(x1, y1, x1, y1, refW, refH);
            }

            return box;
        }

        private static bool CheckBounds(int x1, int y1, int x2, int y2, int w, int h)
        {
            if (w <= 0 || h <= 0) return true;
            return x1 >= 0 && y1 >= 0 && x2 <= w && y2 <= h;
        }

        private static bool TryParsePointTuple(string raw, out int x, out int y)
        {
            x = 0; y = 0;
            if (string.IsNullOrEmpty(raw)) return false;
            Match m = Regex.Match(raw, @"(-?\d+)\s*,\s*(-?\d+)");
            if (!m.Success) return false;
            return int.TryParse(m.Groups[1].Value, out x) && int.TryParse(m.Groups[2].Value, out y);
        }

        private void AddStoredEvent(StoredEvent se)
        {
            lock (_eventsLock)
            {
                _events.Add(se);
                while (_events.Count > MaxEvents)
                {
                    _events.RemoveAt(0);
                }

                // Prune older snapshots in memory beyond MaxSnapshotsInMemory
                int snapCount = 0;
                for (int i = _events.Count - 1; i >= 0; i--)
                {
                    if (!string.IsNullOrEmpty(_events[i].BgImgBase64) || !string.IsNullOrEmpty(_events[i].CropImgBase64))
                    {
                        snapCount++;
                        if (snapCount > MaxSnapshotsInMemory)
                        {
                            _events[i].BgImgBase64 = "";
                            _events[i].CropImgBase64 = "";
                        }
                    }
                }
            }

            Action<NormalizedEvent> cb = OnNewEvent;
            if (cb != null)
            {
                try { cb(se.Meta); }
                catch { }
            }
        }

        public void ClearEvents()
        {
            ClearEvents("all");
        }

        public void ClearEvents(string scope)
        {
            string s = (scope ?? "all").Trim().ToLowerInvariant();
            int remaining;
            lock (_eventsLock)
            {
                if (s == "lpr")
                {
                    _events.RemoveAll(delegate(StoredEvent e) { return e.Meta.Detector == "LPR"; });
                }
                else if (s == "rules")
                {
                    HashSet<string> ruleDets = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                    { "PID", "LCD", "SOD", "INTRUSION", "ENTER_REGION", "EXIT_REGION", "PD_VD" };
                    _events.RemoveAll(delegate(StoredEvent e) { return ruleDets.Contains(e.Meta.Detector); });
                }
                else
                {
                    _events.Clear();
                }
                remaining = _events.Count;
            }
            lock (_stateLock)
            {
                _status.EventCount = remaining;
            }
            NotifyStatus();
        }

        public List<NormalizedEvent> GetEvents(bool hideNoise)
        {
            lock (_eventsLock)
            {
                List<NormalizedEvent> list = new List<NormalizedEvent>();
                for (int i = _events.Count - 1; i >= 0; i--)
                {
                    if (hideNoise && _events[i].Meta.IsNoise) continue;
                    list.Add(_events[i].Meta);
                }
                return list;
            }
        }

        public StoredEvent GetEventById(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            lock (_eventsLock)
            {
                for (int i = _events.Count - 1; i >= 0; i--)
                {
                    if (_events[i].Meta.Id == id) return _events[i];
                }
                return null;
            }
        }

        public string SaveProof(string eventId, string proofsRootDir)
        {
            StoredEvent se = GetEventById(eventId);
            if (se == null) return null;

            if (!Directory.Exists(proofsRootDir))
            {
                Directory.CreateDirectory(proofsRootDir);
            }

            string tag = se.Meta.Detector;
            if (se.Meta.Attributes.ContainsKey("SnapId") && !string.IsNullOrEmpty(se.Meta.Attributes["SnapId"]))
            {
                tag += "_" + se.Meta.Attributes["SnapId"];
            }
            else if (se.Meta.Rules.Count > 0)
            {
                tag += "_rule" + string.Join("-", se.Meta.Rules.ToArray());
            }
            tag = Regex.Replace(tag, @"[^\w\-]+", "_");

            string folderName = string.Format("{0}_{1}", DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss"), tag);
            string outDir = Path.Combine(proofsRootDir, folderName);
            Directory.CreateDirectory(outDir);

            File.WriteAllText(Path.Combine(outDir, "event_raw.json"), se.RawJson ?? "{}", new UTF8Encoding(false));

            StringBuilder sum = new StringBuilder();
            sum.AppendLine("Detector: " + se.Meta.DetectorLabel);
            sum.AppendLine("Channel: " + se.Meta.Channel);
            sum.AppendLine("CameraTime: " + se.Meta.CameraTime);
            sum.AppendLine("ReceivedAt: " + se.Meta.ReceivedAt);
            sum.AppendLine("Summary: " + se.Meta.Summary);
            if (se.Meta.Rules.Count > 0) sum.AppendLine("Rules: " + string.Join(", ", se.Meta.Rules.ToArray()));
            if (se.Meta.DeclaredWidth > 0) sum.AppendLine(string.Format("DeclaredResolution: {0}x{1}", se.Meta.DeclaredWidth, se.Meta.DeclaredHeight));
            if (se.Meta.ActualWidth > 0) sum.AppendLine(string.Format("ActualResolution: {0}x{1}", se.Meta.ActualWidth, se.Meta.ActualHeight));
            if (se.Meta.BBox != null && se.Meta.BBox.HasBox)
            {
                sum.AppendLine(string.Format("BBox ({0}): TopLeft=({1},{2}) BottomRight=({3},{4}) InBounds={5} ResMatch={6}",
                    se.Meta.BBox.Format, se.Meta.BBox.X1, se.Meta.BBox.Y1, se.Meta.BBox.X2, se.Meta.BBox.Y2,
                    se.Meta.BBox.InBounds, se.Meta.BBox.ResolutionMatch));
            }
            if (se.Meta.Attributes.Count > 0)
            {
                sum.AppendLine("Attributes:");
                foreach (KeyValuePair<string, string> kv in se.Meta.Attributes)
                {
                    sum.AppendLine("  " + kv.Key + ": " + kv.Value);
                }
            }
            File.WriteAllText(Path.Combine(outDir, "summary.txt"), sum.ToString(), new UTF8Encoding(false));

            if (!string.IsNullOrEmpty(se.BgImgBase64))
            {
                byte[] bgBytes = Convert.FromBase64String(se.BgImgBase64);
                File.WriteAllBytes(Path.Combine(outDir, "bg_original.jpg"), bgBytes);

                using (MemoryStream ms = new MemoryStream(bgBytes))
                using (Bitmap bmp = new Bitmap(ms))
                using (Bitmap canvas = new Bitmap(bmp.Width, bmp.Height, PixelFormat.Format24bppRgb))
                {
                    using (Graphics g = Graphics.FromImage(canvas))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.DrawImage(bmp, 0, 0, bmp.Width, bmp.Height);
                        if (se.Meta.BBox != null && se.Meta.BBox.HasBox)
                        {
                            BBoxInfo b = se.Meta.BBox;
                            using (Pen pen = new Pen(Color.FromArgb(255, 56, 56), 3f))
                            {
                                if (b.Format == "SinglePoint")
                                {
                                    g.DrawEllipse(pen, b.X1 - 12, b.Y1 - 12, 24, 24);
                                }
                                else
                                {
                                    g.DrawRectangle(pen, b.X1, b.Y1, Math.Max(2, b.Width), Math.Max(2, b.Height));
                                }
                            }
                            string label = string.Format("({0},{1})-({2},{3})", b.X1, b.Y1, b.X2, b.Y2);
                            using (Font f = new Font("Segoe UI", 12f, FontStyle.Bold))
                            using (Brush bgB = new SolidBrush(Color.FromArgb(200, 180, 20, 20)))
                            using (Brush fgB = new SolidBrush(Color.White))
                            {
                                SizeF sz = g.MeasureString(label, f);
                                int ly = Math.Max(0, b.Y1 - (int)sz.Height - 6);
                                g.FillRectangle(bgB, b.X1, ly, sz.Width + 8, sz.Height + 4);
                                g.DrawString(label, f, fgB, b.X1 + 4, ly + 2);
                            }
                        }
                    }
                    canvas.Save(Path.Combine(outDir, "bg_with_bbox.png"), ImageFormat.Png);
                }
            }

            if (!string.IsNullOrEmpty(se.CropImgBase64))
            {
                byte[] cropBytes = Convert.FromBase64String(se.CropImgBase64);
                File.WriteAllBytes(Path.Combine(outDir, "crop.jpg"), cropBytes);
            }

            return outDir;
        }

        public static string CreateDemoEventJson()
        {
            string bgB64;
            string plateB64;

            using (Bitmap bg = new Bitmap(640, 360, PixelFormat.Format24bppRgb))
            {
                using (Graphics g = Graphics.FromImage(bg))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Color.FromArgb(26, 32, 44));

                    // Road
                    using (Brush road = new SolidBrush(Color.FromArgb(45, 52, 66)))
                    {
                        g.FillRectangle(road, 0, 160, 640, 200);
                    }
                    // Car silhouette
                    using (Brush car = new SolidBrush(Color.FromArgb(196, 48, 48)))
                    {
                        g.FillRectangle(car, 140, 120, 360, 170);
                    }
                    using (Brush win = new SolidBrush(Color.FromArgb(90, 130, 170)))
                    {
                        g.FillRectangle(win, 180, 135, 280, 65);
                    }
                    // License plate at (220, 225) -> (420, 275)
                    using (Brush plateBg = new SolidBrush(Color.White))
                    using (Pen border = new Pen(Color.Black, 2f))
                    using (Font pf = new Font("Consolas", 22f, FontStyle.Bold))
                    using (Brush txt = new SolidBrush(Color.Black))
                    {
                        g.FillRectangle(plateBg, 220, 225, 200, 50);
                        g.DrawRectangle(border, 220, 225, 200, 50);
                        g.DrawString("M284A70", pf, txt, 248, 233);
                    }
                }
                using (MemoryStream ms = new MemoryStream())
                {
                    bg.Save(ms, ImageFormat.Jpeg);
                    bgB64 = Convert.ToBase64String(ms.ToArray());
                }

                using (Bitmap crop = new Bitmap(256, 256, PixelFormat.Format24bppRgb))
                using (Graphics cg = Graphics.FromImage(crop))
                using (MemoryStream ms2 = new MemoryStream())
                {
                    cg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    cg.Clear(Color.FromArgb(45, 52, 66));
                    cg.DrawImage(bg, new Rectangle(0, 68, 256, 120), new Rectangle(190, 200, 260, 100), GraphicsUnit.Pixel);
                    crop.Save(ms2, ImageFormat.Jpeg);
                    plateB64 = Convert.ToBase64String(ms2.ToArray());
                }
            }

            Dictionary<string, object> plate = new Dictionary<string, object>();
            plate["SnapId"] = "M284A70";
            plate["StrChn"] = "CH1";
            plate["StartTime"] = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            plate["BgImgWidth"] = 640;
            plate["BgImgHeight"] = 360;
            plate["CarColor"] = "";
            plate["CarType"] = "";
            plate["CarBrand"] = "";
            plate["PicCoordinateTopLeft"] = "(220, 225)";
            plate["PicCoordinateBottomRight"] = "(420, 275)";
            plate["BgImg"] = bgB64;
            plate["PlateImg"] = plateB64;

            Dictionary<string, object> aiSnap = new Dictionary<string, object>();
            aiSnap["PlateInfo"] = new object[] { plate };

            string[] demoSubs = new string[] { "pid", "lcd", "sod", "intrusion", "region_entrance", "region_exiting", "pd_vd" };
            string[] demoRules = new string[] { "1", "1", "1", "2", "1", "1", "1" };
            List<object> chAlarms = new List<object>();
            for (int i = 0; i < demoSubs.Length; i++)
            {
                Dictionary<string, object> ia = new Dictionary<string, object>();
                ia["alarm_val"] = true;
                ia["int_subtype"] = demoSubs[i];
                ia["rule"] = new string[] { demoRules[i] };

                Dictionary<string, object> iaEx = new Dictionary<string, object>();
                iaEx["alarm_val"] = true;
                iaEx["int_subtype"] = demoSubs[i];
                iaEx["rule"] = new string[] { demoRules[i] };

                Dictionary<string, object> ca = new Dictionary<string, object>();
                ca["channel"] = "CH1";
                ca["int_alarm"] = ia;
                ca["int_alarm_ex"] = new object[] { iaEx };
                chAlarms.Add(ca);
            }

            Dictionary<string, object> recCh = new Dictionary<string, object>();
            recCh["channel"] = "CH1";
            Dictionary<string, object> recFlag = new Dictionary<string, object>();
            recFlag["r"] = "SR";
            recCh["record_flag"] = recFlag;
            chAlarms.Add(recCh);

            Dictionary<string, object> al1 = new Dictionary<string, object>();
            al1["time"] = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:sszzz");
            al1["channel_alarm"] = chAlarms.ToArray();

            Dictionary<string, object> data = new Dictionary<string, object>();
            data["ai_snap_picture"] = aiSnap;
            data["alarm_list"] = new object[] { al1 };
            data["reader_id"] = 1;
            data["sequence"] = 100;

            Dictionary<string, object> root = new Dictionary<string, object>();
            root["result"] = "success";
            root["data"] = data;
            return JsonUtil.Serialize(root);
        }

        private void AddDiag(string method, string endpoint, int code, string result, string msg, string rawBody)
        {
            DiagnosticEntry de = new DiagnosticEntry();
            de.Time = DateTime.Now.ToString("HH:mm:ss");
            de.Method = method;
            de.Endpoint = endpoint;
            de.HttpCode = code;
            de.Result = result;
            de.Message = msg ?? "";
            de.Snippet = TrimSnippet(rawBody, 400);

            lock (_diagLock)
            {
                _diagnostics.Add(de);
                while (_diagnostics.Count > MaxDiagnostics) _diagnostics.RemoveAt(0);
            }

            Action<DiagnosticEntry> cb = OnDiagnostic;
            if (cb != null)
            {
                try { cb(de); }
                catch { }
            }
        }

        public List<DiagnosticEntry> GetDiagnostics()
        {
            lock (_diagLock)
            {
                List<DiagnosticEntry> res = new List<DiagnosticEntry>();
                for (int i = _diagnostics.Count - 1; i >= 0; i--) res.Add(_diagnostics[i]);
                return res;
            }
        }

        private static string TrimSnippet(string s, int maxLen)
        {
            if (string.IsNullOrEmpty(s)) return "";
            if (s.Length <= maxLen) return s;
            return s.Substring(0, maxLen) + "...";
        }

        public void Dispose()
        {
            _disposed = true;
            Disconnect();
        }
    }
}
