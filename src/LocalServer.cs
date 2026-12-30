using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
#if !NET8_0_OR_GREATER
using System.Windows.Forms;
#endif

namespace DetectorQALab
{
    public class LocalServer : IDisposable
    {
        public const int DefaultPort = 8888;
        public const int MaxDefaultPort = 8927;

        private readonly string _uiDir;
        private readonly string _bundledMediaDir;
        private readonly ConfigStore _configStore;
        private readonly MediaLibrary _mediaLibrary;
        private readonly object _sessionsLock = new object();
        private readonly Dictionary<string, ClientSession> _sessions = new Dictionary<string, ClientSession>(StringComparer.OrdinalIgnoreCase);
        private readonly ClientSession _defaultSession;
        private DateTime _lastReapUtc = DateTime.UtcNow;

        private HttpListener _listener;
        private Thread _acceptThread;
        private Thread _standTimerThread;
        private volatile bool _running = false;
        private readonly object _lanLock = new object();
        private readonly List<TcpListener> _lanListeners = new List<TcpListener>();
        private int _upstreamPort = 0;

        private class SseClient
        {
            public readonly HttpListenerResponse Response;
            public readonly Stream Output;
            public readonly object WriteLock = new object();

            public SseClient(HttpListenerResponse resp)
            {
                Response = resp;
                Output = resp.OutputStream;
            }

            public void WriteRaw(string text)
            {
                byte[] bytes = Encoding.UTF8.GetBytes(text);
                lock (WriteLock)
                {
                    Output.Write(bytes, 0, bytes.Length);
                    Output.Flush();
                }
            }

            public void Close()
            {
                try { Output.Close(); } catch { }
                try { Response.Close(); } catch { }
            }
        }

        private sealed class ClientSession : IDisposable
        {
            public readonly string Id;
            public readonly bool IsDefault;
            public readonly bool OwnsCamera;
            public readonly RaysharpClient Camera;
            public readonly CheckSuiteService CheckSuite;

            public readonly object SseLock = new object();
            public readonly List<SseClient> SseClients = new List<SseClient>();

            public readonly object StandLock = new object();
            public StandState StandState = new StandState();
            public List<MediaItem> StandItems = new List<MediaItem>();
            public DateTime StandPhaseEnteredAt = DateTime.UtcNow;
            public double UserSlideDurationSec = 5.0;
            public double UserBlackGapSec = 2.0;

            public DateTime LastAccessUtc = DateTime.UtcNow;
            public string ClientIp = "";

            public ClientSession(string id, bool isDefault, RaysharpClient cam, bool ownsCamera, AppConfig snap)
            {
                Id = id;
                IsDefault = isDefault;
                OwnsCamera = ownsCamera;
                Camera = cam;
                CheckSuite = new CheckSuiteService(Camera);
                UserSlideDurationSec = (snap != null && snap.SlideDurationSec > 0) ? snap.SlideDurationSec : 5.0;
                UserBlackGapSec = (snap != null && snap.BlackGapSec >= 0) ? snap.BlackGapSec : 2.0;
                StandState.SlideDurationSec = UserSlideDurationSec;
                StandState.BlackGapSec = UserBlackGapSec;
                if (snap != null)
                {
                    string mode = string.IsNullOrEmpty(snap.LprAnimMode) ? "approach" : snap.LprAnimMode;
                    if (mode != "approach" && mode != "rotate" && mode != "night_glow" && mode != "static") mode = "approach";
                    StandState.LprAnimMode = mode;
                    StandState.LprAnimDurationSec = (snap.LprAnimDurationSec >= 1.5 && snap.LprAnimDurationSec <= 30.0) ? snap.LprAnimDurationSec : 5.0;
                    StandState.LprPlateScale = (snap.LprPlateScale >= 0.4 && snap.LprPlateScale <= 2.0) ? snap.LprPlateScale : 1.0;
                    StandState.LprBgColor = string.IsNullOrEmpty(snap.LprBgColor) ? "road" : snap.LprBgColor;
                    StandState.LprBackdrop = string.Equals(StandState.LprBgColor, "road", StringComparison.OrdinalIgnoreCase) ? "road" : "solid";
                    StandState.LprCountry = string.IsNullOrEmpty(snap.LprCountry) ? "ru" : snap.LprCountry;
                    StandState.LprPlateType = string.IsNullOrEmpty(snap.LprPlateType) ? "all" : snap.LprPlateType;
                    StandState.LprLoopSingle = snap.LprLoopSingle;
                }

                Camera.GetStandStateCallback = delegate() { return GetStandStateSnapshot(); };
                Camera.OnNewEvent = delegate(NormalizedEvent ev) { BroadcastSse("detector_event", ev); };
                Camera.OnStatusChanged = delegate(CameraSessionStatus st) { BroadcastSse("status", st); };
                Camera.OnDiagnostic = delegate(DiagnosticEntry d) { BroadcastSse("diagnostic", d); };
            }

            public StandState GetStandStateSnapshot()
            {
                lock (StandLock) { return CloneStandState(StandState); }
            }

            public List<MediaItem> GetStandItemsSnapshot()
            {
                lock (StandLock) { return new List<MediaItem>(StandItems); }
            }

            public int GetSseClientCount()
            {
                lock (SseLock) { return SseClients.Count; }
            }

            public void BroadcastSse(string eventName, object payload)
            {
                string msg = FormatSse(eventName, JsonUtil.Serialize(payload));
                List<SseClient> clients;
                lock (SseLock)
                {
                    if (SseClients.Count == 0) return;
                    clients = new List<SseClient>(SseClients);
                }

                List<SseClient> dead = new List<SseClient>();
                foreach (SseClient c in clients)
                {
                    try
                    {
                        c.WriteRaw(msg);
                    }
                    catch
                    {
                        dead.Add(c);
                    }
                }

                if (dead.Count > 0)
                {
                    lock (SseLock)
                    {
                        foreach (SseClient d in dead) SseClients.Remove(d);
                    }
                }
            }

            public void Dispose()
            {
                lock (SseLock)
                {
                    foreach (SseClient c in SseClients)
                    {
                        c.Close();
                    }
                    SseClients.Clear();
                }
                if (OwnsCamera && Camera != null)
                {
                    try { Camera.Dispose(); } catch { }
                }
            }
        }

        public int Port { get; private set; }
        public string BaseUrl { get; private set; }
        public bool LanRequested { get; private set; }
        public bool LanActive { get; private set; }
        public string LanWarning { get; private set; }
        public List<string> LanUrls { get; private set; }
        public string StartedAt { get; private set; }
        public Action<string> OnThemeChanged;
        public Func<string, string, List<string>> PickFilesHandler;
        public Func<string, string, string> PickFileHandler;
        public Func<string, string, string> PickFolderHandler;

        public LocalServer(string uiDir, string bundledMediaDir, ConfigStore cfg, MediaLibrary media, RaysharpClient cam)
        {
            _uiDir = uiDir;
            _bundledMediaDir = bundledMediaDir;
            _configStore = cfg;
            _mediaLibrary = media;
            LanUrls = new List<string>();
            LanWarning = "";
            StartedAt = "";

            AppConfig snap = _configStore.GetSnapshot();
            _defaultSession = new ClientSession("default", true, cam, false, snap);
            _sessions["default"] = _defaultSession;
        }

        public void Start(int preferredPort, bool lanAccess)
        {
            Start(preferredPort, lanAccess, null);
        }

        public void Start(int preferredPort, bool lanAccess, string bindHost)
        {
            string trimmedHost = string.IsNullOrEmpty(bindHost) ? "" : bindHost.Trim();
            bool wantLan = lanAccess || !string.IsNullOrEmpty(trimmedHost);

            LanRequested = wantLan;
            LanActive = false;
            LanWarning = "";
            LanUrls = new List<string>();
            _upstreamPort = 0;

            int chosenPort = 0;
            bool boundLan = false;
            List<TcpListener> pendingListeners = new List<TcpListener>();

            if (wantLan)
            {
                IPAddress specificIp = null;
                bool hostInvalid = false;
                if (!string.IsNullOrEmpty(trimmedHost))
                {
                    if (!IPAddress.TryParse(trimmedHost, out specificIp) || specificIp.AddressFamily != AddressFamily.InterNetwork)
                    {
                        hostInvalid = true;
                        LanWarning = "Некорректный IPv4-адрес для --host: " + trimmedHost + ". Сервер работает только на 127.0.0.1.";
                        AppLogger.Warn("LocalServer", LanWarning);
                    }
                }

                if (!hostInvalid)
                {
                    List<int> candidates = new List<int>();
                    if (preferredPort > 0) candidates.Add(preferredPort);
                    else
                    {
                        for (int p = DefaultPort; p <= MaxDefaultPort; p++) candidates.Add(p);
                    }

                    string lastLanErr = "";
                    foreach (int p in candidates)
                    {
                        List<TcpListener> attempt = new List<TcpListener>();
                        try
                        {
                            if (specificIp != null)
                            {
                                TcpListener loopTl = new TcpListener(IPAddress.Loopback, p);
                                loopTl.Start();
                                attempt.Add(loopTl);

                                if (!IPAddress.IsLoopback(specificIp))
                                {
                                    TcpListener lanTl = new TcpListener(specificIp, p);
                                    lanTl.Start();
                                    attempt.Add(lanTl);
                                }
                            }
                            else
                            {
                                TcpListener anyTl = new TcpListener(IPAddress.Any, p);
                                anyTl.Start();
                                attempt.Add(anyTl);
                            }

                            pendingListeners = attempt;
                            chosenPort = p;
                            boundLan = true;
                            break;
                        }
                        catch (Exception ex)
                        {
                            lastLanErr = ex.Message;
                            foreach (TcpListener tl in attempt)
                            {
                                try { tl.Stop(); } catch { }
                            }
                        }
                    }

                    if (!boundLan)
                    {
                        LanWarning = "Не удалось открыть LAN-порт (" + lastLanErr + "). Сервер переключён на локальный адрес 127.0.0.1.";
                        AppLogger.Warn("LocalServer", LanWarning);
                    }
                }
            }

            if (boundLan)
            {
                int upPort = 0;
                int err;
                for (int p = chosenPort + 1000; p <= chosenPort + 1099; p++)
                {
                    if (TryBind("127.0.0.1", p, out err)) { upPort = p; break; }
                }
                if (upPort == 0)
                {
                    for (int p = 28760; p <= 28859; p++)
                    {
                        if (TryBind("127.0.0.1", p, out err)) { upPort = p; break; }
                    }
                }
                if (upPort == 0)
                {
                    foreach (TcpListener tl in pendingListeners)
                    {
                        try { tl.Stop(); } catch { }
                    }
                    throw new Exception("Не удалось занять внутренний loopback-порт для LAN-моста.");
                }

                _upstreamPort = upPort;
                Port = chosenPort;
                BaseUrl = string.Format("http://127.0.0.1:{0}/", Port);
                LanActive = true;

                if (!string.IsNullOrEmpty(trimmedHost))
                {
                    LanUrls.Add(string.Format("http://{0}:{1}/", trimmedHost, Port));
                }
                else
                {
                    foreach (IPAddress ip in CollectLanAddresses())
                    {
                        string url = string.Format("http://{0}:{1}/", ip.ToString(), Port);
                        if (!LanUrls.Contains(url)) LanUrls.Add(url);
                    }
                }

                StartedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                _running = true;

                lock (_lanLock)
                {
                    _lanListeners.AddRange(pendingListeners);
                }
                foreach (TcpListener tl in pendingListeners)
                {
                    Thread acceptLan = new Thread(delegate(object state)
                    {
                        LanAcceptLoop((TcpListener)state);
                    });
                    acceptLan.IsBackground = true;
                    acceptLan.Start(tl);
                }

                _acceptThread = new Thread(AcceptLoop);
                _acceptThread.IsBackground = true;
                _acceptThread.Start();

                _standTimerThread = new Thread(StandTimerLoop);
                _standTimerThread.IsBackground = true;
                _standTimerThread.Start();

                AppLogger.Info("LocalServer", "LAN-доступ открыт (без прав администратора): " + string.Join(", ", LanUrls.ToArray()));
                return;
            }

            // Direct loopback-only binding
            int directErr;
            if (preferredPort > 0)
            {
                if (TryBind("127.0.0.1", preferredPort, out directErr)) chosenPort = preferredPort;
            }
            if (chosenPort == 0)
            {
                for (int p = DefaultPort; p <= MaxDefaultPort; p++)
                {
                    if (TryBind("127.0.0.1", p, out directErr))
                    {
                        chosenPort = p;
                        break;
                    }
                }
            }
            if (chosenPort == 0)
            {
                throw new Exception("Не удалось занять локальный порт (" + DefaultPort + ".." + MaxDefaultPort + "). Попробуйте указать --port <номер>.");
            }

            Port = chosenPort;
            _upstreamPort = chosenPort;
            BaseUrl = string.Format("http://127.0.0.1:{0}/", Port);
            StartedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            _running = true;

            _acceptThread = new Thread(AcceptLoop);
            _acceptThread.IsBackground = true;
            _acceptThread.Start();

            _standTimerThread = new Thread(StandTimerLoop);
            _standTimerThread.IsBackground = true;
            _standTimerThread.Start();
        }

        private void LanAcceptLoop(TcpListener tl)
        {
            while (_running && tl != null)
            {
                try
                {
                    TcpClient client = tl.AcceptTcpClient();
                    ThreadPool.QueueUserWorkItem(delegate(object state)
                    {
                        HandleLanClient((TcpClient)state);
                    }, client);
                }
                catch
                {
                    if (!_running) break;
                }
            }
        }

        private void HandleLanClient(TcpClient client)
        {
            TcpClient upstream = null;
            try
            {
                client.NoDelay = true;
                client.ReceiveTimeout = 30000;
                client.SendTimeout = 30000;
                NetworkStream clientStream = client.GetStream();

                // Read HTTP request headers up to \r\n\r\n (max 64 KB)
                int maxHeader = 65536;
                byte[] buf = new byte[16384];
                int total = 0;
                int headerEnd = -1;

                while (headerEnd < 0)
                {
                    if (total == buf.Length)
                    {
                        if (buf.Length >= maxHeader) return;
                        byte[] grown = new byte[Math.Min(maxHeader, buf.Length * 2)];
                        Buffer.BlockCopy(buf, 0, grown, 0, total);
                        buf = grown;
                    }
                    int read = clientStream.Read(buf, total, buf.Length - total);
                    if (read <= 0) return;
                    total += read;
                    headerEnd = FindHeaderEnd(buf, total);
                }

                int bodyOffset = headerEnd + 4;
                string rawHeader = Encoding.ASCII.GetString(buf, 0, headerEnd);
                string[] lines = rawHeader.Split(new string[] { "\r\n" }, StringSplitOptions.None);
                if (lines.Length == 0 || string.IsNullOrEmpty(lines[0])) return;

                string reqLine = lines[0];
                bool isSse = reqLine.IndexOf("/api/stream", StringComparison.OrdinalIgnoreCase) >= 0;
                bool isLargeTransfer = reqLine.IndexOf("/api/pcap/upload", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                       reqLine.IndexOf("/download-proof", StringComparison.OrdinalIgnoreCase) >= 0;

                IPEndPoint localEp = null;
                IPEndPoint remoteEp = null;
                try { localEp = client.Client.LocalEndPoint as IPEndPoint; } catch { }
                try { remoteEp = client.Client.RemoteEndPoint as IPEndPoint; } catch { }
                string accessTag = (localEp != null && IPAddress.IsLoopback(localEp.Address)) ? "local" : "lan";
                string clientIp = (remoteEp != null && remoteEp.Address != null) ? remoteEp.Address.ToString() : "";

                StringBuilder sb = new StringBuilder();
                sb.Append(reqLine).Append("\r\n");
                for (int i = 1; i < lines.Length; i++)
                {
                    string h = lines[i];
                    if (string.IsNullOrEmpty(h)) continue;
                    if (h.StartsWith("Host:", StringComparison.OrdinalIgnoreCase) ||
                        h.StartsWith("Connection:", StringComparison.OrdinalIgnoreCase) ||
                        h.StartsWith("Proxy-Connection:", StringComparison.OrdinalIgnoreCase) ||
                        h.StartsWith("Expect:", StringComparison.OrdinalIgnoreCase) ||
                        h.StartsWith("X-ArtSpot-Access:", StringComparison.OrdinalIgnoreCase) ||
                        h.StartsWith("X-ArtSpot-Client-Ip:", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    sb.Append(h).Append("\r\n");
                }
                sb.Append("Host: 127.0.0.1:").Append(_upstreamPort).Append("\r\n");
                sb.Append("X-ArtSpot-Access: ").Append(accessTag).Append("\r\n");
                if (!string.IsNullOrEmpty(clientIp))
                {
                    sb.Append("X-ArtSpot-Client-Ip: ").Append(clientIp).Append("\r\n");
                }
                sb.Append("Connection: close\r\n\r\n");
                byte[] rewrittenHeader = Encoding.ASCII.GetBytes(sb.ToString());

                upstream = new TcpClient();
                upstream.NoDelay = true;
                upstream.Connect(IPAddress.Loopback, _upstreamPort);
                NetworkStream upstreamStream = upstream.GetStream();

                if (isSse)
                {
                    client.ReceiveTimeout = 0;
                    client.SendTimeout = 0;
                    upstream.ReceiveTimeout = 0;
                    upstream.SendTimeout = 0;
                }
                else if (isLargeTransfer)
                {
                    client.ReceiveTimeout = 120000;
                    client.SendTimeout = 120000;
                    upstream.ReceiveTimeout = 120000;
                    upstream.SendTimeout = 120000;
                }

                upstreamStream.Write(rewrittenHeader, 0, rewrittenHeader.Length);
                if (total > bodyOffset)
                {
                    upstreamStream.Write(buf, bodyOffset, total - bodyOffset);
                }
                upstreamStream.Flush();

                TcpClient upRef = upstream;
                NetworkStream upStreamRef = upstreamStream;
                Thread reqPump = new Thread(delegate()
                {
                    byte[] cbuf = new byte[16384];
                    try
                    {
                        while (true)
                        {
                            int n = clientStream.Read(cbuf, 0, cbuf.Length);
                            if (n <= 0)
                            {
                                if (isSse)
                                {
                                    try { upRef.Close(); } catch { }
                                }
                                else
                                {
                                    try { upRef.Client.Shutdown(SocketShutdown.Send); } catch { }
                                }
                                break;
                            }
                            upStreamRef.Write(cbuf, 0, n);
                            upStreamRef.Flush();
                        }
                    }
                    catch
                    {
                        if (isSse)
                        {
                            try { upRef.Close(); } catch { }
                        }
                    }
                });
                reqPump.IsBackground = true;
                reqPump.Start();

                byte[] rbuf = new byte[16384];
                while (true)
                {
                    int n = upstreamStream.Read(rbuf, 0, rbuf.Length);
                    if (n <= 0) break;
                    clientStream.Write(rbuf, 0, n);
                    clientStream.Flush();
                }
            }
            catch
            {
            }
            finally
            {
                if (upstream != null)
                {
                    try { upstream.Close(); } catch { }
                }
                try { client.Close(); } catch { }
            }
        }

        private static int FindHeaderEnd(byte[] buf, int len)
        {
            for (int i = 0; i <= len - 4; i++)
            {
                if (buf[i] == 13 && buf[i + 1] == 10 && buf[i + 2] == 13 && buf[i + 3] == 10)
                {
                    return i;
                }
            }
            return -1;
        }

        private bool TryBind(string host, int port, out int win32Error)
        {
            win32Error = 0;
            try
            {
                HttpListener l = new HttpListener();
                l.Prefixes.Add(string.Format("http://{0}:{1}/", host, port));
                l.Start();
                _listener = l;
                return true;
            }
            catch (HttpListenerException hex)
            {
                win32Error = hex.ErrorCode;
                return false;
            }
            catch
            {
                win32Error = -1;
                return false;
            }
        }

        private static List<IPAddress> CollectLanAddresses()
        {
            List<IPAddress> list = new List<IPAddress>();
            try
            {
                NetworkInterface[] nics = NetworkInterface.GetAllNetworkInterfaces();
                foreach (NetworkInterface ni in nics)
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    IPInterfaceProperties props = ni.GetIPProperties();
                    if (props == null || props.UnicastAddresses == null) continue;
                    foreach (UnicastIPAddressInformation ua in props.UnicastAddresses)
                    {
                        if (ua.Address == null || ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        if (IPAddress.IsLoopback(ua.Address)) continue;
                        string ipStr = ua.Address.ToString();
                        if (ipStr.StartsWith("169.254.")) continue;
                        if (!list.Contains(ua.Address)) list.Add(ua.Address);
                    }
                }
            }
            catch
            {
            }
            return list;
        }

        private void AcceptLoop()
        {
            while (_running && _listener != null && _listener.IsListening)
            {
                try
                {
                    HttpListenerContext ctx = _listener.GetContext();
                    ThreadPool.QueueUserWorkItem(delegate(object state)
                    {
                        HandleRequest((HttpListenerContext)state);
                    }, ctx);
                }
                catch
                {
                    if (!_running) break;
                }
            }
        }

        private ClientSession ResolveSession(HttpListenerRequest req, HttpListenerResponse resp, out bool isRemote)
        {
            isRemote = string.Equals(req.Headers["X-ArtSpot-Access"], "lan", StringComparison.OrdinalIgnoreCase);
            string clientIp = req.Headers["X-ArtSpot-Client-Ip"] ?? "";
            string querySid = SanitizeSessionId(req.QueryString["sid"]);
            string cookieSid = ReadSessionCookie(req);

            ClientSession sess = null;
            if (!string.IsNullOrEmpty(querySid))
            {
                if (string.Equals(querySid, "default", StringComparison.OrdinalIgnoreCase))
                {
                    sess = _defaultSession;
                }
                else
                {
                    sess = GetOrCreateSession(querySid, clientIp);
                    if (isRemote && !string.Equals(cookieSid, sess.Id, StringComparison.OrdinalIgnoreCase))
                    {
                        SetSessionCookie(resp, sess.Id);
                    }
                }
            }
            else if (isRemote)
            {
                if (!string.IsNullOrEmpty(cookieSid) && !string.Equals(cookieSid, "default", StringComparison.OrdinalIgnoreCase))
                {
                    sess = GetOrCreateSession(cookieSid, clientIp);
                }
                else
                {
                    string newSid = "s_" + Guid.NewGuid().ToString("N").Substring(0, 12);
                    sess = GetOrCreateSession(newSid, clientIp);
                    SetSessionCookie(resp, sess.Id);
                }
            }
            else
            {
                sess = _defaultSession;
            }

            sess.LastAccessUtc = DateTime.UtcNow;
            if (!string.IsNullOrEmpty(clientIp)) sess.ClientIp = clientIp;
            return sess;
        }

        private ClientSession GetOrCreateSession(string id, string clientIp)
        {
            lock (_sessionsLock)
            {
                ClientSession existing;
                if (_sessions.TryGetValue(id, out existing))
                {
                    existing.LastAccessUtc = DateTime.UtcNow;
                    return existing;
                }

                AppConfig snap = _configStore.GetSnapshot();
                RaysharpClient cam = new RaysharpClient();
                ClientSession created = new ClientSession(id, false, cam, true, snap);
                created.ClientIp = clientIp ?? "";
                _sessions[id] = created;
                AppLogger.Info("Session", "Создана сессия " + id + (string.IsNullOrEmpty(clientIp) ? "" : (" (" + clientIp + ")")));
                return created;
            }
        }

        private int GetSessionCount()
        {
            lock (_sessionsLock)
            {
                return _sessions.Count;
            }
        }

        private static string SanitizeSessionId(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string s = raw.Trim();
            if (s.Length == 0 || s.Length > 32) return "";
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-';
                if (!ok) return "";
            }
            return s;
        }

        private static string ReadSessionCookie(HttpListenerRequest req)
        {
            try
            {
                if (req.Cookies != null && req.Cookies["artspot_sid"] != null)
                {
                    return SanitizeSessionId(req.Cookies["artspot_sid"].Value);
                }
            }
            catch
            {
            }
            try
            {
                string hdr = req.Headers["Cookie"];
                if (!string.IsNullOrEmpty(hdr))
                {
                    string[] parts = hdr.Split(';');
                    foreach (string part in parts)
                    {
                        string p = part.Trim();
                        if (p.StartsWith("artspot_sid=", StringComparison.OrdinalIgnoreCase))
                        {
                            return SanitizeSessionId(p.Substring("artspot_sid=".Length));
                        }
                    }
                }
            }
            catch
            {
            }
            return "";
        }

        private static void SetSessionCookie(HttpListenerResponse resp, string sid)
        {
            try
            {
                resp.AppendHeader("Set-Cookie", "artspot_sid=" + sid + "; Path=/; SameSite=Lax");
            }
            catch
            {
            }
        }

        private void HandleRequest(HttpListenerContext ctx)
        {
            HttpListenerRequest req = ctx.Request;
            HttpListenerResponse resp = ctx.Response;
            string path = req.Url.AbsolutePath;
            string method = req.HttpMethod.ToUpperInvariant();

            try
            {
                resp.Headers["Cache-Control"] = "no-store";

                bool isRemote = false;
                bool needsSession = (path == "/" || path == "/index.html" || path == "/stand" || path == "/stand.html" || path.StartsWith("/api/"));
                ClientSession sess = needsSession ? ResolveSession(req, resp, out isRemote) : _defaultSession;

                if (method == "GET" && path == "/api/stream")
                {
                    HandleSse(ctx, sess);
                    return;
                }

                // Static UI
                if (method == "GET" && (path == "/" || path == "/index.html")) { ServeStaticFile(resp, Path.Combine(_uiDir, "index.html"), "text/html; charset=utf-8"); return; }
                if (method == "GET" && (path == "/stand" || path == "/stand.html")) { ServeStaticFile(resp, Path.Combine(_uiDir, "stand.html"), "text/html; charset=utf-8"); return; }
                if (method == "GET" && path == "/styles.css") { ServeStaticFile(resp, Path.Combine(_uiDir, "styles.css"), "text/css; charset=utf-8"); return; }
                if (method == "GET" && path == "/app.js") { ServeStaticFile(resp, Path.Combine(_uiDir, "app.js"), "application/javascript; charset=utf-8"); return; }
                if (method == "GET" && path == "/stand.js") { ServeStaticFile(resp, Path.Combine(_uiDir, "stand.js"), "application/javascript; charset=utf-8"); return; }
                if (method == "GET" && path == "/logo.png") { ServeStaticFile(resp, Path.Combine(_uiDir, "logo.png"), "image/png"); return; }
                if (method == "GET" && path == "/logo_winter.png") { ServeStaticFile(resp, Path.Combine(_uiDir, "logo_winter.png"), "image/png"); return; }
                if (method == "GET" && path == "/favicon.png") { ServeStaticFile(resp, Path.Combine(_uiDir, "favicon.png"), "image/png"); return; }
                if (method == "GET" && path == "/favicon.ico") { ServeStaticFile(resp, Path.Combine(_uiDir, "app.ico"), "image/x-icon"); return; }
                if (method == "GET" && path == "/fonts/manrope-cyrillic.woff2") { ServeStaticFile(resp, Path.Combine(_uiDir, "fonts", "manrope-cyrillic.woff2"), "font/woff2"); return; }
                if (method == "GET" && path == "/fonts/manrope-latin.woff2") { ServeStaticFile(resp, Path.Combine(_uiDir, "fonts", "manrope-latin.woff2"), "font/woff2"); return; }

                // Media stream
                if (method == "GET" && path.StartsWith("/api/media/file/"))
                {
                    string mediaId = path.Substring("/api/media/file/".Length);
                    ServeMediaFile(req, resp, mediaId);
                    return;
                }

                // Config & Cameras
                if (method == "GET" && path == "/api/config")
                {
                    AppConfig cfg = _configStore.GetSnapshot();
                    Dictionary<string, object> payload = new Dictionary<string, object>();
                    payload["config"] = cfg;
                    payload["configPath"] = _configStore.ConfigPath;
                    payload["portableMode"] = _configStore.IsPortableMode;
                    WriteJson(resp, 200, payload);
                    return;
                }
                if (method == "POST" && path == "/api/config")
                {
                    Dictionary<string, object> body = ReadJsonBody(req);
                    int? pollMs = body.ContainsKey("pollIntervalMs") ? (int?)JsonUtil.GetInt(body, "pollIntervalMs", 1000) : null;
                    string subMode = body.ContainsKey("subscribeMode") ? JsonUtil.GetString(body, "subscribeMode", null) : null;
                    string proofsDir = body.ContainsKey("proofsDir") ? JsonUtil.GetString(body, "proofsDir", null) : null;
                    double? slideSec = body.ContainsKey("slideDurationSec") ? (double?)Convert.ToDouble(body["slideDurationSec"]) : null;
                    double? gapSec = body.ContainsKey("blackGapSec") ? (double?)Convert.ToDouble(body["blackGapSec"]) : null;
                    string lastCam = body.ContainsKey("lastCameraId") ? JsonUtil.GetString(body, "lastCameraId", null) : null;
                    string theme = body.ContainsKey("theme") ? JsonUtil.GetString(body, "theme", null) : null;
                    bool? newYearMode = body.ContainsKey("newYearMode") ? (bool?)JsonUtil.GetBool(body, "newYearMode", false) : null;
                    bool? autoOpenStand = body.ContainsKey("autoOpenStand") ? (bool?)JsonUtil.GetBool(body, "autoOpenStand", true) : null;
                    string snowHintSeenSeason = body.ContainsKey("snowHintSeenSeason") ? JsonUtil.GetString(body, "snowHintSeenSeason", "") : null;

                    if (!isRemote)
                    {
                        _configStore.UpdateSettings(pollMs, subMode, proofsDir, slideSec, gapSec, lastCam);
                        if (theme != null || newYearMode.HasValue || autoOpenStand.HasValue || snowHintSeenSeason != null)
                        {
                            _configStore.UpdateUiPrefs(theme, newYearMode, autoOpenStand, snowHintSeenSeason);
                        }
                        if (theme != null)
                        {
                            Action<string> cb = OnThemeChanged;
                            if (cb != null)
                            {
                                try { cb(theme); } catch { }
                            }
                        }
                    }
                    lock (sess.StandLock)
                    {
                        if (slideSec.HasValue && slideSec.Value >= 0.5) sess.UserSlideDurationSec = slideSec.Value;
                        if (gapSec.HasValue && gapSec.Value >= 0) sess.UserBlackGapSec = gapSec.Value;
                    }
                    if (pollMs.HasValue || subMode != null)
                    {
                        AppConfig c = _configStore.GetSnapshot();
                        sess.Camera.UpdatePollerSettings(pollMs.HasValue ? pollMs.Value : c.PollIntervalMs, subMode != null ? subMode : c.SubscribeMode);
                    }
                    WriteJson(resp, 200, new Dictionary<string, object> { { "ok", true }, { "config", _configStore.GetSnapshot() } });
                    return;
                }

                if (method == "GET" && path == "/api/cameras")
                {
                    WriteJson(resp, 200, new Dictionary<string, object> { { "cameras", _configStore.GetSnapshot().Cameras } });
                    return;
                }
                if (method == "POST" && path == "/api/cameras")
                {
                    string raw = ReadBodyText(req);
                    CameraProfile cam = JsonUtil.Deserialize<CameraProfile>(raw);
                    CameraProfile saved = _configStore.UpsertCamera(cam);
                    WriteJson(resp, 200, new Dictionary<string, object> { { "ok", saved != null }, { "camera", saved }, { "cameras", _configStore.GetSnapshot().Cameras } });
                    return;
                }
                if (method == "DELETE" && path.StartsWith("/api/cameras/"))
                {
                    string id = path.Substring("/api/cameras/".Length);
                    bool ok = _configStore.DeleteCamera(id);
                    WriteJson(resp, 200, new Dictionary<string, object> { { "ok", ok }, { "cameras", _configStore.GetSnapshot().Cameras } });
                    return;
                }
                if (method == "GET" && path == "/api/cameras/export")
                {
                    bool incPw = req.QueryString["passwords"] == "1";
                    List<CameraProfile> list = _configStore.ExportCameras(incPw);
                    WriteJson(resp, 200, new Dictionary<string, object> { { "cameras", list } });
                    return;
                }
                if (method == "POST" && path == "/api/cameras/import")
                {
                    string raw = ReadBodyText(req);
                    Dictionary<string, object> obj = JsonUtil.AsDict(JsonUtil.DeserializeObj(raw));
                    List<CameraProfile> list = null;
                    if (obj != null && obj.ContainsKey("cameras"))
                    {
                        list = JsonUtil.Deserialize<List<CameraProfile>>(JsonUtil.Serialize(obj["cameras"]));
                    }
                    else
                    {
                        list = JsonUtil.Deserialize<List<CameraProfile>>(raw);
                    }
                    int added = _configStore.ImportCameras(list);
                    WriteJson(resp, 200, new Dictionary<string, object> { { "ok", true }, { "added", added }, { "cameras", _configStore.GetSnapshot().Cameras } });
                    return;
                }

                // OS Dialogs & Shell
                if (method == "POST" && path == "/api/dialog/folder")
                {
                    if (isRemote) { WriteJson(resp, 400, new Dictionary<string, object> { { "ok", false }, { "error", "Локальные диалоги Windows доступны только на компьютере с сервером" } }); return; }
                    Dictionary<string, object> body = ReadJsonBody(req);
                    string title = JsonUtil.GetString(body, "title", "Выберите папку");
                    string initial = JsonUtil.GetString(body, "initialPath", "");
                    string picked = ShowFolderDialog(title, initial);
                    WriteJson(resp, 200, new Dictionary<string, object> { { "cancelled", string.IsNullOrEmpty(picked) }, { "path", picked ?? "" } });
                    return;
                }
                if (method == "POST" && path == "/api/dialog/file")
                {
                    if (isRemote) { WriteJson(resp, 400, new Dictionary<string, object> { { "ok", false }, { "error", "Локальные диалоги Windows доступны только на компьютере с сервером" } }); return; }
                    Dictionary<string, object> body = ReadJsonBody(req);
                    string title = JsonUtil.GetString(body, "title", "Выберите файл");
                    string filter = JsonUtil.GetString(body, "filter", "Файлы Wireshark (*.pcapng;*.pcap)|*.pcapng;*.pcap|Все файлы (*.*)|*.*");
                    string picked = ShowOpenFileDialog(title, filter);
                    WriteJson(resp, 200, new Dictionary<string, object> { { "cancelled", string.IsNullOrEmpty(picked) }, { "path", picked ?? "" } });
                    return;
                }
                if (method == "POST" && path == "/api/dialog/files")
                {
                    if (isRemote) { WriteJson(resp, 400, new Dictionary<string, object> { { "ok", false }, { "error", "Локальные диалоги Windows доступны только на компьютере с сервером" } }); return; }
                    Dictionary<string, object> body = ReadJsonBody(req);
                    string title = JsonUtil.GetString(body, "title", "Выберите файлы .pcapng / .pcap");
                    string filter = JsonUtil.GetString(body, "filter", "Файлы Wireshark (*.pcapng;*.pcap)|*.pcapng;*.pcap|Все файлы (*.*)|*.*");
                    List<string> picked = ShowOpenFileDialogMulti(title, filter);
                    WriteJson(resp, 200, new Dictionary<string, object> { { "cancelled", picked.Count == 0 }, { "paths", picked } });
                    return;
                }
                if (method == "POST" && path == "/api/shell/open-folder")
                {
                    if (isRemote) { WriteJson(resp, 400, new Dictionary<string, object> { { "ok", false }, { "error", "Открытие папок доступно только на компьютере с сервером" } }); return; }
                    Dictionary<string, object> body = ReadJsonBody(req);
                    string target = JsonUtil.GetString(body, "path", "");
                    if (!string.IsNullOrEmpty(target) && Directory.Exists(target))
                    {
                        Process.Start("explorer.exe", "\"" + target + "\"");
                        WriteJson(resp, 200, new Dictionary<string, object> { { "ok", true } });
                    }
                    else
                    {
                        WriteJson(resp, 404, new Dictionary<string, object> { { "ok", false }, { "error", "Папка не найдена" } });
                    }
                    return;
                }

                // Camera & Event Monitor
                if (method == "GET" && path == "/api/server/info")
                {
                    Dictionary<string, object> info = new Dictionary<string, object>();
                    info["baseUrl"] = BaseUrl ?? "";
                    info["standUrl"] = (BaseUrl ?? "") + "stand" + (sess.IsDefault ? "" : ("?sid=" + sess.Id));
                    info["port"] = Port;
                    info["lanRequested"] = LanRequested;
                    info["lanActive"] = LanActive;
                    info["lanWarning"] = LanWarning ?? "";
                    info["lanUrls"] = LanUrls ?? new List<string>();
                    info["portableMode"] = _configStore.IsPortableMode;
                    info["configPath"] = _configStore.ConfigPath ?? "";
                    info["logPath"] = AppLogger.LogFilePath ?? "";
                    info["startedAt"] = StartedAt ?? "";
                    info["pid"] = Process.GetCurrentProcess().Id;
                    info["sessionId"] = sess.Id;
                    info["isRemoteClient"] = isRemote;
                    info["activeSessions"] = GetSessionCount();
                    string setupPath = FindSetupExePath();
                    if (!string.IsNullOrEmpty(setupPath))
                    {
                        info["setupAvailable"] = true;
                        info["setupSizeMb"] = Math.Round((double)new FileInfo(setupPath).Length / (1024.0 * 1024.0), 1);
                    }
                    else
                    {
                        info["setupAvailable"] = false;
                        info["setupSizeMb"] = 0.0;
                    }
                    WriteJson(resp, 200, info);
                    return;
                }
                if (method == "GET" && path == "/api/setup/download")
                {
                    HandleSetupDownload(resp);
                    return;
                }
                if (method == "GET" && path == "/api/status")
                {
                    WriteJson(resp, 200, sess.Camera.GetStatus());
                    return;
                }
                if (method == "POST" && path == "/api/camera/connect")
                {
                    Dictionary<string, object> body = ReadJsonBody(req);
                    AppConfig cfg = _configStore.GetSnapshot();
                    string ip = JsonUtil.GetString(body, "ip", "");
                    int port = JsonUtil.GetInt(body, "port", 80);
                    string proto = JsonUtil.GetString(body, "protocol", "http");
                    string user = JsonUtil.GetString(body, "username", "admin");
                    string pass = JsonUtil.GetString(body, "password", "");
                    bool startMon = JsonUtil.GetBool(body, "startMonitor", true);
                    CameraSessionStatus st = sess.Camera.Connect(ip, port, proto, user, pass, cfg.PollIntervalMs, cfg.SubscribeMode, startMon);
                    if (st != null && st.Connected)
                    {
                        AppLogger.Info("Camera", "[" + sess.Id + "] Подключено: " + proto + "://" + ip + ":" + port + " (" + (st.DeviceModel ?? "Unknown") + ", fw " + (st.FirmwareVersion ?? "-") + ")");
                    }
                    else
                    {
                        AppLogger.Warn("Camera", "[" + sess.Id + "] Ошибка подключения к " + proto + "://" + ip + ":" + port + ": " + (st != null ? (st.LastError ?? "нет ответа") : "null"));
                    }
                    WriteJson(resp, 200, st);
                    return;
                }
                if (method == "POST" && path == "/api/camera/disconnect")
                {
                    sess.Camera.Disconnect();
                    AppLogger.Info("Camera", "[" + sess.Id + "] Отключено от камеры");
                    WriteJson(resp, 200, sess.Camera.GetStatus());
                    return;
                }
                if (method == "POST" && path == "/api/monitor/start")
                {
                    sess.Camera.StartMonitor();
                    AppLogger.Info("Monitor", "[" + sess.Id + "] Монитор событий запущен");
                    WriteJson(resp, 200, sess.Camera.GetStatus());
                    return;
                }
                if (method == "POST" && path == "/api/monitor/stop")
                {
                    sess.Camera.StopMonitor();
                    AppLogger.Info("Monitor", "[" + sess.Id + "] Монитор событий остановлен");
                    WriteJson(resp, 200, sess.Camera.GetStatus());
                    return;
                }
                if (method == "POST" && path == "/api/monitor/clear")
                {
                    string scope = req.QueryString["scope"] ?? "";
                    if (string.IsNullOrEmpty(scope))
                    {
                        Dictionary<string, object> body = ReadJsonBody(req);
                        scope = JsonUtil.GetString(body, "scope", "all");
                    }
                    sess.Camera.ClearEvents(scope);
                    WriteJson(resp, 200, new Dictionary<string, object> { { "ok", true }, { "scope", scope } });
                    return;
                }
                if (method == "POST" && path == "/api/monitor/inject")
                {
                    string raw = ReadBodyText(req);
                    string payloadJson = raw;
                    try
                    {
                        Dictionary<string, object> wrapper = JsonUtil.AsDict(JsonUtil.DeserializeObj(raw));
                        if (wrapper != null && wrapper.ContainsKey("rawJson"))
                        {
                            payloadJson = JsonUtil.GetString(wrapper, "rawJson", "");
                        }
                    }
                    catch
                    {
                    }
                    List<NormalizedEvent> evs = sess.Camera.IngestRawJsonManual(payloadJson);
                    WriteJson(resp, 200, new Dictionary<string, object> { { "ok", evs.Count > 0 }, { "count", evs.Count }, { "events", evs } });
                    return;
                }
                if (method == "POST" && path == "/api/monitor/demo")
                {
                    string demoJson = RaysharpClient.CreateDemoEventJson();
                    List<NormalizedEvent> evs = sess.Camera.IngestRawJsonManual(demoJson);
                    WriteJson(resp, 200, new Dictionary<string, object> { { "ok", true }, { "count", evs.Count }, { "events", evs } });
                    return;
                }
                if (method == "GET" && path == "/api/events")
                {
                    bool hideNoise = req.QueryString["hideNoise"] != "0";
                    WriteJson(resp, 200, new Dictionary<string, object> { { "events", sess.Camera.GetEvents(hideNoise) } });
                    return;
                }
                if (method == "GET" && path.StartsWith("/api/events/"))
                {
                    string evId = path.Substring("/api/events/".Length);
                    StoredEvent se = sess.Camera.GetEventById(evId);
                    if (se == null)
                    {
                        WriteJson(resp, 404, new Dictionary<string, object> { { "error", "Событие не найдено" } });
                    }
                    else
                    {
                        WriteJson(resp, 200, se);
                    }
                    return;
                }
                if (method == "POST" && path.StartsWith("/api/events/") && path.EndsWith("/save-proof"))
                {
                    string mid = path.Substring("/api/events/".Length);
                    string evId = mid.Substring(0, mid.Length - "/save-proof".Length);
                    string outDir = sess.Camera.SaveProof(evId, _configStore.GetSnapshot().ProofsDir);
                    if (string.IsNullOrEmpty(outDir))
                    {
                        WriteJson(resp, 404, new Dictionary<string, object> { { "ok", false }, { "error", "Событие не найдено" } });
                    }
                    else
                    {
                        WriteJson(resp, 200, new Dictionary<string, object> { { "ok", true }, { "path", outDir } });
                    }
                    return;
                }
                if (method == "GET" && path == "/api/diagnostics")
                {
                    WriteJson(resp, 200, new Dictionary<string, object> { { "items", sess.Camera.GetDiagnostics() } });
                    return;
                }
                if (method == "GET" && path == "/api/logs")
                {
                    string lvl = req.QueryString["level"] ?? "ALL";
                    string q = req.QueryString["q"] ?? "";
                    WriteJson(resp, 200, AppLogger.GetSnapshot(lvl, q));
                    return;
                }
                if (method == "GET" && path == "/api/logs/download")
                {
                    string txt = AppLogger.GetDownloadText();
                    byte[] bytes = Encoding.UTF8.GetBytes(txt);
                    resp.StatusCode = 200;
                    resp.ContentType = "text/plain; charset=utf-8";
                    resp.AddHeader("Content-Disposition", "attachment; filename=\"art_spot_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".log\"");
                    resp.ContentLength64 = bytes.Length;
                    resp.OutputStream.Write(bytes, 0, bytes.Length);
                    resp.OutputStream.Close();
                    return;
                }
                if (method == "POST" && path == "/api/logs/clear")
                {
                    AppLogger.Clear();
                    WriteJson(resp, 200, new Dictionary<string, object> { { "ok", true } });
                    return;
                }
                if (method == "POST" && path == "/api/ui/theme")
                {
                    Dictionary<string, object> body = ReadJsonBody(req);
                    string theme = JsonUtil.GetString(body, "theme", "dark");
                    if (!isRemote)
                    {
                        _configStore.UpdateUiPrefs(theme, null, null);
                        Action<string> cb = OnThemeChanged;
                        if (cb != null)
                        {
                            try { cb(theme); } catch { }
                        }
                    }
                    WriteJson(resp, 200, new Dictionary<string, object> { { "ok", true }, { "theme", theme } });
                    return;
                }
                if (method == "POST" && path == "/api/ui/prefs")
                {
                    Dictionary<string, object> body = ReadJsonBody(req);
                    string theme = body.ContainsKey("theme") ? JsonUtil.GetString(body, "theme", null) : null;
                    bool? newYearMode = body.ContainsKey("newYearMode") ? (bool?)JsonUtil.GetBool(body, "newYearMode", false) : null;
                    bool? autoOpenStand = body.ContainsKey("autoOpenStand") ? (bool?)JsonUtil.GetBool(body, "autoOpenStand", true) : null;
                    string snowHintSeenSeason = body.ContainsKey("snowHintSeenSeason") ? JsonUtil.GetString(body, "snowHintSeenSeason", "") : null;
                    if (!isRemote)
                    {
                        _configStore.UpdateUiPrefs(theme, newYearMode, autoOpenStand, snowHintSeenSeason);
                        if (theme != null)
                        {
                            Action<string> cb = OnThemeChanged;
                            if (cb != null)
                            {
                                try { cb(theme); } catch { }
                            }
                        }
                    }
                    WriteJson(resp, 200, new Dictionary<string, object> { { "ok", true }, { "config", _configStore.GetSnapshot() } });
                    return;
                }

                // LPR BBox & Rule Check Suites
                if (method == "POST" && path == "/api/checks/probe")
                {
                    Dictionary<string, object> body = ReadJsonBody(req);
                    string channel = JsonUtil.GetString(body, "channel", "CH1");
                    CameraProbeResult probe = sess.CheckSuite.ProbeCameraCapabilities(channel);
                    WriteJson(resp, 200, probe);
                    return;
                }
                if (method == "POST" && path == "/api/checks/enabled-detectors")
                {
                    Dictionary<string, object> body = ReadJsonBody(req);
                    List<string> enabledList = ReadStringList(body, "enabledDetectors");
                    bool valid = JsonUtil.GetBool(body, "valid", true);
                    sess.Camera.UpdateEnabledDetectors(enabledList, valid);
                    WriteJson(resp, 200, sess.Camera.GetStatus());
                    return;
                }
                if (method == "POST" && path == "/api/checks/filter")
                {
                    Dictionary<string, object> body = ReadJsonBody(req);
                    bool enabledOnly = JsonUtil.GetBool(body, "enabledOnly", true);
                    sess.Camera.SetFilterEnabledOnly(enabledOnly);
                    WriteJson(resp, 200, sess.Camera.GetStatus());
                    return;
                }
                if (method == "POST" && path == "/api/pcap/import")
                {
                    Dictionary<string, object> body = ReadJsonBody(req);
                    List<string> paths = new List<string>();
                    if (body.ContainsKey("paths"))
                    {
                        System.Collections.IList arr = JsonUtil.AsIList(body["paths"]);
                        if (arr != null)
                        {
                            foreach (object item in arr)
                            {
                                if (item != null)
                                {
                                    string p = Convert.ToString(item).Trim();
                                    if (!string.IsNullOrEmpty(p)) paths.Add(p);
                                }
                            }
                        }
                    }
                    else if (body.ContainsKey("path"))
                    {
                        string p = JsonUtil.GetString(body, "path", "");
                        if (!string.IsNullOrEmpty(p)) paths.Add(p);
                    }
                    Dictionary<string, object> res = sess.CheckSuite.ImportPcapFiles(paths);
                    bool pcapOk = res.ContainsKey("ok") && Convert.ToBoolean(res["ok"]);
                    int pcapCount = res.ContainsKey("eventsAdded") ? Convert.ToInt32(res["eventsAdded"]) : (res.ContainsKey("count") ? Convert.ToInt32(res["count"]) : 0);
                    if (pcapOk)
                    {
                        AppLogger.Info("PcapImport", "[" + sess.Id + "] Импорт .pcapng (" + paths.Count + " файл.): извлечено событий " + pcapCount);
                    }
                    else
                    {
                        string err = res.ContainsKey("error") ? Convert.ToString(res["error"]) : "ошибка разбора";
                        AppLogger.Warn("PcapImport", "[" + sess.Id + "] Ошибка импорта .pcapng: " + err);
                    }
                    WriteJson(resp, 200, res);
                    return;
                }
                if (method == "POST" && path == "/api/pcap/upload")
                {
                    HandlePcapUpload(req, resp, sess);
                    return;
                }
                if (method == "POST" && path == "/api/checks/lpr/save-proof")
                {
                    Dictionary<string, object> body = ReadJsonBody(req);
                    string eventId = JsonUtil.GetString(body, "eventId", "");
                    string modelInfo = JsonUtil.GetString(body, "modelInfo", "");
                    string jiraComment = JsonUtil.GetString(body, "jiraComment", "");
                    string outDir = sess.CheckSuite.SaveLprProofPack(eventId, modelInfo, jiraComment, _configStore.GetSnapshot().ProofsDir);
                    if (string.IsNullOrEmpty(outDir))
                    {
                        AppLogger.Warn("Proof", "[" + sess.Id + "] Не удалось сохранить LPR-пруф: событие " + eventId + " не найдено");
                        WriteJson(resp, 404, new Dictionary<string, object> { { "ok", false }, { "error", "Событие не найдено" } });
                    }
                    else
                    {
                        AppLogger.Info("Proof", "[" + sess.Id + "] Сохранён LPR-пруф: " + outDir);
                        WriteJson(resp, 200, new Dictionary<string, object> { { "ok", true }, { "path", outDir } });
                    }
                    return;
                }
                if (method == "POST" && path == "/api/checks/lpr/download-proof")
                {
                    HandleLprProofDownload(req, resp, sess);
                    return;
                }
                if (method == "POST" && path == "/api/checks/rules/save-proof")
                {
                    Dictionary<string, object> body = ReadJsonBody(req);
                    string modelInfo = JsonUtil.GetString(body, "modelInfo", "");
                    string jiraComment = JsonUtil.GetString(body, "jiraComment", "");
                    List<Dictionary<string, object>> rows = ReadRuleRows(body);
                    List<string> eventIds = ReadStringList(body, "eventIds");
                    string outDir = sess.CheckSuite.SaveRuleProofPack(modelInfo, rows, eventIds, jiraComment, _configStore.GetSnapshot().ProofsDir);
                    AppLogger.Info("Proof", "[" + sess.Id + "] Сохранён Rule-пруф: " + outDir);
                    WriteJson(resp, 200, new Dictionary<string, object> { { "ok", true }, { "path", outDir } });
                    return;
                }
                if (method == "POST" && path == "/api/checks/rules/download-proof")
                {
                    HandleRuleProofDownload(req, resp, sess);
                    return;
                }

                // Media & Stand & Presets
                if (method == "GET" && path == "/api/presets")
                {
                    WriteJson(resp, 200, new Dictionary<string, object> { { "presets", LoadPresets() } });
                    return;
                }
                if (method == "POST" && path == "/api/presets/custom")
                {
                    Dictionary<string, object> body = ReadJsonBody(req);
                    CustomPresetEntry cp = new CustomPresetEntry();
                    cp.Id = JsonUtil.GetString(body, "id", "");
                    cp.Title = JsonUtil.GetString(body, "title", "");
                    cp.Code = JsonUtil.GetString(body, "code", "CUSTOM");
                    cp.Category = JsonUtil.GetString(body, "category", "detectors");
                    cp.Description = JsonUtil.GetString(body, "description", "");
                    cp.Kind = JsonUtil.GetString(body, "kind", "video");
                    cp.PlayAudio = JsonUtil.GetBool(body, "playAudio", cp.Kind == "audio");

                    List<string> fPaths = ReadStringList(body, "filePaths");
                    string singleFp = JsonUtil.GetString(body, "filePath", "");
                    if (!string.IsNullOrEmpty(singleFp) && !fPaths.Contains(singleFp)) fPaths.Add(singleFp);
                    string folderP = JsonUtil.GetString(body, "folderPath", "");
                    if (fPaths.Count > 0 || !string.IsNullOrEmpty(folderP))
                    {
                        CustomVariantEntry v = new CustomVariantEntry();
                        v.Label = JsonUtil.GetString(body, "variantLabel", "");
                        if (string.IsNullOrEmpty(v.Label))
                        {
                            v.Label = !string.IsNullOrEmpty(folderP) ? Path.GetFileName(folderP.TrimEnd('\\', '/')) : "Основной";
                        }
                        v.Kind = cp.Kind;
                        v.FilePaths = fPaths;
                        v.FolderPath = folderP;
                        cp.Variants.Add(v);
                    }

                    CustomPresetEntry saved = _configStore.UpsertCustomPreset(cp);
                    WriteJson(resp, 200, new Dictionary<string, object> { { "ok", saved != null }, { "preset", saved }, { "presets", LoadPresets() } });
                    return;
                }
                if (method == "DELETE" && path.StartsWith("/api/presets/custom/"))
                {
                    string pid = Uri.UnescapeDataString(path.Substring("/api/presets/custom/".Length));
                    bool ok = _configStore.DeleteCustomPreset(pid);
                    WriteJson(resp, 200, new Dictionary<string, object> { { "ok", ok }, { "presets", LoadPresets() } });
                    return;
                }
                if (method == "POST" && path == "/api/presets/custom-variant")
                {
                    Dictionary<string, object> body = ReadJsonBody(req);
                    CustomVariantEntry cv = new CustomVariantEntry();
                    cv.PresetId = JsonUtil.GetString(body, "presetId", "");
                    cv.Label = JsonUtil.GetString(body, "label", "");
                    cv.Kind = JsonUtil.GetString(body, "kind", "video");
                    cv.FilePath = JsonUtil.GetString(body, "filePath", "");
                    cv.FilePaths = ReadStringList(body, "filePaths");
                    cv.FolderPath = JsonUtil.GetString(body, "folderPath", "");
                    if (string.IsNullOrEmpty(cv.PresetId) || (cv.FilePaths.Count == 0 && string.IsNullOrEmpty(cv.FilePath) && string.IsNullOrEmpty(cv.FolderPath)))
                    {
                        WriteJson(resp, 400, new Dictionary<string, object> { { "ok", false }, { "error", "Укажите детектор и выберите файлы или папку" } });
                        return;
                    }
                    CustomVariantEntry saved = _configStore.AddCustomVariant(cv);
                    WriteJson(resp, 200, new Dictionary<string, object> { { "ok", saved != null }, { "variant", saved }, { "presets", LoadPresets() } });
                    return;
                }
                if (method == "DELETE" && path.StartsWith("/api/presets/custom-variant/"))
                {
                    string tail = path.Substring("/api/presets/custom-variant/".Length);
                    string[] parts = tail.Split('/');
                    string pid = parts.Length >= 2 ? Uri.UnescapeDataString(parts[0]) : "";
                    string vid = parts.Length >= 2 ? Uri.UnescapeDataString(parts[1]) : Uri.UnescapeDataString(parts[0]);
                    bool ok = _configStore.DeleteCustomVariant(pid, vid);
                    WriteJson(resp, 200, new Dictionary<string, object> { { "ok", ok }, { "presets", LoadPresets() } });
                    return;
                }
                if (method == "POST" && path == "/api/presets/favorite")
                {
                    Dictionary<string, object> body = ReadJsonBody(req);
                    string pid = JsonUtil.GetString(body, "presetId", "");
                    string vid = JsonUtil.GetString(body, "variantId", "");
                    if (string.IsNullOrEmpty(pid))
                    {
                        WriteJson(resp, 400, new Dictionary<string, object> { { "ok", false }, { "error", "Не указан детектор" } });
                        return;
                    }
                    _configStore.SetFavoriteVariant(pid, vid);
                    AppLogger.Info("Presets", "Избранное для " + pid + ": " + (string.IsNullOrEmpty(vid) ? "(по умолчанию)" : vid));
                    WriteJson(resp, 200, new Dictionary<string, object> { { "ok", true }, { "presets", LoadPresets() } });
                    return;
                }
                if (method == "GET" && path == "/api/lpr/catalog")
                {
                    WriteJson(resp, 200, LoadLprCatalog());
                    return;
                }
                if (method == "GET" && path == "/api/media/tree")
                {
                    WriteJson(resp, 200, new Dictionary<string, object> { { "roots", _configStore.GetSnapshot().MediaRoots }, { "tree", _mediaLibrary.GetTree() } });
                    return;
                }
                if (method == "POST" && path == "/api/media/roots/add")
                {
                    Dictionary<string, object> body = ReadJsonBody(req);
                    string rootPath = JsonUtil.GetString(body, "path", "");
                    bool ok = _configStore.AddMediaRoot(rootPath);
                    if (ok) _mediaLibrary.Rescan(_configStore.GetSnapshot().MediaRoots);
                    WriteJson(resp, ok ? 200 : 400, new Dictionary<string, object> { { "ok", ok }, { "roots", _configStore.GetSnapshot().MediaRoots }, { "tree", _mediaLibrary.GetTree() } });
                    return;
                }
                if (method == "POST" && path == "/api/media/roots/remove")
                {
                    Dictionary<string, object> body = ReadJsonBody(req);
                    string rootPath = JsonUtil.GetString(body, "path", "");
                    bool ok = _configStore.RemoveMediaRoot(rootPath);
                    _mediaLibrary.Rescan(_configStore.GetSnapshot().MediaRoots);
                    WriteJson(resp, 200, new Dictionary<string, object> { { "ok", ok }, { "roots", _configStore.GetSnapshot().MediaRoots }, { "tree", _mediaLibrary.GetTree() } });
                    return;
                }
                if (method == "POST" && path == "/api/media/rescan")
                {
                    _mediaLibrary.Rescan(_configStore.GetSnapshot().MediaRoots);
                    WriteJson(resp, 200, new Dictionary<string, object> { { "ok", true }, { "roots", _configStore.GetSnapshot().MediaRoots }, { "tree", _mediaLibrary.GetTree() } });
                    return;
                }
                if (method == "GET" && path == "/api/stand/state")
                {
                    WriteJson(resp, 200, new Dictionary<string, object> { { "state", sess.GetStandStateSnapshot() }, { "items", sess.GetStandItemsSnapshot() } });
                    return;
                }
                if (method == "POST" && path == "/api/stand/command")
                {
                    Dictionary<string, object> body = ReadJsonBody(req);
                    string act = JsonUtil.GetString(body, "action", "");
                    string pid = JsonUtil.GetString(body, "presetId", "");
                    HandleStandCommand(sess, body);
                    if (act == "launch_preset" || act == "launch_lpr" || act == "play" || act == "pause" || act == "toggle_pause" || act == "stop" || act == "next" || act == "prev" || act == "black")
                    {
                        AppLogger.Info("Stand", (sess.IsDefault ? "" : ("[" + sess.Id + "] ")) + "Команда стенда: " + act + (string.IsNullOrEmpty(pid) ? "" : " (" + pid + ")"));
                    }
                    WriteJson(resp, 200, new Dictionary<string, object> { { "ok", true }, { "state", sess.GetStandStateSnapshot() }, { "items", sess.GetStandItemsSnapshot() } });
                    return;
                }

                WriteJson(resp, 404, new Dictionary<string, object> { { "error", "Not found" } });
            }
            catch (HttpListenerException)
            {
                // Client disconnected mid-request/response
            }
            catch (Exception ex)
            {
                AppLogger.Error("LocalServer", "Ошибка HTTP-запроса " + path + ": " + ex.Message);
                try { WriteJson(resp, 500, new Dictionary<string, object> { { "error", ex.Message } }); }
                catch { }
            }
        }

        private static List<Dictionary<string, object>> ReadRuleRows(Dictionary<string, object> body)
        {
            List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
            if (body != null && body.ContainsKey("rows"))
            {
                System.Collections.IList rArr = JsonUtil.AsIList(body["rows"]);
                if (rArr != null)
                {
                    foreach (object ro in rArr)
                    {
                        Dictionary<string, object> rd = JsonUtil.AsDict(ro);
                        if (rd != null) rows.Add(rd);
                    }
                }
            }
            return rows;
        }

        private static void SafeDeleteDir(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return;
            try
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
            catch
            {
            }
        }

        private void HandlePcapUpload(HttpListenerRequest req, HttpListenerResponse resp, ClientSession sess)
        {
            const long maxBytes = 250L * 1024L * 1024L;
            if (req.ContentLength64 > maxBytes)
            {
                WriteJson(resp, 413, new Dictionary<string, object> { { "ok", false }, { "error", "Файл превышает лимит 250 МБ" } });
                return;
            }

            string rawName = req.QueryString["name"] ?? "capture.pcapng";
            try { rawName = Uri.UnescapeDataString(rawName); } catch { }
            string safeName = Path.GetFileName(rawName);
            if (!string.IsNullOrEmpty(safeName))
            {
                foreach (char bad in Path.GetInvalidFileNameChars())
                {
                    safeName = safeName.Replace(bad, '_');
                }
            }
            if (string.IsNullOrEmpty(safeName)) safeName = "capture.pcapng";
            string ext = Path.GetExtension(safeName).ToLowerInvariant();
            if (ext != ".pcapng" && ext != ".pcap")
            {
                safeName += ".pcapng";
            }

            string tempDir = Path.Combine(Path.GetTempPath(), "ART_Spot_Upload_" + Guid.NewGuid().ToString("N"));
            string tempFile = Path.Combine(tempDir, safeName);

            try
            {
                Directory.CreateDirectory(tempDir);
                long totalRead = 0;
                byte[] buf = new byte[65536];
                using (FileStream fs = new FileStream(tempFile, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    while (true)
                    {
                        int n = req.InputStream.Read(buf, 0, buf.Length);
                        if (n <= 0) break;
                        totalRead += n;
                        if (totalRead > maxBytes)
                        {
                            WriteJson(resp, 413, new Dictionary<string, object> { { "ok", false }, { "error", "Файл превышает лимит 250 МБ" } });
                            return;
                        }
                        fs.Write(buf, 0, n);
                    }
                }

                Dictionary<string, object> res = sess.CheckSuite.ImportPcapFiles(new List<string> { tempFile });
                bool pcapOk = res.ContainsKey("ok") && Convert.ToBoolean(res["ok"]);
                int pcapCount = res.ContainsKey("eventsAdded") ? Convert.ToInt32(res["eventsAdded"]) : (res.ContainsKey("count") ? Convert.ToInt32(res["count"]) : 0);
                if (pcapOk)
                {
                    AppLogger.Info("PcapUpload", "[" + sess.Id + "] Загружен " + safeName + " (" + totalRead + " байт), событий: " + pcapCount);
                }
                else
                {
                    string err = res.ContainsKey("error") ? Convert.ToString(res["error"]) : "ошибка разбора";
                    AppLogger.Warn("PcapUpload", "[" + sess.Id + "] Ошибка разбора " + safeName + ": " + err);
                }
                WriteJson(resp, 200, res);
            }
            finally
            {
                SafeDeleteDir(tempDir);
            }
        }

        private void HandleLprProofDownload(HttpListenerRequest req, HttpListenerResponse resp, ClientSession sess)
        {
            Dictionary<string, object> body = ReadJsonBody(req);
            string eventId = JsonUtil.GetString(body, "eventId", "");
            string modelInfo = JsonUtil.GetString(body, "modelInfo", "");
            string jiraComment = JsonUtil.GetString(body, "jiraComment", "");

            string tempRoot = Path.Combine(Path.GetTempPath(), "ART_Spot_Proof_" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(tempRoot);
                string outDir = sess.CheckSuite.SaveLprProofPack(eventId, modelInfo, jiraComment, tempRoot);
                if (string.IsNullOrEmpty(outDir) || !Directory.Exists(outDir))
                {
                    WriteJson(resp, 404, new Dictionary<string, object> { { "ok", false }, { "error", "Событие не найдено" } });
                    return;
                }
                SendFolderAsZip(resp, tempRoot, outDir);
                AppLogger.Info("Proof", "[" + sess.Id + "] Скачан LPR-пруф ZIP (" + Path.GetFileName(outDir.TrimEnd('\\', '/')) + ")");
            }
            finally
            {
                SafeDeleteDir(tempRoot);
            }
        }

        private void HandleRuleProofDownload(HttpListenerRequest req, HttpListenerResponse resp, ClientSession sess)
        {
            Dictionary<string, object> body = ReadJsonBody(req);
            string modelInfo = JsonUtil.GetString(body, "modelInfo", "");
            string jiraComment = JsonUtil.GetString(body, "jiraComment", "");
            List<Dictionary<string, object>> rows = ReadRuleRows(body);
            List<string> eventIds = ReadStringList(body, "eventIds");

            string tempRoot = Path.Combine(Path.GetTempPath(), "ART_Spot_Proof_" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(tempRoot);
                string outDir = sess.CheckSuite.SaveRuleProofPack(modelInfo, rows, eventIds, jiraComment, tempRoot);
                if (string.IsNullOrEmpty(outDir) || !Directory.Exists(outDir))
                {
                    WriteJson(resp, 404, new Dictionary<string, object> { { "ok", false }, { "error", "Не удалось сформировать архив пруфов" } });
                    return;
                }
                SendFolderAsZip(resp, tempRoot, outDir);
                AppLogger.Info("Proof", "[" + sess.Id + "] Скачан Rule-пруф ZIP (" + Path.GetFileName(outDir.TrimEnd('\\', '/')) + ")");
            }
            finally
            {
                SafeDeleteDir(tempRoot);
            }
        }

        private string FindSetupExePath()
        {
            try
            {
                if (string.IsNullOrEmpty(_uiDir)) return "";
                DirectoryInfo parent = Directory.GetParent(_uiDir);
                if (parent == null) return "";
                string p = Path.Combine(Path.Combine(parent.FullName, "dist"), "ART_Spot_Setup.exe");
                return File.Exists(p) ? p : "";
            }
            catch
            {
                return "";
            }
        }

        private void HandleSetupDownload(HttpListenerResponse resp)
        {
            string setupPath = FindSetupExePath();
            if (string.IsNullOrEmpty(setupPath))
            {
                WriteJson(resp, 404, new Dictionary<string, object> { { "ok", false }, { "error", "Установщик ART_Spot_Setup.exe ещё не собран" } });
                return;
            }
            FileInfo fi = new FileInfo(setupPath);
            resp.StatusCode = 200;
            resp.ContentType = "application/octet-stream";
            resp.AddHeader("Content-Disposition", "attachment; filename=\"ART_Spot_Setup.exe\"");
            resp.ContentLength64 = fi.Length;
            bool completed = false;
            try
            {
                using (FileStream fs = new FileStream(setupPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    byte[] buf = new byte[65536];
                    while (true)
                    {
                        int n = fs.Read(buf, 0, buf.Length);
                        if (n <= 0) break;
                        resp.OutputStream.Write(buf, 0, n);
                    }
                }
                completed = true;
            }
            catch (HttpListenerException) { }
            catch (IOException) { }
            try { resp.OutputStream.Close(); } catch { }
            if (completed)
            {
                AppLogger.Info("Setup", "Скачан установщик ART_Spot_Setup.exe (" + fi.Length + " байт)");
            }
        }

        private static void SendFolderAsZip(HttpListenerResponse resp, string tempRoot, string proofDir)
        {
            string folderName = Path.GetFileName(proofDir.TrimEnd('\\', '/'));
            if (string.IsNullOrEmpty(folderName)) folderName = "ART_Spot_Proof";
            string zipName = folderName + ".zip";
            string zipPath = Path.Combine(tempRoot, zipName);
            ZipFile.CreateFromDirectory(proofDir, zipPath, CompressionLevel.Fastest, true);

            byte[] zipBytes = File.ReadAllBytes(zipPath);
            string asciiName = ToAsciiFileName(zipName);
            resp.StatusCode = 200;
            resp.ContentType = "application/zip";
            resp.AddHeader("Content-Disposition", "attachment; filename=\"" + asciiName + "\"; filename*=UTF-8''" + Uri.EscapeDataString(zipName));
            resp.AddHeader("X-Proof-Filename", asciiName);
            resp.ContentLength64 = zipBytes.Length;
            try
            {
                resp.OutputStream.Write(zipBytes, 0, zipBytes.Length);
            }
            catch (HttpListenerException) { }
            catch (IOException) { }
            try { resp.OutputStream.Close(); } catch { }
        }

        private static string ToAsciiFileName(string name)
        {
            StringBuilder sb = new StringBuilder();
            foreach (char c in name ?? "")
            {
                if (c >= 32 && c < 127 && c != '"' && c != '\\' && c != '/') sb.Append(c);
                else sb.Append('_');
            }
            string res = sb.ToString();
            return string.IsNullOrEmpty(res) ? "proof.zip" : res;
        }

        private bool StepPresetVariantLocked(ClientSession sess, int delta)
        {
            if (string.IsNullOrEmpty(sess.StandState.ActivePresetId)) return false;
            List<DetectorPreset> presets = LoadPresets();
            DetectorPreset chosen = null;
            foreach (DetectorPreset p in presets)
            {
                if (string.Equals(p.Id, sess.StandState.ActivePresetId, StringComparison.OrdinalIgnoreCase))
                {
                    chosen = p;
                    break;
                }
            }
            if (chosen == null || chosen.Variants == null) return false;
            List<PresetVariant> avail = new List<PresetVariant>();
            foreach (PresetVariant v in chosen.Variants)
            {
                if (v != null && v.Available) avail.Add(v);
            }
            if (avail.Count <= 1) return false;

            int curIdx = 0;
            for (int i = 0; i < avail.Count; i++)
            {
                if (string.Equals(avail[i].Id, sess.StandState.ActiveVariantId, StringComparison.OrdinalIgnoreCase))
                {
                    curIdx = i;
                    break;
                }
            }
            int nextIdx = (curIdx + delta + avail.Count) % avail.Count;
            bool wasPaused = sess.StandState.Paused;
            LaunchPresetLocked(sess, chosen.Id, avail[nextIdx].Id);
            sess.StandState.Paused = wasPaused;
            sess.StandState.AnimSeq++;
            return true;
        }

        private void HandleStandCommand(ClientSession sess, Dictionary<string, object> body)
        {
            string action = JsonUtil.GetString(body, "action", "");
            StandState snapToBroadcast;
            bool persistTiming = false;
            double savedSlide = 5.0;
            double savedGap = 2.0;

            lock (sess.StandLock)
            {
                if (body.ContainsKey("slideDurationSec"))
                {
                    double sd;
                    if (double.TryParse(Convert.ToString(body["slideDurationSec"], System.Globalization.CultureInfo.InvariantCulture), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out sd) && sd >= 0.5)
                    {
                        sess.StandState.SlideDurationSec = sd;
                        if (sess.StandState.ActiveKind != "lpr_animator")
                        {
                            sess.UserSlideDurationSec = sd;
                            persistTiming = true;
                        }
                    }
                }
                if (body.ContainsKey("blackGapSec"))
                {
                    double bg;
                    if (double.TryParse(Convert.ToString(body["blackGapSec"], System.Globalization.CultureInfo.InvariantCulture), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out bg) && bg >= 0)
                    {
                        sess.StandState.BlackGapSec = bg;
                        if (sess.StandState.ActiveKind != "lpr_animator")
                        {
                            sess.UserBlackGapSec = bg;
                            persistTiming = true;
                        }
                    }
                }
                savedSlide = sess.UserSlideDurationSec;
                savedGap = sess.UserBlackGapSec;
                if (body.ContainsKey("loopVideo")) sess.StandState.LoopVideo = JsonUtil.GetBool(body, "loopVideo", true);
                if (body.ContainsKey("showOverlayLabel")) sess.StandState.ShowOverlayLabel = JsonUtil.GetBool(body, "showOverlayLabel", false);

                if (action == "launch_preset")
                {
                    string presetId = JsonUtil.GetString(body, "presetId", "");
                    string variantId = JsonUtil.GetString(body, "variantId", "");
                    LaunchPresetLocked(sess, presetId, variantId);
                }
                else if (action == "launch_lpr")
                {
                    ApplyLprOptionsLocked(sess, body, true);
                }
                else if (action == "set_lpr_options")
                {
                    ApplyLprOptionsLocked(sess, body, false);
                }
                else if (action == "select_folder")
                {
                    string folderId = JsonUtil.GetString(body, "folderId", "");
                    MediaFolderNode node = _mediaLibrary.GetFolder(folderId);
                    sess.StandItems = _mediaLibrary.GetFolderFlatItems(folderId);
                    sess.StandState.ActiveFolderId = folderId;
                    sess.StandState.ActiveFolderName = node != null ? node.Name : "";
                    sess.StandState.ActivePresetId = "";
                    sess.StandState.ActiveVariantId = "";
                    sess.StandState.ActivePresetTitle = node != null ? node.Name : "";
                    sess.StandState.ActiveKind = "slideshow";
                    sess.StandState.SlideDurationSec = sess.UserSlideDurationSec;
                    sess.StandState.BlackGapSec = sess.UserBlackGapSec;
                    sess.StandState.TotalItems = sess.StandItems.Count;
                    sess.StandState.AutoPlay = false;
                    sess.StandState.Paused = false;
                    if (sess.StandItems.Count > 0)
                    {
                        sess.StandState.CurrentIndex = 0;
                        sess.StandState.CurrentItem = sess.StandItems[0];
                        sess.StandState.Mode = "show";
                        if (sess.StandItems[0].Kind == "video") sess.StandState.ActiveKind = "video";
                        else if (sess.StandItems[0].Kind == "audio") sess.StandState.ActiveKind = "audio";
                        sess.StandState.AllowAudio = (sess.StandItems[0].Kind == "audio");
                    }
                    else
                    {
                        sess.StandState.CurrentIndex = -1;
                        sess.StandState.CurrentItem = null;
                        sess.StandState.Mode = "idle";
                        sess.StandState.AllowAudio = false;
                    }
                    sess.StandPhaseEnteredAt = DateTime.UtcNow;
                }
                else if (action == "goto")
                {
                    int idx = JsonUtil.GetInt(body, "index", 0);
                    string itemId = JsonUtil.GetString(body, "itemId", "");
                    if (!string.IsNullOrEmpty(itemId))
                    {
                        for (int i = 0; i < sess.StandItems.Count; i++)
                        {
                            if (sess.StandItems[i].Id == itemId) { idx = i; break; }
                        }
                    }
                    if (sess.StandItems.Count > 0)
                    {
                        idx = Math.Max(0, Math.Min(sess.StandItems.Count - 1, idx));
                        sess.StandState.CurrentIndex = idx;
                        sess.StandState.CurrentItem = sess.StandItems[idx];
                        sess.StandState.Mode = "show";
                        sess.StandState.AnimSeq++;
                        sess.StandPhaseEnteredAt = DateTime.UtcNow;
                    }
                }
                else if (action == "next")
                {
                    if (sess.StandItems.Count > 1)
                    {
                        int idx = (sess.StandState.CurrentIndex + 1) % sess.StandItems.Count;
                        sess.StandState.CurrentIndex = idx;
                        sess.StandState.CurrentItem = sess.StandItems[idx];
                        sess.StandState.Mode = "show";
                        sess.StandState.AnimSeq++;
                        sess.StandPhaseEnteredAt = DateTime.UtcNow;
                    }
                    else if (!StepPresetVariantLocked(sess, 1) && sess.StandItems.Count > 0)
                    {
                        sess.StandState.Mode = "show";
                        sess.StandState.AnimSeq++;
                        sess.StandPhaseEnteredAt = DateTime.UtcNow;
                    }
                }
                else if (action == "prev")
                {
                    if (sess.StandItems.Count > 1)
                    {
                        int idx = (sess.StandState.CurrentIndex - 1 + sess.StandItems.Count) % sess.StandItems.Count;
                        sess.StandState.CurrentIndex = idx;
                        sess.StandState.CurrentItem = sess.StandItems[idx];
                        sess.StandState.Mode = "show";
                        sess.StandState.AnimSeq++;
                        sess.StandPhaseEnteredAt = DateTime.UtcNow;
                    }
                    else if (!StepPresetVariantLocked(sess, -1) && sess.StandItems.Count > 0)
                    {
                        sess.StandState.Mode = "show";
                        sess.StandState.AnimSeq++;
                        sess.StandPhaseEnteredAt = DateTime.UtcNow;
                    }
                }
                else if (action == "play")
                {
                    if (sess.StandItems.Count > 0)
                    {
                        if (sess.StandState.CurrentIndex < 0) sess.StandState.CurrentIndex = 0;
                        sess.StandState.CurrentItem = sess.StandItems[sess.StandState.CurrentIndex];
                        bool wasIdleOrRestart = (sess.StandState.Mode != "show") || (!sess.StandState.Paused && sess.StandState.ActiveKind == "lpr_animator");
                        sess.StandState.Mode = "show";
                        sess.StandState.AutoPlay = true;
                        sess.StandState.Paused = false;
                        if (wasIdleOrRestart) sess.StandState.AnimSeq++;
                        sess.StandPhaseEnteredAt = DateTime.UtcNow;
                    }
                }
                else if (action == "pause")
                {
                    if (sess.StandState.Mode != "idle")
                    {
                        sess.StandState.Paused = true;
                        sess.StandPhaseEnteredAt = DateTime.UtcNow;
                    }
                }
                else if (action == "toggle_pause")
                {
                    if (sess.StandState.Mode != "idle")
                    {
                        sess.StandState.Paused = !sess.StandState.Paused;
                        sess.StandPhaseEnteredAt = DateTime.UtcNow;
                    }
                }
                else if (action == "black")
                {
                    sess.StandState.AutoPlay = false;
                    sess.StandState.Paused = false;
                    sess.StandState.Mode = "black";
                    sess.StandPhaseEnteredAt = DateTime.UtcNow;
                }
                else if (action == "stop")
                {
                    sess.StandState.AutoPlay = false;
                    sess.StandState.Paused = false;
                    sess.StandState.Mode = "idle";
                    sess.StandPhaseEnteredAt = DateTime.UtcNow;
                }
                else if (action == "start_run")
                {
                    sess.StandState.RunActive = true;
                    sess.StandState.RunId = "run_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
                }
                else if (action == "stop_run")
                {
                    sess.StandState.RunActive = false;
                }
                else if (action == "update_expected")
                {
                    string lbl = JsonUtil.GetString(body, "expectedLabel", "");
                    if (sess.StandState.CurrentItem != null)
                    {
                        sess.StandState.CurrentItem.ExpectedLabel = lbl;
                    }
                }

                sess.StandState.UpdatedMs = DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;
                snapToBroadcast = CloneStandState(sess.StandState);
            }

            if (persistTiming && sess.IsDefault)
            {
                _configStore.UpdateStandPrefs(savedSlide, savedGap, null, null, null, null, null, null, null);
            }

            sess.BroadcastSse("stand_state", snapToBroadcast);
        }

        private void StandTimerLoop()
        {
            while (_running)
            {
                Thread.Sleep(200);
                List<ClientSession> snapshot;
                lock (_sessionsLock)
                {
                    snapshot = new List<ClientSession>(_sessions.Values);
                }

                foreach (ClientSession sess in snapshot)
                {
                    StandState toBroadcast = null;
                    lock (sess.StandLock)
                    {
                        if (!sess.StandState.AutoPlay || sess.StandState.Paused || sess.StandItems.Count == 0) continue;
                        double elapsed = (DateTime.UtcNow - sess.StandPhaseEnteredAt).TotalSeconds;

                        if (sess.StandState.Mode == "show" && sess.StandState.CurrentItem != null)
                        {
                            if (sess.StandState.ActiveKind == "lpr_animator")
                            {
                                if (sess.StandState.LprAnimMode != "static" && elapsed >= sess.StandState.LprAnimDurationSec)
                                {
                                    if (sess.StandState.BlackGapSec > 0.05)
                                    {
                                        sess.StandState.Mode = "black";
                                        sess.StandPhaseEnteredAt = DateTime.UtcNow;
                                    }
                                    else
                                    {
                                        AdvanceStandItemLocked(sess);
                                    }
                                    sess.StandState.UpdatedMs = DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;
                                    toBroadcast = CloneStandState(sess.StandState);
                                }
                                else if (sess.StandState.LprAnimMode == "static" && !sess.StandState.LprLoopSingle && elapsed >= sess.StandState.SlideDurationSec)
                                {
                                    if (sess.StandState.BlackGapSec > 0.05)
                                    {
                                        sess.StandState.Mode = "black";
                                        sess.StandPhaseEnteredAt = DateTime.UtcNow;
                                    }
                                    else
                                    {
                                        AdvanceStandItemLocked(sess);
                                    }
                                    sess.StandState.UpdatedMs = DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;
                                    toBroadcast = CloneStandState(sess.StandState);
                                }
                            }
                            else if (sess.StandState.CurrentItem.Kind != "video" && elapsed >= sess.StandState.SlideDurationSec)
                            {
                                if (sess.StandState.BlackGapSec > 0.05)
                                {
                                    sess.StandState.Mode = "black";
                                    sess.StandPhaseEnteredAt = DateTime.UtcNow;
                                }
                                else
                                {
                                    AdvanceStandItemLocked(sess);
                                }
                                sess.StandState.UpdatedMs = DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;
                                toBroadcast = CloneStandState(sess.StandState);
                            }
                        }
                        else if (sess.StandState.Mode == "black")
                        {
                            double gap = sess.StandState.ActiveKind == "lpr_animator" ? 0.45 : sess.StandState.BlackGapSec;
                            if (elapsed >= gap)
                            {
                                AdvanceStandItemLocked(sess);
                                sess.StandState.UpdatedMs = DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;
                                toBroadcast = CloneStandState(sess.StandState);
                            }
                        }
                    }

                    if (toBroadcast != null)
                    {
                        sess.BroadcastSse("stand_state", toBroadcast);
                    }
                }

                if ((DateTime.UtcNow - _lastReapUtc).TotalSeconds >= 60)
                {
                    _lastReapUtc = DateTime.UtcNow;
                    ReapIdleSessions();
                }
            }
        }

        private void ReapIdleSessions()
        {
            List<ClientSession> expired = new List<ClientSession>();
            lock (_sessionsLock)
            {
                foreach (KeyValuePair<string, ClientSession> kv in _sessions)
                {
                    ClientSession s = kv.Value;
                    if (s.IsDefault) continue;
                    if (s.GetSseClientCount() > 0) continue;
                    if ((DateTime.UtcNow - s.LastAccessUtc).TotalMinutes >= 30.0)
                    {
                        expired.Add(s);
                    }
                }
                foreach (ClientSession s in expired)
                {
                    _sessions.Remove(s.Id);
                }
            }
            foreach (ClientSession s in expired)
            {
                try { s.Dispose(); } catch { }
                AppLogger.Info("Session", "Закрыта неактивная сессия " + s.Id);
            }
        }

        private void AdvanceStandItemLocked(ClientSession sess)
        {
            if (sess.StandState.ActiveKind == "lpr_animator")
            {
                if (sess.StandItems.Count == 0) return;
                if (sess.StandState.LprLoopSingle)
                {
                    int cur = sess.StandState.CurrentIndex >= 0 ? sess.StandState.CurrentIndex : 0;
                    sess.StandState.CurrentIndex = cur;
                    sess.StandState.CurrentItem = sess.StandItems[cur];
                    sess.StandState.Mode = "show";
                    sess.StandState.AnimSeq++;
                    sess.StandPhaseEnteredAt = DateTime.UtcNow;
                    return;
                }
                int nextLpr = (sess.StandState.CurrentIndex + 1) % sess.StandItems.Count;
                sess.StandState.CurrentIndex = nextLpr;
                sess.StandState.CurrentItem = sess.StandItems[nextLpr];
                sess.StandState.Mode = "show";
                sess.StandState.AnimSeq++;
                sess.StandPhaseEnteredAt = DateTime.UtcNow;
                return;
            }

            if (sess.StandItems.Count == 0) return;

            if (sess.StandState.ActiveKind == "audio" && sess.StandItems.Count > 1)
            {
                int nextAud = (sess.StandState.CurrentIndex + 1) % sess.StandItems.Count;
                sess.StandState.CurrentIndex = nextAud;
                sess.StandState.CurrentItem = sess.StandItems[nextAud];
                sess.StandState.Mode = "show";
                sess.StandPhaseEnteredAt = DateTime.UtcNow;
                return;
            }

            int nextIdx = sess.StandState.CurrentIndex + 1;
            if (nextIdx >= sess.StandItems.Count)
            {
                nextIdx = 0;
            }
            sess.StandState.CurrentIndex = nextIdx;
            sess.StandState.CurrentItem = sess.StandItems[nextIdx];
            sess.StandState.Mode = "show";
            sess.StandPhaseEnteredAt = DateTime.UtcNow;
        }

        private static List<string> ReadStringList(Dictionary<string, object> body, string key)
        {
            List<string> res = new List<string>();
            if (body == null || !body.ContainsKey(key)) return res;
            System.Collections.IList arr = JsonUtil.AsIList(body[key]);
            if (arr != null)
            {
                foreach (object o in arr)
                {
                    if (o == null) continue;
                    string s = Convert.ToString(o).Trim();
                    if (!string.IsNullOrEmpty(s) && !res.Contains(s)) res.Add(s);
                }
            }
            return res;
        }

        private List<MediaItem> ResolveCustomVariantItems(CustomVariantEntry cv)
        {
            List<MediaItem> items = new List<MediaItem>();
            if (cv == null) return items;
            if (!string.IsNullOrEmpty(cv.FolderPath))
            {
                items.AddRange(_mediaLibrary.GetExternalFolderItems(cv.FolderPath));
            }
            if (cv.FilePaths != null)
            {
                foreach (string fp in cv.FilePaths)
                {
                    MediaItem m = _mediaLibrary.RegisterExternalFile(fp);
                    if (m != null) items.Add(m);
                }
            }
            if (items.Count == 0 && !string.IsNullOrEmpty(cv.FilePath))
            {
                MediaItem m = _mediaLibrary.RegisterExternalFile(cv.FilePath);
                if (m != null) items.Add(m);
            }
            return items;
        }

        private List<DetectorPreset> LoadPresets()
        {
            List<DetectorPreset> presets = new List<DetectorPreset>();
            if (!string.IsNullOrEmpty(_bundledMediaDir))
            {
                string jsonPath = Path.Combine(_bundledMediaDir, "presets.json");
                if (File.Exists(jsonPath))
                {
                    try
                    {
                        string raw = File.ReadAllText(jsonPath, Encoding.UTF8);
                        Dictionary<string, object> root = JsonUtil.AsDict(JsonUtil.DeserializeObj(raw));
                        if (root != null && root.ContainsKey("presets"))
                        {
                            presets = JsonUtil.Deserialize<List<DetectorPreset>>(JsonUtil.Serialize(root["presets"]));
                        }
                    }
                    catch
                    {
                        presets = new List<DetectorPreset>();
                    }
                }
            }
            if (presets == null) presets = new List<DetectorPreset>();

            AppConfig cfg = _configStore.GetSnapshot();
            Dictionary<string, DetectorPreset> byId = new Dictionary<string, DetectorPreset>(StringComparer.OrdinalIgnoreCase);

            foreach (DetectorPreset p in presets)
            {
                p.PlayAudio = (string.Equals(p.Kind, "audio", StringComparison.OrdinalIgnoreCase) || string.Equals(p.Id, "rsd", StringComparison.OrdinalIgnoreCase));
                if (p.Variants == null) p.Variants = new List<PresetVariant>();
                foreach (PresetVariant v in p.Variants)
                {
                    if (!string.IsNullOrEmpty(v.Path))
                    {
                        MediaItem m = _mediaLibrary.GetBundledFile(v.Path);
                        v.Available = (m != null);
                        v.ItemCount = m != null ? 1 : 0;
                    }
                    else if (!string.IsNullOrEmpty(v.Folder))
                    {
                        List<MediaItem> items = _mediaLibrary.GetBundledFolderItems(v.Folder);
                        v.Available = items.Count > 0;
                        v.ItemCount = items.Count;
                    }
                }
                if (!string.IsNullOrEmpty(p.Id)) byId[p.Id] = p;
            }

            // Merge custom variants attached to built-in presets
            if (cfg.CustomVariants != null)
            {
                foreach (CustomVariantEntry cv in cfg.CustomVariants)
                {
                    DetectorPreset target;
                    if (!byId.TryGetValue(cv.PresetId ?? "", out target)) continue;
                    List<MediaItem> items = ResolveCustomVariantItems(cv);
                    PresetVariant pv = new PresetVariant();
                    pv.Id = cv.Id;
                    pv.Label = cv.Label;
                    pv.Kind = string.IsNullOrEmpty(cv.Kind) ? target.Kind : cv.Kind;
                    pv.Path = cv.FilePath;
                    pv.Folder = cv.FolderPath;
                    pv.ItemCount = items.Count;
                    pv.Available = items.Count > 0;
                    pv.IsCustom = true;
                    target.Variants.Add(pv);
                }
            }

            // Append user-created custom presets
            if (cfg.CustomPresets != null)
            {
                foreach (CustomPresetEntry cp in cfg.CustomPresets)
                {
                    DetectorPreset dp = new DetectorPreset();
                    dp.Id = cp.Id;
                    dp.Category = string.IsNullOrEmpty(cp.Category) ? "detectors" : cp.Category;
                    dp.Code = string.IsNullOrEmpty(cp.Code) ? "CUSTOM" : cp.Code;
                    dp.Title = cp.Title;
                    dp.Description = cp.Description;
                    dp.Kind = string.IsNullOrEmpty(cp.Kind) ? "video" : cp.Kind;
                    dp.IsCustom = true;
                    dp.PlayAudio = cp.PlayAudio || string.Equals(dp.Kind, "audio", StringComparison.OrdinalIgnoreCase);

                    if (cp.Variants != null)
                    {
                        foreach (CustomVariantEntry cv in cp.Variants)
                        {
                            List<MediaItem> items = ResolveCustomVariantItems(cv);
                            PresetVariant pv = new PresetVariant();
                            pv.Id = cv.Id;
                            pv.Label = cv.Label;
                            pv.Kind = string.IsNullOrEmpty(cv.Kind) ? dp.Kind : cv.Kind;
                            pv.Path = cv.FilePath;
                            pv.Folder = cv.FolderPath;
                            pv.ItemCount = items.Count;
                            pv.Available = items.Count > 0;
                            pv.IsCustom = true;
                            dp.Variants.Add(pv);
                        }
                    }
                    presets.Add(dp);
                }
            }

            // Apply saved favorite variant per preset (fallback to first available)
            foreach (DetectorPreset p in presets)
            {
                if (p.Variants == null || p.Variants.Count == 0) continue;
                string favId = "";
                if (cfg.FavoriteVariants != null && !string.IsNullOrEmpty(p.Id))
                {
                    cfg.FavoriteVariants.TryGetValue(p.Id, out favId);
                }
                PresetVariant favVar = null;
                if (!string.IsNullOrEmpty(favId))
                {
                    foreach (PresetVariant v in p.Variants)
                    {
                        if (v != null && string.Equals(v.Id, favId, StringComparison.OrdinalIgnoreCase) && v.Available)
                        {
                            favVar = v;
                            break;
                        }
                    }
                }
                if (favVar == null)
                {
                    foreach (PresetVariant v in p.Variants)
                    {
                        if (v != null && v.Available) { favVar = v; break; }
                    }
                }
                if (favVar == null) favVar = p.Variants[0];
                foreach (PresetVariant v in p.Variants)
                {
                    if (v != null) v.IsFavorite = (v == favVar);
                }
            }

            return presets;
        }

        private void LaunchPresetLocked(ClientSession sess, string presetId, string variantId)
        {
            List<DetectorPreset> presets = LoadPresets();
            DetectorPreset chosen = null;
            foreach (DetectorPreset p in presets)
            {
                if (string.Equals(p.Id, presetId, StringComparison.OrdinalIgnoreCase))
                {
                    chosen = p;
                    break;
                }
            }
            if (chosen == null || chosen.Variants == null || chosen.Variants.Count == 0) return;

            PresetVariant chosenVar = chosen.Variants[0];
            foreach (PresetVariant v in chosen.Variants)
            {
                if (v != null && v.IsFavorite) { chosenVar = v; break; }
            }
            if (!string.IsNullOrEmpty(variantId))
            {
                foreach (PresetVariant v in chosen.Variants)
                {
                    if (string.Equals(v.Id, variantId, StringComparison.OrdinalIgnoreCase))
                    {
                        chosenVar = v;
                        break;
                    }
                }
            }

            List<MediaItem> resolved = new List<MediaItem>();
            if (chosen.Id == "lpr" && (chosenVar.Id == "ru_photos" || chosenVar.Id == "all_photos"))
            {
                if (string.IsNullOrEmpty(sess.StandState.LprCountry)) sess.StandState.LprCountry = "ru";
                if (string.IsNullOrEmpty(sess.StandState.LprPlateType)) sess.StandState.LprPlateType = "all";
                sess.StandState.AllowAudio = false;
                LaunchLprLocked(sess, chosen.Title + " — " + chosenVar.Label, chosenVar.Id);
                return;
            }

            if (chosenVar.IsCustom)
            {
                AppConfig cfg = _configStore.GetSnapshot();
                CustomVariantEntry found = null;
                if (cfg.CustomVariants != null)
                {
                    foreach (CustomVariantEntry cv in cfg.CustomVariants)
                    {
                        if (cv.Id == chosenVar.Id) { found = cv; break; }
                    }
                }
                if (found == null && cfg.CustomPresets != null)
                {
                    foreach (CustomPresetEntry cp in cfg.CustomPresets)
                    {
                        if (cp.Variants == null) continue;
                        foreach (CustomVariantEntry cv in cp.Variants)
                        {
                            if (cv.Id == chosenVar.Id) { found = cv; break; }
                        }
                        if (found != null) break;
                    }
                }
                resolved = ResolveCustomVariantItems(found);
            }
            else if (!string.IsNullOrEmpty(chosenVar.Path))
            {
                MediaItem item = _mediaLibrary.GetBundledFile(chosenVar.Path);
                if (item != null) resolved.Add(item);
            }
            else if (!string.IsNullOrEmpty(chosenVar.Folder))
            {
                resolved = _mediaLibrary.GetBundledFolderItems(chosenVar.Folder);
            }

            sess.StandItems = resolved;
            sess.StandState.ActiveFolderId = "";
            sess.StandState.ActiveFolderName = chosen.Title;
            sess.StandState.ActivePresetId = chosen.Id;
            sess.StandState.ActiveVariantId = chosenVar.Id;
            sess.StandState.ActivePresetTitle = chosen.Title + " — " + chosenVar.Label;
            sess.StandState.ActiveKind = string.IsNullOrEmpty(chosenVar.Kind) ? chosen.Kind : chosenVar.Kind;
            sess.StandState.SlideDurationSec = sess.UserSlideDurationSec;
            sess.StandState.BlackGapSec = sess.UserBlackGapSec;
            sess.StandState.AllowAudio = chosen.PlayAudio ||
                                     string.Equals(chosenVar.Kind, "audio", StringComparison.OrdinalIgnoreCase) ||
                                     string.Equals(chosen.Kind, "audio", StringComparison.OrdinalIgnoreCase) ||
                                     string.Equals(chosen.Id, "rsd", StringComparison.OrdinalIgnoreCase);
            sess.StandState.TotalItems = sess.StandItems.Count;
            sess.StandState.Paused = false;

            if (sess.StandItems.Count > 0)
            {
                sess.StandState.CurrentIndex = 0;
                sess.StandState.CurrentItem = sess.StandItems[0];
                sess.StandState.Mode = "show";
            }
            else
            {
                sess.StandState.CurrentIndex = -1;
                sess.StandState.CurrentItem = null;
                sess.StandState.Mode = "idle";
            }

            if (sess.StandState.ActiveKind == "video")
            {
                sess.StandState.LoopVideo = true;
                sess.StandState.AutoPlay = false;
            }
            else if (sess.StandState.ActiveKind == "lpr_animator")
            {
                sess.StandState.AutoPlay = true;
                sess.StandState.SlideDurationSec = sess.StandState.LprAnimDurationSec;
            }
            else if (sess.StandState.ActiveKind == "slideshow")
            {
                sess.StandState.AutoPlay = true;
            }
            else if (sess.StandState.ActiveKind == "audio")
            {
                sess.StandState.LoopVideo = true;
                sess.StandState.AutoPlay = (sess.StandItems.Count > 1);
            }

            sess.StandPhaseEnteredAt = DateTime.UtcNow;
        }

        private LprCatalog LoadLprCatalog()
        {
            LprCatalog cat = new LprCatalog();
            if (string.IsNullOrEmpty(_bundledMediaDir)) return cat;
            string jsonPath = Path.Combine(_bundledMediaDir, "lpr_catalog.json");
            if (!File.Exists(jsonPath)) return cat;

            try
            {
                string raw = File.ReadAllText(jsonPath, Encoding.UTF8);
                cat = JsonUtil.Deserialize<LprCatalog>(raw);
            }
            catch
            {
                return new LprCatalog();
            }

            if (cat == null) return new LprCatalog();
            if (cat.Countries == null) cat.Countries = new List<LprCountryInfo>();
            if (cat.PlateTypes == null) cat.PlateTypes = new List<LprPlateTypeInfo>();
            if (cat.Plates == null) cat.Plates = new List<LprPlateEntry>();

            foreach (LprPlateEntry p in cat.Plates)
            {
                MediaItem m = _mediaLibrary.GetBundledFile(p.RelPath);
                if (m != null) p.MediaId = m.Id;
            }
            return cat;
        }

        private void LaunchLprLocked(ClientSession sess, string title, string variantId)
        {
            sess.StandState.ActiveFolderId = "";
            sess.StandState.ActiveFolderName = "Номера (LPR)";
            sess.StandState.ActivePresetId = "lpr";
            sess.StandState.ActiveVariantId = string.IsNullOrEmpty(variantId) ? (sess.StandState.LprCountry == "ru" ? "ru_photos" : "all_photos") : variantId;
            sess.StandState.ActivePresetTitle = string.IsNullOrEmpty(title) ? "Номера (LPR)" : title;
            sess.StandState.ActiveKind = "lpr_animator";
            sess.StandState.AllowAudio = false;
            sess.StandState.SlideDurationSec = sess.StandState.LprAnimDurationSec;
            sess.StandState.BlackGapSec = 0;
            sess.StandState.Paused = false;

            LprCatalog cat = LoadLprCatalog();
            List<MediaItem> matched = new List<MediaItem>();
            string cid = string.IsNullOrEmpty(sess.StandState.LprCountry) ? "ru" : sess.StandState.LprCountry;
            string ptype = string.IsNullOrEmpty(sess.StandState.LprPlateType) ? "all" : sess.StandState.LprPlateType;
            bool isGroupFilter = cid.StartsWith("group:", StringComparison.OrdinalIgnoreCase);
            string targetGroup = isGroupFilter ? cid.Substring(6) : "";

            string niceCountryTitle = cid;
            foreach (LprCountryInfo ci in cat.Countries)
            {
                if (string.Equals(ci.Id, cid, StringComparison.OrdinalIgnoreCase))
                {
                    niceCountryTitle = ci.Label;
                    break;
                }
            }
            if (!string.IsNullOrEmpty(niceCountryTitle))
            {
                sess.StandState.ActivePresetTitle = "Номера (LPR) — " + niceCountryTitle;
            }

            foreach (LprPlateEntry p in cat.Plates)
            {
                if (string.IsNullOrEmpty(p.MediaId)) continue;
                if (isGroupFilter)
                {
                    if (!string.Equals(p.RegionGroup, targetGroup, StringComparison.OrdinalIgnoreCase)) continue;
                }
                else if (cid != "all" && !string.Equals(p.CountryId, cid, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                if (ptype != "all" && !string.Equals(p.PlateType, ptype, StringComparison.OrdinalIgnoreCase)) continue;
                MediaItem orig = _mediaLibrary.GetItem(p.MediaId);
                if (orig != null)
                {
                    MediaItem clone = new MediaItem();
                    clone.Id = orig.Id;
                    clone.Kind = orig.Kind;
                    clone.Ext = orig.Ext;
                    clone.FolderPath = orig.FolderPath;
                    clone.RelativePath = orig.RelativePath;
                    clone.SizeBytes = orig.SizeBytes;
                    clone.FileName = !string.IsNullOrEmpty(p.Label) ? p.Label : orig.FileName;
                    clone.Name = clone.FileName;
                    clone.ExpectedLabel = clone.FileName;
                    clone.ExpectedType = "plate";
                    matched.Add(clone);
                }
            }

            sess.StandItems = matched;
            sess.StandState.TotalItems = matched.Count;
            if (matched.Count > 0)
            {
                sess.StandState.CurrentIndex = 0;
                sess.StandState.CurrentItem = matched[0];
                sess.StandState.Mode = "show";
                sess.StandState.AutoPlay = (sess.StandState.LprAnimMode != "static" || !sess.StandState.LprLoopSingle);
                sess.StandState.AnimSeq++;
            }
            else
            {
                sess.StandState.CurrentIndex = -1;
                sess.StandState.CurrentItem = null;
                sess.StandState.Mode = "idle";
                sess.StandState.AutoPlay = false;
            }
            sess.StandPhaseEnteredAt = DateTime.UtcNow;
        }

        private void ApplyLprOptionsLocked(ClientSession sess, Dictionary<string, object> body, bool forceLaunch)
        {
            bool reloadList = forceLaunch;
            bool restartAnim = false;

            if (body.ContainsKey("lprCountry"))
            {
                string nc = JsonUtil.GetString(body, "lprCountry", "ru");
                if (!string.Equals(sess.StandState.LprCountry, nc, StringComparison.OrdinalIgnoreCase))
                {
                    sess.StandState.LprCountry = nc;
                    reloadList = true;
                }
            }
            if (body.ContainsKey("lprPlateType"))
            {
                string nt = JsonUtil.GetString(body, "lprPlateType", "all");
                if (!string.Equals(sess.StandState.LprPlateType, nt, StringComparison.OrdinalIgnoreCase))
                {
                    sess.StandState.LprPlateType = nt;
                    reloadList = true;
                }
            }
            if (body.ContainsKey("lprAnimMode"))
            {
                string nm = JsonUtil.GetString(body, "lprAnimMode", "approach");
                if (nm != "approach" && nm != "rotate" && nm != "night_glow" && nm != "static") nm = "approach";
                sess.StandState.LprAnimMode = nm;
                restartAnim = true;
            }
            if (body.ContainsKey("lprAnimDurationSec"))
            {
                double d;
                if (double.TryParse(Convert.ToString(body["lprAnimDurationSec"], System.Globalization.CultureInfo.InvariantCulture), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out d) && d >= 1.5 && d <= 30.0)
                {
                    sess.StandState.LprAnimDurationSec = d;
                    if (sess.StandState.ActiveKind == "lpr_animator") sess.StandState.SlideDurationSec = d;
                    restartAnim = true;
                }
            }
            if (body.ContainsKey("lprPlateScale"))
            {
                double sc;
                if (double.TryParse(Convert.ToString(body["lprPlateScale"], System.Globalization.CultureInfo.InvariantCulture), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out sc) && sc >= 0.4 && sc <= 2.0)
                {
                    sess.StandState.LprPlateScale = sc;
                }
            }
            if (body.ContainsKey("lprBackdrop"))
            {
                sess.StandState.LprBackdrop = JsonUtil.GetString(body, "lprBackdrop", "road");
            }
            if (body.ContainsKey("lprBgColor"))
            {
                sess.StandState.LprBgColor = JsonUtil.GetString(body, "lprBgColor", "road");
                sess.StandState.LprBackdrop = string.Equals(sess.StandState.LprBgColor, "road", StringComparison.OrdinalIgnoreCase) ? "road" : "solid";
            }
            if (body.ContainsKey("lprLoopSingle"))
            {
                sess.StandState.LprLoopSingle = JsonUtil.GetBool(body, "lprLoopSingle", false);
            }

            if (sess.IsDefault)
            {
                _configStore.UpdateStandPrefs(null, null,
                    sess.StandState.LprAnimMode,
                    sess.StandState.LprAnimDurationSec,
                    sess.StandState.LprPlateScale,
                    sess.StandState.LprBgColor,
                    sess.StandState.LprCountry,
                    sess.StandState.LprPlateType,
                    sess.StandState.LprLoopSingle);
            }

            if (reloadList || sess.StandState.ActivePresetId != "lpr" || sess.StandState.ActiveKind != "lpr_animator")
            {
                string varId = (sess.StandState.LprCountry == "ru") ? "ru_photos" : "all_photos";
                LaunchLprLocked(sess, "Номера (LPR)", varId);
            }
            else if (sess.StandState.ActiveKind == "lpr_animator")
            {
                sess.StandState.Mode = "show";
                sess.StandState.Paused = false;
                sess.StandState.AutoPlay = (sess.StandState.LprAnimMode != "static" || !sess.StandState.LprLoopSingle);
                if (restartAnim) sess.StandState.AnimSeq++;
                sess.StandPhaseEnteredAt = DateTime.UtcNow;
            }
        }

        private static StandState CloneStandState(StandState s)
        {
            StandState c = new StandState();
            c.Mode = s.Mode;
            c.AutoPlay = s.AutoPlay;
            c.AllowAudio = s.AllowAudio;
            c.Paused = s.Paused;
            c.LoopVideo = s.LoopVideo;
            c.ShowOverlayLabel = s.ShowOverlayLabel;
            c.SlideDurationSec = s.SlideDurationSec;
            c.BlackGapSec = s.BlackGapSec;
            c.ActiveFolderId = s.ActiveFolderId;
            c.ActiveFolderName = s.ActiveFolderName;
            c.ActivePresetId = s.ActivePresetId;
            c.ActiveVariantId = s.ActiveVariantId;
            c.ActivePresetTitle = s.ActivePresetTitle;
            c.ActiveKind = s.ActiveKind;
            c.LprAnimMode = s.LprAnimMode;
            c.LprAnimDurationSec = s.LprAnimDurationSec;
            c.LprPlateScale = s.LprPlateScale;
            c.LprBackdrop = s.LprBackdrop;
            c.LprBgColor = s.LprBgColor;
            c.LprCountry = s.LprCountry;
            c.LprPlateType = s.LprPlateType;
            c.AnimSeq = s.AnimSeq;
            c.LprLoopSingle = s.LprLoopSingle;
            c.CurrentIndex = s.CurrentIndex;
            c.TotalItems = s.TotalItems;
            c.CurrentItem = s.CurrentItem;
            c.RunId = s.RunId;
            c.RunActive = s.RunActive;
            c.UpdatedMs = s.UpdatedMs;
            return c;
        }

        private void HandleSse(HttpListenerContext ctx, ClientSession sess)
        {
            HttpListenerResponse resp = ctx.Response;
            resp.StatusCode = 200;
            resp.ContentType = "text/event-stream; charset=utf-8";
            resp.Headers["Cache-Control"] = "no-cache";
            resp.Headers["X-Accel-Buffering"] = "no";
            resp.SendChunked = true;

            SseClient client = new SseClient(resp);
            lock (sess.SseLock)
            {
                sess.SseClients.Add(client);
            }

            try
            {
                client.WriteRaw(": connected\n\n");
                client.WriteRaw(FormatSse("status", JsonUtil.Serialize(sess.Camera.GetStatus())));
                client.WriteRaw(FormatSse("stand_state", JsonUtil.Serialize(sess.GetStandStateSnapshot())));

                while (_running)
                {
                    Thread.Sleep(10000);
                    if (!_running) break;
                    sess.LastAccessUtc = DateTime.UtcNow;
                    client.WriteRaw(": ping\n\n");
                }
            }
            catch
            {
            }
            finally
            {
                lock (sess.SseLock)
                {
                    sess.SseClients.Remove(client);
                }
                client.Close();
            }
        }

        private static string FormatSse(string name, string json)
        {
            return "event: " + name + "\ndata: " + json + "\n\n";
        }

        private void ServeMediaFile(HttpListenerRequest req, HttpListenerResponse resp, string mediaId)
        {
            MediaItem item = _mediaLibrary.GetItem(mediaId);
            if (item == null || !File.Exists(item.FolderPath))
            {
                resp.StatusCode = 404;
                resp.Close();
                return;
            }

            string contentType = GetMimeType(item.Ext);
            FileInfo fi = new FileInfo(item.FolderPath);
            long totalLen = fi.Length;

            resp.ContentType = contentType;
            resp.Headers["Accept-Ranges"] = "bytes";

            string rangeHeader = req.Headers["Range"];
            long start = 0;
            long end = totalLen - 1;
            bool isPartial = false;

            if (!string.IsNullOrEmpty(rangeHeader) && rangeHeader.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase))
            {
                string spec = rangeHeader.Substring(6).Trim();
                int dash = spec.IndexOf('-');
                if (dash >= 0)
                {
                    string sPart = spec.Substring(0, dash).Trim();
                    string ePart = spec.Substring(dash + 1).Trim();
                    long parsedStart;
                    long parsedEnd;
                    if (!string.IsNullOrEmpty(sPart) && long.TryParse(sPart, out parsedStart))
                    {
                        start = Math.Max(0, Math.Min(totalLen - 1, parsedStart));
                        if (!string.IsNullOrEmpty(ePart) && long.TryParse(ePart, out parsedEnd))
                        {
                            end = Math.Max(start, Math.Min(totalLen - 1, parsedEnd));
                        }
                        isPartial = true;
                    }
                }
            }

            long len = (end - start) + 1;
            resp.StatusCode = isPartial ? 206 : 200;
            if (isPartial)
            {
                resp.Headers["Content-Range"] = string.Format("bytes {0}-{1}/{2}", start, end, totalLen);
            }
            resp.ContentLength64 = len;

            try
            {
                using (FileStream fs = new FileStream(item.FolderPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    fs.Seek(start, SeekOrigin.Begin);
                    byte[] buf = new byte[65536];
                    long remaining = len;
                    while (remaining > 0)
                    {
                        int toRead = (int)Math.Min(buf.Length, remaining);
                        int read = fs.Read(buf, 0, toRead);
                        if (read <= 0) break;
                        resp.OutputStream.Write(buf, 0, read);
                        remaining -= read;
                    }
                }
            }
            catch (HttpListenerException) { }
            catch (IOException) { }
            try { resp.OutputStream.Close(); } catch { }
        }

        private static string GetMimeType(string ext)
        {
            switch ((ext ?? "").ToLowerInvariant())
            {
                case ".jpg":
                case ".jpeg": return "image/jpeg";
                case ".png": return "image/png";
                case ".bmp": return "image/bmp";
                case ".webp": return "image/webp";
                case ".gif": return "image/gif";
                case ".mp4":
                case ".m4v": return "video/mp4";
                case ".webm": return "video/webm";
                case ".mov": return "video/quicktime";
                case ".mkv": return "video/x-matroska";
                case ".avi": return "video/x-msvideo";
                case ".wav": return "audio/wav";
                case ".mp3": return "audio/mpeg";
                case ".ogg": return "audio/ogg";
                case ".m4a": return "audio/mp4";
                default: return "application/octet-stream";
            }
        }

        private static void ServeStaticFile(HttpListenerResponse resp, string filePath, string contentType)
        {
            if (!File.Exists(filePath))
            {
                resp.StatusCode = 404;
                resp.Close();
                return;
            }
            byte[] bytes = File.ReadAllBytes(filePath);
            resp.StatusCode = 200;
            resp.ContentType = contentType;
            resp.ContentLength64 = bytes.Length;
            resp.OutputStream.Write(bytes, 0, bytes.Length);
            resp.OutputStream.Close();
        }

        private static string ReadBodyText(HttpListenerRequest req)
        {
            using (StreamReader sr = new StreamReader(req.InputStream, Encoding.UTF8))
            {
                return sr.ReadToEnd();
            }
        }

        private static Dictionary<string, object> ReadJsonBody(HttpListenerRequest req)
        {
            string raw = ReadBodyText(req);
            if (string.IsNullOrEmpty(raw)) return new Dictionary<string, object>();
            try
            {
                Dictionary<string, object> d = JsonUtil.AsDict(JsonUtil.DeserializeObj(raw));
                return d ?? new Dictionary<string, object>();
            }
            catch
            {
                return new Dictionary<string, object>();
            }
        }

        private static void WriteJson(HttpListenerResponse resp, int code, object obj)
        {
            string json = JsonUtil.Serialize(obj);
            byte[] bytes = Encoding.UTF8.GetBytes(json);
            resp.StatusCode = code;
            resp.ContentType = "application/json; charset=utf-8";
            resp.ContentLength64 = bytes.Length;
            resp.OutputStream.Write(bytes, 0, bytes.Length);
            resp.OutputStream.Close();
        }

#if NET8_0_OR_GREATER
        private List<string> ShowOpenFileDialogMulti(string title, string filter)
        {
            Func<string, string, List<string>> h = PickFilesHandler;
            if (h != null)
            {
                try { return h(title, filter) ?? new List<string>(); }
                catch { }
            }
            return new List<string>();
        }

        private string ShowOpenFileDialog(string title, string filter)
        {
            Func<string, string, string> h = PickFileHandler;
            if (h != null)
            {
                try { return h(title, filter) ?? ""; }
                catch { }
            }
            return "";
        }

        private string ShowFolderDialog(string title, string initialPath)
        {
            Func<string, string, string> h = PickFolderHandler;
            if (h != null)
            {
                try { return h(title, initialPath) ?? ""; }
                catch { }
            }
            return "";
        }
#else
        private static List<string> ShowOpenFileDialogMulti(string title, string filter)
        {
            List<string> result = new List<string>();
            Thread t = new Thread(delegate()
            {
                try
                {
                    using (Form owner = new Form())
                    {
                        owner.TopMost = true;
                        owner.ShowInTaskbar = false;
                        owner.StartPosition = FormStartPosition.Manual;
                        owner.Size = new System.Drawing.Size(1, 1);
                        owner.Location = new System.Drawing.Point(-10000, -10000);
                        owner.Show();
                        owner.Activate();

                        using (OpenFileDialog dlg = new OpenFileDialog())
                        {
                            dlg.Title = title;
                            dlg.Filter = string.IsNullOrEmpty(filter) ? "Все файлы (*.*)|*.*" : filter;
                            dlg.CheckFileExists = true;
                            dlg.Multiselect = true;
                            if (dlg.ShowDialog(owner) == DialogResult.OK && dlg.FileNames != null)
                            {
                                foreach (string fn in dlg.FileNames)
                                {
                                    if (!string.IsNullOrEmpty(fn)) result.Add(fn);
                                }
                            }
                        }
                        owner.Close();
                    }
                }
                catch
                {
                }
            });
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            t.Join();
            return result;
        }

        private static string ShowOpenFileDialog(string title, string filter)
        {
            string result = "";
            Thread t = new Thread(delegate()
            {
                try
                {
                    using (Form owner = new Form())
                    {
                        owner.TopMost = true;
                        owner.ShowInTaskbar = false;
                        owner.StartPosition = FormStartPosition.Manual;
                        owner.Size = new System.Drawing.Size(1, 1);
                        owner.Location = new System.Drawing.Point(-10000, -10000);
                        owner.Show();
                        owner.Activate();

                        using (OpenFileDialog dlg = new OpenFileDialog())
                        {
                            dlg.Title = title;
                            dlg.Filter = string.IsNullOrEmpty(filter) ? "Все файлы (*.*)|*.*" : filter;
                            dlg.CheckFileExists = true;
                            if (dlg.ShowDialog(owner) == DialogResult.OK)
                            {
                                result = dlg.FileName;
                            }
                        }
                        owner.Close();
                    }
                }
                catch
                {
                    result = "";
                }
            });
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            t.Join();
            return result;
        }

        private static string ShowFolderDialog(string title, string initialPath)
        {
            string result = "";
            Thread t = new Thread(delegate()
            {
                try
                {
                    using (Form owner = new Form())
                    {
                        owner.TopMost = true;
                        owner.ShowInTaskbar = false;
                        owner.StartPosition = FormStartPosition.Manual;
                        owner.Size = new System.Drawing.Size(1, 1);
                        owner.Location = new System.Drawing.Point(-10000, -10000);
                        owner.Show();
                        owner.Activate();

                        using (FolderBrowserDialog dlg = new FolderBrowserDialog())
                        {
                            dlg.Description = title;
                            dlg.ShowNewFolderButton = true;
                            if (!string.IsNullOrEmpty(initialPath) && Directory.Exists(initialPath))
                            {
                                dlg.SelectedPath = initialPath;
                            }
                            if (dlg.ShowDialog(owner) == DialogResult.OK)
                            {
                                result = dlg.SelectedPath;
                            }
                        }
                        owner.Close();
                    }
                }
                catch
                {
                    result = "";
                }
            });
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            t.Join();
            return result;
        }
#endif

        public void Dispose()
        {
            _running = false;
            lock (_lanLock)
            {
                foreach (TcpListener tl in _lanListeners)
                {
                    try { tl.Stop(); } catch { }
                }
                _lanListeners.Clear();
            }
            List<ClientSession> all;
            lock (_sessionsLock)
            {
                all = new List<ClientSession>(_sessions.Values);
                _sessions.Clear();
            }
            foreach (ClientSession s in all)
            {
                try { s.Dispose(); } catch { }
            }
            if (_listener != null)
            {
                try { _listener.Stop(); } catch { }
                try { _listener.Close(); } catch { }
                _listener = null;
            }
        }
    }
}
