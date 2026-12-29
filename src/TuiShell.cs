using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace DetectorQALab
{
    public static class TuiShell
    {
        private static readonly string[] LogLevels = new string[] { "ALL", "INFO", "WARN", "ERROR" };

        private const int STD_OUTPUT_HANDLE = -11;
        private const uint ENABLE_VIRTUAL_TERMINAL_PROCESSING = 0x0004;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr GetStdHandle(int nStdHandle);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetConsoleMode(IntPtr hConsoleHandle, out uint lpMode);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetConsoleMode(IntPtr hConsoleHandle, uint dwMode);

        private static bool _vtEnabled = false;
        private static bool _vtChecked = false;

        // ART Spot graphite-lavender TrueColor ANSI palette
        private const string RST = "\x1b[0m";
        private const string BOLD = "\x1b[1m";

        private const string BG_APP = "\x1b[48;2;25;25;30m";      // #19191E
        private const string BG_PANEL = "\x1b[48;2;33;33;39m";    // #212127
        private const string BG_CHIP = "\x1b[48;2;43;43;51m";     // #2B2B33
        private const string BG_BED = "\x1b[48;2;45;41;57m";      // #2D2939
        private const string BG_ACCENT = "\x1b[48;2;150;134;196m";// #9686C4
        private const string BG_ERR = "\x1b[48;2;54;31;36m";      // #361F24
        private const string BG_OK = "\x1b[48;2;28;47;41m";       // #1C2F29

        private const string FG_LINE = "\x1b[38;2;57;57;63m";     // #39393F
        private const string FG_MAIN = "\x1b[38;2;226;226;232m";  // #E2E2E8
        private const string FG_DIM = "\x1b[38;2;168;168;181m";   // #A8A8B5
        private const string FG_MUTED = "\x1b[38;2;120;120;137m"; // #787889
        private const string FG_TAB_DIM = "\x1b[38;2;142;142;158m";// #8E8E9E
        private const string FG_ACCENT = "\x1b[38;2;187;171;224m";// #BBABE0
        private const string FG_ON_ACC = "\x1b[38;2;23;21;30m";   // #17151E
        private const string FG_OK = "\x1b[38;2;92;214;165m";     // #5CD6A5
        private const string FG_WARN = "\x1b[38;2;240;190;89m";   // #F0BE59
        private const string FG_ERR = "\x1b[38;2;239;138;147m";   // #EF8A93
        private const string FG_INFO = "\x1b[38;2;147;176;223m";  // #93B0DF

        internal static bool EnableVtIfSupported()
        {
            if (_vtChecked) return _vtEnabled;
            _vtChecked = true;
            try
            {
                if (Console.IsOutputRedirected)
                {
                    _vtEnabled = false;
                    return false;
                }
                IntPtr handle = GetStdHandle(STD_OUTPUT_HANDLE);
                if (handle == IntPtr.Zero || handle == new IntPtr(-1))
                {
                    _vtEnabled = false;
                    return false;
                }
                uint mode;
                if (!GetConsoleMode(handle, out mode))
                {
                    _vtEnabled = false;
                    return false;
                }
                if ((mode & ENABLE_VIRTUAL_TERMINAL_PROCESSING) != 0)
                {
                    _vtEnabled = true;
                    return true;
                }
                _vtEnabled = SetConsoleMode(handle, mode | ENABLE_VIRTUAL_TERMINAL_PROCESSING);
            }
            catch
            {
                _vtEnabled = false;
            }
            return _vtEnabled;
        }

        private class TuiState
        {
            public string BaseUrl = "http://127.0.0.1:" + LocalServer.DefaultPort + "/";
            public bool OwnsServer = false;
            public string ExeDir = "";
            public int Port = LocalServer.DefaultPort;
            public int ActiveTab = 0; // 0: Camera/Server, 1: Stand, 2: Events, 3: Logs
            public int SelectedIndex = 0;
            public int ScrollOffset = 0;
            public int LogLevelIdx = 0;
            public string StatusMessage = "Готово. Навигация: 1-4 / Tab, стрелки, R обновить, S стенд, Q выход.";
            public bool StatusIsError = false;
            public string LastApiError = "";
            public DateTime LastRefresh = DateTime.MinValue;
            public int LastWidth = 0;
            public int LastHeight = 0;

            public Dictionary<string, object> ServerInfo;
            public Dictionary<string, object> CameraStatus;
            public Dictionary<string, object> StandState;
            public List<Dictionary<string, object>> Cameras = new List<Dictionary<string, object>>();
            public List<Dictionary<string, object>> Presets = new List<Dictionary<string, object>>();
            public List<Dictionary<string, object>> Events = new List<Dictionary<string, object>>();
            public List<Dictionary<string, object>> Logs = new List<Dictionary<string, object>>();
            public string LogPath = "";
            public int LogTotal = 0;
        }

        public static int PrintStatusSnapshot(string baseUrl, bool ownsServer)
        {
            try { Console.OutputEncoding = Encoding.UTF8; } catch { }
            string url = NormalizeBaseUrl(baseUrl);
            string err;

            Dictionary<string, object> info = HttpGetJson(url + "api/server/info", 3000, out err);
            if (info == null)
            {
                Console.WriteLine("ОШИБКА: сервер недоступен по адресу " + url + " (" + err + ")");
                return 1;
            }

            Dictionary<string, object> status = HttpGetJson(url + "api/status", 3000, out err);
            Dictionary<string, object> standResp = HttpGetJson(url + "api/stand/state", 3000, out err);
            Dictionary<string, object> presetsResp = HttpGetJson(url + "api/presets", 3000, out err);
            Dictionary<string, object> eventsResp = HttpGetJson(url + "api/events?hideNoise=1", 3000, out err);
            Dictionary<string, object> logsResp = HttpGetJson(url + "api/logs?level=ALL", 3000, out err);

            Dictionary<string, object> stand = standResp != null ? JsonUtil.GetDict(standResp, "state") : null;
            List<Dictionary<string, object>> presets = ExtractDictList(presetsResp, "presets");
            List<Dictionary<string, object>> eventsList = ExtractDictList(eventsResp, "events");
            List<Dictionary<string, object>> logs = ExtractDictList(logsResp, "entries");

            Console.WriteLine("==================================================");
            Console.WriteLine("  ART Spot · TUI Status Snapshot");
            Console.WriteLine("==================================================");
            Console.WriteLine("Сервер        : " + url + " (" + (ownsServer ? "local" : "external") + ")");
            Console.WriteLine("Стенд URL     : " + JsonUtil.GetString(info, "standUrl", url + "stand"));
            Console.WriteLine("PID / старт   : " + JsonUtil.GetInt(info, "pid", 0) + " / " + JsonUtil.GetString(info, "startedAt", "-"));
            bool lanActive = JsonUtil.GetBool(info, "lanActive", false);
            string lanWarn = JsonUtil.GetString(info, "lanWarning", "");
            Console.WriteLine("LAN           : " + (lanActive ? "ACTIVE" : "LOCAL ONLY"));
            if (!string.IsNullOrEmpty(lanWarn))
            {
                Console.WriteLine("LAN warning   : " + lanWarn);
            }
            Console.WriteLine("Конфиг        : " + JsonUtil.GetString(info, "configPath", "-"));
            Console.WriteLine("Лог-файл      : " + JsonUtil.GetString(info, "logPath", "-"));

            bool connected = status != null && JsonUtil.GetBool(status, "Connected", false);
            bool polling = status != null && JsonUtil.GetBool(status, "Polling", false);
            string model = status != null ? JsonUtil.GetString(status, "DeviceModel", "") : "";
            string camIp = status != null ? JsonUtil.GetString(status, "CameraIp", "") : "";
            Console.WriteLine("Камера        : " + (connected ? ("ONLINE " + model + " (" + camIp + ")") : "OFFLINE") + " | Монитор: " + (polling ? "ON" : "OFF"));

            string standMode = stand != null ? JsonUtil.GetString(stand, "Mode", "idle") : "idle";
            string standTitle = stand != null ? JsonUtil.GetString(stand, "ActivePresetTitle", "-") : "-";
            string standPreset = stand != null ? JsonUtil.GetString(stand, "ActivePresetId", "") : "";
            bool standPaused = stand != null && JsonUtil.GetBool(stand, "Paused", false);
            Console.WriteLine("Стенд         : " + standMode.ToUpperInvariant() + (standPaused ? " (PAUSED)" : "") + " | " + (string.IsNullOrEmpty(standPreset) ? standTitle : (standPreset + " — " + standTitle)));

            Console.WriteLine("Пресетов      : " + presets.Count);
            Console.WriteLine("Событий       : " + eventsList.Count);
            Console.WriteLine("Логов         : " + logs.Count);

            if (eventsList.Count > 0)
            {
                Console.WriteLine("--------------------------------------------------");
                Console.WriteLine("Последние события:");
                int maxEv = Math.Min(3, eventsList.Count);
                for (int i = 0; i < maxEv; i++)
                {
                    Dictionary<string, object> ev = eventsList[i];
                    Console.WriteLine("  - [" + JsonUtil.GetString(ev, "ReceivedAt", "") + "] " + JsonUtil.GetString(ev, "Detector", "") + " | " + JsonUtil.GetString(ev, "Summary", "") + " | BBox=" + GetBBoxBadge(ev));
                }
            }

            if (logs.Count > 0)
            {
                Console.WriteLine("--------------------------------------------------");
                Console.WriteLine("Последние логи:");
                int maxLog = Math.Min(5, logs.Count);
                for (int i = 0; i < maxLog; i++)
                {
                    Dictionary<string, object> lg = logs[i];
                    Console.WriteLine("  - [" + JsonUtil.GetString(lg, "Level", "INFO") + "] [" + JsonUtil.GetString(lg, "Source", "") + "] " + JsonUtil.GetString(lg, "Message", ""));
                }
            }

            Console.WriteLine("==================================================");
            return 0;
        }

        public static void Run(string baseUrl, bool ownsServer)
        {
            Run(baseUrl, ownsServer, AppDomain.CurrentDomain.BaseDirectory);
        }

        public static void Run(string baseUrl, bool ownsServer, string exeDir)
        {
            try { Console.OutputEncoding = Encoding.UTF8; } catch { }
            try { Console.InputEncoding = Encoding.UTF8; } catch { }
            try { Console.Title = "ART Spot — TUI"; } catch { }

            bool useVt = EnableVtIfSupported();

            TuiState st = new TuiState();
            st.BaseUrl = NormalizeBaseUrl(baseUrl);
            st.OwnsServer = ownsServer;
            st.ExeDir = string.IsNullOrEmpty(exeDir) ? AppDomain.CurrentDomain.BaseDirectory : exeDir;
            st.Port = ExtractPort(st.BaseUrl);

            bool origCursorVisible = true;
            bool canToggleCursor = false;
            try
            {
                origCursorVisible = Console.CursorVisible;
                Console.CursorVisible = false;
                canToggleCursor = true;
            }
            catch
            {
                canToggleCursor = false;
            }

            if (useVt)
            {
                try
                {
                    int cw = Console.WindowWidth;
                    int ch = Console.WindowHeight;
                    if (cw >= 48 && ch >= 16)
                    {
                        Console.SetBufferSize(cw, ch);
                    }
                }
                catch { }
            }

            try
            {
                if (useVt)
                {
                    try { Console.Write("\x1b[?25l" + BG_APP + "\x1b[2J\x1b[H"); } catch { }
                }

                RefreshData(st);
                Render(st);

                bool running = true;
                while (running)
                {
                    ConsoleKeyInfo key;
                    bool hasKey = false;
                    try
                    {
                        if (Console.KeyAvailable)
                        {
                            key = Console.ReadKey(true);
                            hasKey = true;
                        }
                        else
                        {
                            key = new ConsoleKeyInfo();
                        }
                    }
                    catch (InvalidOperationException)
                    {
                        PrintStatusSnapshot(st.BaseUrl, st.OwnsServer);
                        break;
                    }

                    if (hasKey)
                    {
                        if (key.Key == ConsoleKey.Q || key.Key == ConsoleKey.Escape)
                        {
                            running = false;
                            break;
                        }
                        else if (key.Key == ConsoleKey.D1) { SwitchTab(st, 0); }
                        else if (key.Key == ConsoleKey.D2) { SwitchTab(st, 1); }
                        else if (key.Key == ConsoleKey.D3) { SwitchTab(st, 2); }
                        else if (key.Key == ConsoleKey.D4) { SwitchTab(st, 3); }
                        else if (key.Key == ConsoleKey.Tab) { SwitchTab(st, (st.ActiveTab + 1) % 4); }
                        else if (key.Key == ConsoleKey.R)
                        {
                            RefreshData(st);
                            SetStatus(st, "Данные обновлены.", false);
                        }
                        else if (key.Key == ConsoleKey.W)
                        {
                            OpenUrl(st.BaseUrl);
                            SetStatus(st, "Открыт WEB UI: " + st.BaseUrl, false);
                        }
                        else if (key.Key == ConsoleKey.S)
                        {
                            string standMsg;
                            OpenStandWindow(st.ExeDir, st.BaseUrl, st.Port, out standMsg);
                            SetStatus(st, standMsg, false);
                        }
                        else if (key.Key == ConsoleKey.UpArrow)
                        {
                            MoveSelection(st, -1);
                        }
                        else if (key.Key == ConsoleKey.DownArrow)
                        {
                            MoveSelection(st, 1);
                        }
                        else if (key.Key == ConsoleKey.PageUp)
                        {
                            MoveSelection(st, -10);
                        }
                        else if (key.Key == ConsoleKey.PageDown)
                        {
                            MoveSelection(st, 10);
                        }
                        else
                        {
                            HandleTabKey(st, key);
                        }

                        Render(st);
                    }
                    else
                    {
                        int cw = GetConsoleWidth();
                        int ch = GetConsoleHeight();
                        bool resized = cw != st.LastWidth || ch != st.LastHeight;
                        if (resized || (DateTime.UtcNow - st.LastRefresh).TotalMilliseconds >= 2000)
                        {
                            if (!resized) RefreshData(st);
                            Render(st);
                        }
                        Thread.Sleep(75);
                    }
                }
            }
            finally
            {
                if (useVt)
                {
                    try { Console.Write(RST + "\x1b[?25h"); } catch { }
                }
                try { Console.ResetColor(); } catch { }
                if (canToggleCursor)
                {
                    try { Console.CursorVisible = origCursorVisible; } catch { }
                }
                try { Console.Clear(); } catch { }
            }
        }

        private static void SwitchTab(TuiState st, int tab)
        {
            st.ActiveTab = tab;
            st.SelectedIndex = 0;
            st.ScrollOffset = 0;
            RefreshData(st);
        }

        private static int GetCurrentItemCount(TuiState st)
        {
            if (st.ActiveTab == 0) return st.Cameras.Count;
            if (st.ActiveTab == 1) return st.Presets.Count;
            if (st.ActiveTab == 2) return st.Events.Count;
            if (st.ActiveTab == 3) return st.Logs.Count;
            return 0;
        }

        private static void MoveSelection(TuiState st, int delta)
        {
            int count = GetCurrentItemCount(st);
            if (count <= 0)
            {
                st.SelectedIndex = 0;
                st.ScrollOffset = 0;
                return;
            }
            int next = st.SelectedIndex + delta;
            if (next < 0) next = 0;
            if (next >= count) next = count - 1;
            st.SelectedIndex = next;
        }

        private static void HandleTabKey(TuiState st, ConsoleKeyInfo key)
        {
            if (st.ActiveTab == 0) HandleCameraTabKey(st, key);
            else if (st.ActiveTab == 1) HandleStandTabKey(st, key);
            else if (st.ActiveTab == 2) HandleEventsTabKey(st, key);
            else if (st.ActiveTab == 3) HandleLogsTabKey(st, key);
        }

        private static void HandleCameraTabKey(TuiState st, ConsoleKeyInfo key)
        {
            string err;
            if (key.Key == ConsoleKey.Enter)
            {
                if (st.Cameras.Count == 0)
                {
                    SetStatus(st, "Нет сохранённых камер. Нажмите C для ручного подключения.", true);
                    return;
                }
                Dictionary<string, object> cam = st.Cameras[ClampIndex(st.SelectedIndex, st.Cameras.Count)];
                Dictionary<string, object> payload = new Dictionary<string, object>();
                payload["ip"] = JsonUtil.GetString(cam, "Ip", "");
                payload["port"] = JsonUtil.GetInt(cam, "Port", 80);
                payload["protocol"] = JsonUtil.GetString(cam, "Protocol", "http");
                payload["username"] = JsonUtil.GetString(cam, "Username", "admin");
                payload["password"] = JsonUtil.GetString(cam, "Password", "");
                payload["startMonitor"] = true;

                SetStatus(st, "Подключение к " + payload["ip"] + "...", false);
                Render(st);
                Dictionary<string, object> res = HttpPostJson(st.BaseUrl + "api/camera/connect", payload, 15000, out err);
                RefreshData(st);
                if (res != null && JsonUtil.GetBool(res, "Connected", false))
                {
                    SetStatus(st, "Подключено: " + JsonUtil.GetString(res, "DeviceModel", "OK"), false);
                }
                else
                {
                    string le = res != null ? JsonUtil.GetString(res, "LastError", err) : err;
                    SetStatus(st, "Ошибка подключения: " + le, true);
                }
            }
            else if (key.Key == ConsoleKey.C)
            {
                PromptManualConnect(st);
            }
            else if (key.Key == ConsoleKey.X)
            {
                HttpPostJson(st.BaseUrl + "api/camera/disconnect", new Dictionary<string, object>(), 5000, out err);
                RefreshData(st);
                SetStatus(st, string.IsNullOrEmpty(err) ? "Камера отключена." : ("Ошибка: " + err), !string.IsNullOrEmpty(err));
            }
            else if (key.Key == ConsoleKey.M)
            {
                bool polling = st.CameraStatus != null && JsonUtil.GetBool(st.CameraStatus, "Polling", false);
                string endpoint = polling ? "api/monitor/stop" : "api/monitor/start";
                HttpPostJson(st.BaseUrl + endpoint, new Dictionary<string, object>(), 5000, out err);
                RefreshData(st);
                SetStatus(st, string.IsNullOrEmpty(err) ? (polling ? "Монитор событий остановлен." : "Монитор событий запущен.") : ("Ошибка: " + err), !string.IsNullOrEmpty(err));
            }
            else if (key.Key == ConsoleKey.P)
            {
                RunProbeOverlay(st);
            }
            else if (key.Key == ConsoleKey.D)
            {
                GenerateDemoEvent(st);
            }
        }

        private static void HandleStandTabKey(TuiState st, ConsoleKeyInfo key)
        {
            string err;
            if (key.Key == ConsoleKey.Enter)
            {
                if (st.Presets.Count == 0) return;
                Dictionary<string, object> p = st.Presets[ClampIndex(st.SelectedIndex, st.Presets.Count)];
                string pid = JsonUtil.GetString(p, "Id", "");
                string vid = "";
                List<Dictionary<string, object>> vars = ExtractDictList(p, "Variants");
                if (vars.Count > 0)
                {
                    Dictionary<string, object> chosenVar = null;
                    for (int vi = 0; vi < vars.Count; vi++)
                    {
                        if (JsonUtil.GetBool(vars[vi], "IsFavorite", false))
                        {
                            chosenVar = vars[vi];
                            break;
                        }
                    }
                    if (chosenVar == null) chosenVar = vars[0];
                    vid = JsonUtil.GetString(chosenVar, "Id", "");
                }

                Dictionary<string, object> payload = new Dictionary<string, object>();
                payload["action"] = "launch_preset";
                payload["presetId"] = pid;
                if (!string.IsNullOrEmpty(vid)) payload["variantId"] = vid;

                HttpPostJson(st.BaseUrl + "api/stand/command", payload, 5000, out err);
                RefreshData(st);
                SetStatus(st, string.IsNullOrEmpty(err) ? ("Запущен пресет: " + JsonUtil.GetString(p, "Title", pid)) : ("Ошибка: " + err), !string.IsNullOrEmpty(err));
            }
            else if (key.Key == ConsoleKey.Spacebar)
            {
                SendStandAction(st, "toggle_pause", "Пауза / продолжение");
            }
            else if (key.Key == ConsoleKey.N || key.Key == ConsoleKey.RightArrow)
            {
                SendStandAction(st, "next", "Следующий элемент");
            }
            else if (key.Key == ConsoleKey.B || key.Key == ConsoleKey.LeftArrow)
            {
                SendStandAction(st, "prev", "Предыдущий элемент");
            }
            else if (key.Key == ConsoleKey.K)
            {
                SendStandAction(st, "black", "Чёрный экран");
            }
            else if (key.Key == ConsoleKey.T)
            {
                SendStandAction(st, "stop", "Стенд остановлен");
            }
            else if (key.Key == ConsoleKey.O)
            {
                OpenUrl(st.BaseUrl + "stand");
                SetStatus(st, "Открыт стенд в браузере.", false);
            }
        }

        private static void HandleEventsTabKey(TuiState st, ConsoleKeyInfo key)
        {
            string err;
            if (key.Key == ConsoleKey.Enter)
            {
                if (st.Events.Count == 0) return;
                Dictionary<string, object> ev = st.Events[ClampIndex(st.SelectedIndex, st.Events.Count)];
                ShowEventDetailOverlay(st, JsonUtil.GetString(ev, "Id", ""));
            }
            else if (key.Key == ConsoleKey.I)
            {
                PromptPcapImport(st);
            }
            else if (key.Key == ConsoleKey.V)
            {
                if (st.Events.Count == 0)
                {
                    SetStatus(st, "Нет событий для сохранения LPR-пруфа.", true);
                    return;
                }
                Dictionary<string, object> ev = st.Events[ClampIndex(st.SelectedIndex, st.Events.Count)];
                string evId = JsonUtil.GetString(ev, "Id", "");
                Dictionary<string, object> payload = new Dictionary<string, object>();
                payload["eventId"] = evId;
                payload["modelInfo"] = st.CameraStatus != null ? JsonUtil.GetString(st.CameraStatus, "DeviceModel", "") : "";
                payload["jiraComment"] = "";
                Dictionary<string, object> res = HttpPostJson(st.BaseUrl + "api/checks/lpr/save-proof", payload, 15000, out err);
                RefreshData(st);
                if (res != null && JsonUtil.GetBool(res, "ok", false))
                {
                    SetStatus(st, "LPR-пруф сохранён: " + JsonUtil.GetString(res, "path", ""), false);
                }
                else
                {
                    SetStatus(st, "Ошибка сохранения пруфа: " + (res != null ? JsonUtil.GetString(res, "error", err) : err), true);
                }
            }
            else if (key.Key == ConsoleKey.D)
            {
                GenerateDemoEvent(st);
            }
            else if (key.Key == ConsoleKey.E)
            {
                Dictionary<string, object> payload = new Dictionary<string, object>();
                payload["scope"] = "all";
                HttpPostJson(st.BaseUrl + "api/monitor/clear", payload, 5000, out err);
                st.SelectedIndex = 0;
                st.ScrollOffset = 0;
                RefreshData(st);
                SetStatus(st, string.IsNullOrEmpty(err) ? "Список событий очищен." : ("Ошибка: " + err), !string.IsNullOrEmpty(err));
            }
        }

        private static void HandleLogsTabKey(TuiState st, ConsoleKeyInfo key)
        {
            string err;
            if (key.Key == ConsoleKey.F)
            {
                st.LogLevelIdx = (st.LogLevelIdx + 1) % LogLevels.Length;
                st.SelectedIndex = 0;
                st.ScrollOffset = 0;
                RefreshData(st);
                SetStatus(st, "Фильтр логов: " + LogLevels[st.LogLevelIdx], false);
            }
            else if (key.Key == ConsoleKey.E)
            {
                HttpPostJson(st.BaseUrl + "api/logs/clear", new Dictionary<string, object>(), 5000, out err);
                st.SelectedIndex = 0;
                st.ScrollOffset = 0;
                RefreshData(st);
                SetStatus(st, string.IsNullOrEmpty(err) ? "Журнал логов очищен." : ("Ошибка: " + err), !string.IsNullOrEmpty(err));
            }
        }

        private static void SendStandAction(TuiState st, string action, string label)
        {
            string err;
            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["action"] = action;
            HttpPostJson(st.BaseUrl + "api/stand/command", payload, 5000, out err);
            RefreshData(st);
            SetStatus(st, string.IsNullOrEmpty(err) ? label : ("Ошибка: " + err), !string.IsNullOrEmpty(err));
        }

        private static void GenerateDemoEvent(TuiState st)
        {
            string err;
            Dictionary<string, object> res = HttpPostJson(st.BaseUrl + "api/monitor/demo", new Dictionary<string, object>(), 5000, out err);
            RefreshData(st);
            if (res != null && JsonUtil.GetBool(res, "ok", false))
            {
                SetStatus(st, "Создано демо-событие (добавлено: " + JsonUtil.GetInt(res, "count", 1) + ").", false);
            }
            else
            {
                SetStatus(st, "Ошибка демо-события: " + err, true);
            }
        }

        private static void PromptManualConnect(TuiState st)
        {
            string ip = PromptLine("IP камеры (пусто = отмена): ", false);
            if (string.IsNullOrEmpty(ip)) { SetStatus(st, "Подключение отменено.", false); return; }
            string portStr = PromptLine("Порт [80]: ", false);
            int port = 80;
            if (!string.IsNullOrEmpty(portStr)) int.TryParse(portStr, out port);
            if (port <= 0) port = 80;
            string proto = PromptLine("Протокол [http]: ", false);
            if (string.IsNullOrEmpty(proto)) proto = "http";
            string user = PromptLine("Логин [admin]: ", false);
            if (string.IsNullOrEmpty(user)) user = "admin";
            string pass = PromptLine("Пароль: ", true);

            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["ip"] = ip.Trim();
            payload["port"] = port;
            payload["protocol"] = proto.Trim().ToLowerInvariant();
            payload["username"] = user;
            payload["password"] = pass;
            payload["startMonitor"] = true;

            string err;
            Dictionary<string, object> res = HttpPostJson(st.BaseUrl + "api/camera/connect", payload, 15000, out err);
            RefreshData(st);
            if (res != null && JsonUtil.GetBool(res, "Connected", false))
            {
                SetStatus(st, "Подключено: " + JsonUtil.GetString(res, "DeviceModel", ip), false);
            }
            else
            {
                string le = res != null ? JsonUtil.GetString(res, "LastError", err) : err;
                SetStatus(st, "Ошибка подключения: " + le, true);
            }
        }

        private static void PromptPcapImport(TuiState st)
        {
            string path = PromptLine("Путь к .pcapng / .pcap (пусто = отмена): ", false);
            if (string.IsNullOrEmpty(path)) { SetStatus(st, "Импорт отменён.", false); return; }
            path = path.Trim().Trim('"');

            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["paths"] = new List<string> { path };
            string err;
            Dictionary<string, object> res = HttpPostJson(st.BaseUrl + "api/pcap/import", payload, 60000, out err);
            RefreshData(st);
            if (res != null && JsonUtil.GetBool(res, "ok", false))
            {
                SetStatus(st, "Импорт завершён. Извлечено событий: " + JsonUtil.GetInt(res, "count", 0), false);
            }
            else
            {
                string pe = res != null ? JsonUtil.GetString(res, "error", err) : err;
                SetStatus(st, "Ошибка импорта .pcapng: " + pe, true);
            }
        }

        private static void RunProbeOverlay(TuiState st)
        {
            string err;
            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["channel"] = "CH1";
            Dictionary<string, object> res = HttpPostJson(st.BaseUrl + "api/checks/probe", payload, 20000, out err);

            List<string> lines = new List<string>();
            if (res == null)
            {
                lines.Add("Ошибка опроса камеры: " + err);
            }
            else if (!JsonUtil.GetBool(res, "Ok", false))
            {
                lines.Add("Камера не вернула возможности: " + JsonUtil.GetString(res, "Error", "неизвестная ошибка"));
            }
            else
            {
                lines.Add("Модель  : " + JsonUtil.GetString(res, "DeviceModel", "-"));
                lines.Add("Прошивка: " + JsonUtil.GetString(res, "FirmwareVersion", "-"));
                lines.Add("Канал   : " + JsonUtil.GetString(res, "Channel", "CH1"));
                lines.Add("");
                lines.Add(string.Format("{0,-12} {1,-18} {2,-10} {3,-6} {4}", "KEY", "ДЕТЕКТОР", "ПОДДЕРЖКА", "СТАТУС", "ПРАВИЛА"));
                lines.Add(new string('─', 72));
                List<Dictionary<string, object>> dets = ExtractDictList(res, "Detectors");
                foreach (Dictionary<string, object> d in dets)
                {
                    string rules = JoinList(d, "ActiveRules");
                    string state = JsonUtil.GetBool(d, "Enabled", false) ? "ON" : "OFF";
                    lines.Add(string.Format("{0,-12} {1,-18} {2,-10} {3,-6} {4}",
                        JsonUtil.GetString(d, "Key", ""),
                        Clip(JsonUtil.GetString(d, "Label", ""), 18),
                        JsonUtil.GetString(d, "Supported", "unknown"),
                        state,
                        rules));
                }
            }
            ShowOverlay("Опрос возможностей камеры (Probe)", lines);
        }

        private static void ShowEventDetailOverlay(TuiState st, string eventId)
        {
            if (string.IsNullOrEmpty(eventId)) return;
            string err;
            Dictionary<string, object> full = HttpGetJson(st.BaseUrl + "api/events/" + Uri.EscapeDataString(eventId), 5000, out err);
            List<string> lines = new List<string>();
            if (full == null)
            {
                lines.Add("Не удалось загрузить событие: " + err);
            }
            else
            {
                Dictionary<string, object> meta = JsonUtil.GetDict(full, "Meta");
                if (meta != null)
                {
                    lines.Add("ID         : " + JsonUtil.GetString(meta, "Id", ""));
                    lines.Add("Время      : " + JsonUtil.GetString(meta, "ReceivedAt", "") + " (cam: " + JsonUtil.GetString(meta, "CameraTime", "-") + ")");
                    lines.Add("Детектор   : " + JsonUtil.GetString(meta, "Detector", "") + " — " + JsonUtil.GetString(meta, "DetectorLabel", ""));
                    lines.Add("Источник   : " + JsonUtil.GetString(meta, "SourceTag", "-"));
                    lines.Add("Сводка     : " + JsonUtil.GetString(meta, "Summary", ""));
                    lines.Add("Правила    : " + JoinList(meta, "Rules"));
                    lines.Add("BBox       : " + FormatBBoxLine(meta));
                    lines.Add("Кадр       : declared " + JsonUtil.GetInt(meta, "DeclaredWidth", 0) + "x" + JsonUtil.GetInt(meta, "DeclaredHeight", 0)
                        + " | actual " + JsonUtil.GetInt(meta, "ActualWidth", 0) + "x" + JsonUtil.GetInt(meta, "ActualHeight", 0)
                        + " | crop " + JsonUtil.GetInt(meta, "CropWidth", 0) + "x" + JsonUtil.GetInt(meta, "CropHeight", 0));
                    Dictionary<string, object> attrs = JsonUtil.GetDict(meta, "Attributes");
                    if (attrs != null && attrs.Count > 0)
                    {
                        lines.Add("");
                        lines.Add("Атрибуты:");
                        foreach (KeyValuePair<string, object> kv in attrs)
                        {
                            lines.Add("  " + kv.Key + " = " + Convert.ToString(kv.Value));
                        }
                    }
                }
                string raw = JsonUtil.GetString(full, "RawJson", "");
                if (!string.IsNullOrEmpty(raw))
                {
                    lines.Add("");
                    lines.Add("Raw JSON:");
                    string pretty = JsonUtil.PrettyPrint(raw);
                    string[] split = pretty.Replace("\r\n", "\n").Split('\n');
                    int maxJson = Math.Min(split.Length, 120);
                    for (int i = 0; i < maxJson; i++) lines.Add(split[i]);
                    if (split.Length > maxJson) lines.Add("... (усечено, всего строк: " + split.Length + ")");
                }
            }
            ShowOverlay("Детали события: " + eventId, lines);
        }

        private static void ShowOverlay(string title, List<string> lines)
        {
            int scroll = 0;
            bool vt = EnableVtIfSupported();
            while (true)
            {
                int w = GetConsoleWidth();
                int h = GetConsoleHeight();
                if (w < 40) w = 40;
                if (h < 12) h = 12;
                int inner = w - 2;
                int bodyH = Math.Max(4, h - 5);
                if (scroll > Math.Max(0, lines.Count - bodyH)) scroll = Math.Max(0, lines.Count - bodyH);

                if (vt)
                {
                    StringBuilder sb = new StringBuilder(w * h * 2);
                    sb.Append("\x1b[H");
                    sb.Append(BG_APP);
                    sb.Append(FG_LINE).Append(BG_PANEL).Append('╭').Append(new string('─', inner)).Append('╮').Append(RST).Append('\n');
                    AppendBoxRow(sb, " " + FG_ACCENT + BOLD + Clip(title, Math.Max(4, inner - 16)) + RST + BG_PANEL + FG_MUTED + "   (" + (scroll + 1) + "/" + Math.Max(1, lines.Count) + ")", w, BG_PANEL);
                    sb.Append(FG_LINE).Append(BG_PANEL).Append('├').Append(new string('─', inner)).Append('┤').Append(RST).Append('\n');
                    for (int r = 0; r < bodyH; r++)
                    {
                        int idx = scroll + r;
                        string txt = idx < lines.Count ? lines[idx] : "";
                        AppendBoxRow(sb, " " + FG_MAIN + ClipPlain(txt, Math.Max(1, inner - 2)), w, BG_PANEL);
                    }
                    sb.Append(FG_LINE).Append(BG_PANEL).Append('╰').Append(new string('─', inner)).Append('╯').Append(RST).Append('\n');
                    string foot = " " + Badge("↑↓/PgUp/PgDn", "Скролл") + "  " + Badge("Enter/Esc/Q", "Закрыть");
                    sb.Append(PadAnsiLine(BG_APP + foot, w - 1, BG_APP)).Append(RST);
                    try { Console.Write(sb.ToString()); } catch { }
                }
                else
                {
                    try { Console.Clear(); } catch { }
                    WritePlainRow(0, PadClip("  " + title, w), ConsoleColor.White, ConsoleColor.DarkMagenta);
                    for (int r = 0; r < bodyH; r++)
                    {
                        int idx = scroll + r;
                        string txt = idx < lines.Count ? lines[idx] : "";
                        WritePlainRow(1 + r, PadClip(" " + txt, w), ConsoleColor.Gray, ConsoleColor.Black);
                    }
                    WritePlainRow(1 + bodyH, PadClip(" [↑↓/PgUp/PgDn] Скролл  [Enter/Esc/Q] Закрыть (" + (scroll + 1) + "/" + Math.Max(1, lines.Count) + ")", Math.Max(1, w - 1)), ConsoleColor.Black, ConsoleColor.Gray);
                }

                ConsoleKeyInfo k = Console.ReadKey(true);
                if (k.Key == ConsoleKey.Escape || k.Key == ConsoleKey.Enter || k.Key == ConsoleKey.Q) break;
                if (k.Key == ConsoleKey.UpArrow && scroll > 0) scroll--;
                else if (k.Key == ConsoleKey.DownArrow && scroll + bodyH < lines.Count) scroll++;
                else if (k.Key == ConsoleKey.PageUp) scroll = Math.Max(0, scroll - 10);
                else if (k.Key == ConsoleKey.PageDown) scroll = Math.Min(Math.Max(0, lines.Count - bodyH), scroll + 10);
            }
        }

        private static string PromptLine(string prompt, bool maskPassword)
        {
            int w = GetConsoleWidth();
            int h = GetConsoleHeight();
            bool vt = EnableVtIfSupported();
            try
            {
                Console.SetCursorPosition(0, Math.Max(0, h - 1));
                if (vt)
                {
                    Console.Write(PadAnsiLine(BG_BED + FG_ACCENT + " ▌ " + FG_MAIN + prompt, Math.Max(1, w - 1), BG_BED));
                    Console.SetCursorPosition(Math.Min(prompt.Length + 3, Math.Max(0, w - 1)), Math.Max(0, h - 1));
                }
                else
                {
                    Console.BackgroundColor = ConsoleColor.DarkMagenta;
                    Console.ForegroundColor = ConsoleColor.White;
                    Console.Write(PadClip(prompt, Math.Max(1, w - 1)));
                    Console.SetCursorPosition(Math.Min(prompt.Length, Math.Max(0, w - 1)), Math.Max(0, h - 1));
                }
                Console.CursorVisible = true;
            }
            catch
            {
            }

            StringBuilder sb = new StringBuilder();
            try
            {
                while (true)
                {
                    ConsoleKeyInfo k = Console.ReadKey(true);
                    if (k.Key == ConsoleKey.Enter) break;
                    if (k.Key == ConsoleKey.Escape) { sb.Length = 0; break; }
                    if (k.Key == ConsoleKey.Backspace)
                    {
                        if (sb.Length > 0)
                        {
                            sb.Length--;
                            Console.Write("\b \b");
                        }
                    }
                    else if (!char.IsControl(k.KeyChar))
                    {
                        sb.Append(k.KeyChar);
                        Console.Write(maskPassword ? '•' : k.KeyChar);
                    }
                }
            }
            finally
            {
                try
                {
                    Console.CursorVisible = false;
                    if (vt) Console.Write(RST);
                    else Console.ResetColor();
                }
                catch { }
            }
            return sb.ToString();
        }

        private static void RefreshData(TuiState st)
        {
            string err;
            st.LastRefresh = DateTime.UtcNow;

            Dictionary<string, object> info = HttpGetJson(st.BaseUrl + "api/server/info", 2000, out err);
            if (info != null)
            {
                st.ServerInfo = info;
                st.LastApiError = "";
            }
            else
            {
                st.LastApiError = err;
            }

            Dictionary<string, object> status = HttpGetJson(st.BaseUrl + "api/status", 2000, out err);
            if (status != null) st.CameraStatus = status;

            Dictionary<string, object> standResp = HttpGetJson(st.BaseUrl + "api/stand/state", 2000, out err);
            if (standResp != null) st.StandState = JsonUtil.GetDict(standResp, "state");

            if (st.ActiveTab == 0 || st.Cameras.Count == 0)
            {
                Dictionary<string, object> camsResp = HttpGetJson(st.BaseUrl + "api/cameras", 2000, out err);
                if (camsResp != null) st.Cameras = ExtractDictList(camsResp, "cameras");
            }
            if (st.ActiveTab == 1 || st.Presets.Count == 0)
            {
                Dictionary<string, object> prResp = HttpGetJson(st.BaseUrl + "api/presets", 2000, out err);
                if (prResp != null) st.Presets = ExtractDictList(prResp, "presets");
            }
            if (st.ActiveTab == 2 || st.Events.Count == 0)
            {
                Dictionary<string, object> evResp = HttpGetJson(st.BaseUrl + "api/events?hideNoise=1", 2000, out err);
                if (evResp != null) st.Events = ExtractDictList(evResp, "events");
            }
            if (st.ActiveTab == 3)
            {
                string lvl = LogLevels[st.LogLevelIdx];
                Dictionary<string, object> lgResp = HttpGetJson(st.BaseUrl + "api/logs?level=" + lvl, 2000, out err);
                if (lgResp != null)
                {
                    st.Logs = ExtractDictList(lgResp, "entries");
                    st.LogTotal = JsonUtil.GetInt(lgResp, "total", st.Logs.Count);
                    st.LogPath = JsonUtil.GetString(lgResp, "logPath", "");
                }
            }

            int count = GetCurrentItemCount(st);
            if (count <= 0) st.SelectedIndex = 0;
            else if (st.SelectedIndex >= count) st.SelectedIndex = count - 1;
        }

        private static void Render(TuiState st)
        {
            int w = GetConsoleWidth();
            int h = GetConsoleHeight();
            if (w < 48) w = 48;
            if (h < 16) h = 16;

            bool resized = (st.LastWidth != 0 && (st.LastWidth != w || st.LastHeight != h));
            st.LastWidth = w;
            st.LastHeight = h;

            if (!EnableVtIfSupported())
            {
                RenderPlainFallback(st, w, h);
                return;
            }

            int inner = w - 2;
            // Fixed chrome rows:
            //   0: ╭───╮  (header top)
            //   1: │ header │
            //   2: ╰───╯  (header bottom)
            //   3: tab bar
            //   4: ╭───╮  (body top)
            //   5 .. h-4: body rows  => count = h - 8
            //   h-3: ╰───╯ (body bottom)
            //   h-2: hotkey badges
            //   h-1: status line
            int bodyRows = Math.Max(4, h - 8);

            bool lanActive = st.ServerInfo != null && JsonUtil.GetBool(st.ServerInfo, "lanActive", false);
            bool connected = st.CameraStatus != null && JsonUtil.GetBool(st.CameraStatus, "Connected", false);
            string camModel = connected ? JsonUtil.GetString(st.CameraStatus, "DeviceModel", "") : "";
            string camIp = connected ? JsonUtil.GetString(st.CameraStatus, "CameraIp", "") : "";
            string camBadge = connected
                ? (FG_OK + "● ONLINE" + (string.IsNullOrEmpty(camModel) ? "" : (" " + ClipPlain(camModel, 18))) + (string.IsNullOrEmpty(camIp) ? "" : (" (" + camIp + ")")))
                : (FG_MUTED + "○ OFFLINE");

            string standMode = st.StandState != null ? JsonUtil.GetString(st.StandState, "Mode", "idle").ToLowerInvariant() : "idle";
            bool standPaused = st.StandState != null && JsonUtil.GetBool(st.StandState, "Paused", false);
            string standChip;
            if (standPaused) standChip = FG_WARN + "⏸ PAUSE";
            else if (standMode == "show") standChip = FG_OK + "▶ SHOW";
            else if (standMode == "black") standChip = FG_WARN + "◫ PAUSE";
            else standChip = FG_MUTED + "■ IDLE";

            int evCount = st.CameraStatus != null ? JsonUtil.GetInt(st.CameraStatus, "EventCount", st.Events.Count) : st.Events.Count;

            StringBuilder sb = new StringBuilder(w * h * 3);
            sb.Append(resized ? "\x1b[2J\x1b[H" : "\x1b[H");

            // Row 0: Header top border
            sb.Append(BG_APP).Append(FG_LINE).Append(BG_PANEL).Append('╭').Append(new string('─', inner)).Append('╮').Append(RST).Append("\x1b[2;1H");

            // Row 1: Header content
            string brand = BG_ACCENT + FG_ON_ACC + BOLD + " ART Spot " + RST + BG_PANEL;
            string srvInfo = "  " + FG_DIM + st.BaseUrl.TrimEnd('/') + (lanActive ? (FG_OK + " [LAN]") : "");
            string rightSide = camBadge + FG_LINE + "  │  " + standChip + FG_LINE + "  │  " + FG_DIM + "Соб: " + FG_MAIN + evCount + " ";
            string leftSide = " " + brand + srvInfo;
            int gap = inner - VisibleLength(leftSide) - VisibleLength(rightSide);
            if (gap < 1)
            {
                // Compact header if narrow console
                leftSide = " " + brand + " " + FG_DIM + (lanActive ? "LAN " : "") + ":" + st.Port;
                gap = inner - VisibleLength(leftSide) - VisibleLength(rightSide);
                if (gap < 1) gap = 1;
            }
            AppendBoxRow(sb, leftSide + new string(' ', gap) + rightSide, w, BG_PANEL);

            // Row 2: Header bottom border
            sb.Append(FG_LINE).Append(BG_PANEL).Append('╰').Append(new string('─', inner)).Append('╯').Append(RST).Append('\n');

            // Row 3: Tab bar
            string[] tabLabels = new string[] { "[1] Камера", "[2] Стенд", "[3] События", "[4] Логи" };
            StringBuilder tb = new StringBuilder();
            tb.Append(BG_APP).Append(' ');
            for (int i = 0; i < tabLabels.Length; i++)
            {
                if (i == st.ActiveTab)
                {
                    tb.Append(BG_BED).Append(FG_ACCENT).Append(BOLD).Append(' ').Append(tabLabels[i]).Append(' ').Append(RST).Append(BG_APP);
                }
                else
                {
                    tb.Append(BG_APP).Append(FG_TAB_DIM).Append(' ').Append(tabLabels[i]).Append(' ').Append(RST).Append(BG_APP);
                }
                tb.Append(' ');
            }
            string ownerHint = st.OwnsServer ? "локальный сервер" : "общий сервер";
            int tabGap = w - VisibleLength(tb.ToString()) - ownerHint.Length - 2;
            if (tabGap > 1)
            {
                tb.Append(new string(' ', tabGap)).Append(FG_MUTED).Append(ownerHint).Append(' ');
            }
            sb.Append(PadAnsiLine(tb.ToString(), w, BG_APP)).Append(RST).Append('\n');

            // Row 4: Body top border
            sb.Append(FG_LINE).Append(BG_PANEL).Append('╭').Append(new string('─', inner)).Append('╮').Append(RST).Append('\n');

            // Rows 5 .. h-4: Active tab body
            int drawn = 0;
            if (st.ActiveTab == 0) drawn = RenderCameraTabVt(st, sb, w, bodyRows);
            else if (st.ActiveTab == 1) drawn = RenderStandTabVt(st, sb, w, bodyRows);
            else if (st.ActiveTab == 2) drawn = RenderEventsTabVt(st, sb, w, bodyRows);
            else drawn = RenderLogsTabVt(st, sb, w, bodyRows);

            for (int i = drawn; i < bodyRows; i++)
            {
                AppendBoxRow(sb, "", w, BG_PANEL);
            }

            // Row h-3: Body bottom border
            sb.Append(FG_LINE).Append(BG_PANEL).Append('╰').Append(new string('─', inner)).Append('╯').Append(RST).Append('\n');

            // Row h-2: Hotkey badges (all strictly <= 100 visible chars)
            string hk = BuildHotkeyBadges(st);
            sb.Append(PadAnsiLine(BG_APP + " " + hk, w, BG_APP)).Append(RST).Append('\n');

            // Row h-1: Status bar (w-1 to avoid terminal auto-scroll on last cell)
            string msg = string.IsNullOrEmpty(st.LastApiError) ? st.StatusMessage : ("API недоступен: " + st.LastApiError);
            bool isErr = st.StatusIsError || !string.IsNullOrEmpty(st.LastApiError);
            string stBg = isErr ? BG_ERR : BG_PANEL;
            string stAccent = isErr ? FG_ERR : FG_ACCENT;
            string stText = isErr ? FG_ERR : FG_DIM;
            string stLine = stBg + stAccent + " ▌ " + stText + ClipPlain(msg, Math.Max(4, w - 5));
            sb.Append(PadAnsiLine(stLine, Math.Max(1, w - 1), stBg)).Append(RST);

            try
            {
                Console.Write(sb.ToString());
            }
            catch
            {
            }
        }

        private static string BuildHotkeyBadges(TuiState st)
        {
            if (st.ActiveTab == 0)
            {
                return Badge("Enter", "Подкл") + " " + Badge("C", "Вручн") + " " + Badge("X", "Откл") + " " +
                       Badge("M", "Мон") + " " + Badge("P", "Probe") + " " + Badge("D", "Демо") + " " +
                       Badge("S", "Стенд") + " " + Badge("W", "Web") + " " + Badge("Q", "Выход");
            }
            if (st.ActiveTab == 1)
            {
                return Badge("Enter", "Пуск") + " " + Badge("Space", "Пауза") + " " + Badge("←/→", "Файл") + " " +
                       Badge("K", "Чёрн") + " " + Badge("T", "Стоп") + " " + Badge("S", "Стенд") + " " +
                       Badge("O", "Браузер") + " " + Badge("Q", "Выход");
            }
            if (st.ActiveTab == 2)
            {
                return Badge("Enter", "Детали") + " " + Badge("I", ".pcapng") + " " + Badge("V", "Пруф") + " " +
                       Badge("D", "Демо") + " " + Badge("E", "Очист") + " " + Badge("S", "Стенд") + " " +
                       Badge("R", "Обнов") + " " + Badge("Q", "Выход");
            }
            return Badge("F", "Фильтр:" + LogLevels[st.LogLevelIdx]) + " " + Badge("E", "Очист") + " " +
                   Badge("↑↓", "Скролл") + " " + Badge("R", "Обнов") + " " + Badge("S", "Стенд") + " " +
                   Badge("W", "Web") + " " + Badge("Q", "Выход");
        }

        private static string Badge(string key, string label)
        {
            return BG_CHIP + FG_ACCENT + " " + key + " " + BG_APP + FG_DIM + " " + label;
        }

        private static int RenderCameraTabVt(TuiState st, StringBuilder sb, int w, int bodyRows)
        {
            int drawn = 0;
            int inner = w - 2;
            string standUrl = st.ServerInfo != null ? JsonUtil.GetString(st.ServerInfo, "standUrl", st.BaseUrl + "stand") : (st.BaseUrl + "stand");
            string cfgPath = st.ServerInfo != null ? JsonUtil.GetString(st.ServerInfo, "configPath", "-") : "-";
            string logPath = st.ServerInfo != null ? JsonUtil.GetString(st.ServerInfo, "logPath", "-") : "-";
            bool lanActive = st.ServerInfo != null && JsonUtil.GetBool(st.ServerInfo, "lanActive", false);
            string lanWarn = st.ServerInfo != null ? JsonUtil.GetString(st.ServerInfo, "lanWarning", "") : "";

            AppendBoxRow(sb, " " + FG_MUTED + "СЕРВЕР  " + FG_MAIN + st.BaseUrl + FG_MUTED + "  ·  Стенд: " + FG_INFO + standUrl, w, BG_PANEL); drawn++;
            if (lanActive && st.ServerInfo != null)
            {
                string lanStr = JoinList(st.ServerInfo, "lanUrls");
                AppendBoxRow(sb, " " + FG_MUTED + "LAN     " + FG_OK + (string.IsNullOrEmpty(lanStr) ? "активен" : lanStr), w, BG_PANEL); drawn++;
            }
            else if (!string.IsNullOrEmpty(lanWarn))
            {
                AppendBoxRow(sb, " " + FG_MUTED + "LAN     " + FG_WARN + ClipPlain(lanWarn, Math.Max(10, inner - 10)), w, BG_PANEL); drawn++;
            }
            AppendBoxRow(sb, " " + FG_MUTED + "ПРОФИЛЬ " + FG_DIM + ClipPlain(cfgPath, Math.Max(10, inner - 10)), w, BG_PANEL); drawn++;
            AppendBoxRow(sb, " " + FG_MUTED + "ЛОГИ    " + FG_DIM + ClipPlain(logPath, Math.Max(10, inner - 10)), w, BG_PANEL); drawn++;

            if (st.CameraStatus != null)
            {
                bool conn = JsonUtil.GetBool(st.CameraStatus, "Connected", false);
                bool poll = JsonUtil.GetBool(st.CameraStatus, "Polling", false);
                string model = JsonUtil.GetString(st.CameraStatus, "DeviceModel", "");
                string fw = JsonUtil.GetString(st.CameraStatus, "FirmwareVersion", "");
                int hb = JsonUtil.GetInt(st.CameraStatus, "HeartbeatOkCount", 0);
                string le = JsonUtil.GetString(st.CameraStatus, "LastError", "");
                string camCol = conn ? FG_OK : FG_MUTED;
                string pollCol = poll ? FG_OK : FG_MUTED;
                string camDetails = conn
                    ? (FG_MUTED + "  ·  " + FG_MAIN + ClipPlain(string.IsNullOrEmpty(model) ? "—" : model, 24) + FG_MUTED + "  FW: " + FG_DIM + (string.IsNullOrEmpty(fw) ? "—" : fw) + FG_MUTED + "  HB: " + FG_DIM + hb)
                    : (FG_MUTED + "  ·  HB: " + FG_DIM + hb);
                AppendBoxRow(sb, " " + FG_MUTED + "КАМЕРА  " + camCol + (conn ? "● ONLINE" : "○ OFFLINE") + camDetails + FG_MUTED + "  ·  Монитор: " + pollCol + (poll ? "ON" : "OFF"), w, BG_PANEL); drawn++;
                if (!string.IsNullOrEmpty(le))
                {
                    AppendBoxRow(sb, " " + FG_MUTED + "ОШИБКА  " + FG_ERR + ClipPlain(le, Math.Max(10, inner - 10)), w, BG_PANEL); drawn++;
                }
            }

            AppendDividerRow(sb, w); drawn++;
            AppendBoxRow(sb, " " + FG_ACCENT + BOLD + "Сохранённые профили камер" + RST + BG_PANEL + FG_MUTED + " (" + st.Cameras.Count + ") — Enter для подключения:", w, BG_PANEL); drawn++;

            int listH = Math.Max(1, bodyRows - drawn);
            AdjustScroll(st, st.Cameras.Count, listH);

            if (st.Cameras.Count == 0)
            {
                AppendBoxRow(sb, "   " + FG_MUTED + "(список пуст — нажмите C для подключения по IP)", w, BG_PANEL); drawn++;
                return drawn;
            }

            for (int r = 0; r < listH; r++)
            {
                int idx = st.ScrollOffset + r;
                if (idx >= st.Cameras.Count) break;
                Dictionary<string, object> c = st.Cameras[idx];
                bool sel = idx == st.SelectedIndex;
                string name = ClipPlain(JsonUtil.GetString(c, "Name", "Без имени"), 28);
                string endpoint = JsonUtil.GetString(c, "Protocol", "http") + "://" + JsonUtil.GetString(c, "Ip", "") + ":" + JsonUtil.GetInt(c, "Port", 80);
                string user = JsonUtil.GetString(c, "Username", "admin");
                string rowBg = sel ? BG_BED : BG_PANEL;
                string marker = sel ? (FG_ACCENT + "▌ ") : "  ";
                string text = marker + (sel ? (FG_MAIN + BOLD) : FG_MAIN) + string.Format("{0,-28}", name) + RST + rowBg + "  " + FG_INFO + string.Format("{0,-28}", ClipPlain(endpoint, 28)) + "  " + FG_MUTED + user;
                AppendBoxRow(sb, text, w, rowBg);
                drawn++;
            }
            return drawn;
        }

        private static int RenderStandTabVt(TuiState st, StringBuilder sb, int w, int bodyRows)
        {
            int drawn = 0;
            string mode = st.StandState != null ? JsonUtil.GetString(st.StandState, "Mode", "idle").ToUpperInvariant() : "IDLE";
            bool paused = st.StandState != null && JsonUtil.GetBool(st.StandState, "Paused", false);
            string rawTitle = st.StandState != null ? JsonUtil.GetString(st.StandState, "ActivePresetTitle", "") : "";
            bool emptyTitle = string.IsNullOrEmpty(rawTitle) || string.IsNullOrEmpty(rawTitle.Trim()) || rawTitle.Trim() == "-";
            string titleDisplay = emptyTitle ? (FG_MUTED + "не выбран") : (FG_MAIN + ClipPlain(rawTitle, 36));
            int curIdx = st.StandState != null ? JsonUtil.GetInt(st.StandState, "CurrentIndex", -1) : -1;
            int total = st.StandState != null ? JsonUtil.GetInt(st.StandState, "TotalItems", 0) : 0;

            string mCol = paused ? FG_WARN : (mode == "SHOW" ? FG_OK : FG_MUTED);
            AppendBoxRow(sb, " " + FG_MUTED + "СТЕНД   " + mCol + BOLD + mode + (paused ? " (PAUSED)" : "") + RST + BG_PANEL + FG_MUTED + "  ·  " + titleDisplay + FG_MUTED + "  ·  Файл: " + FG_DIM + (curIdx + 1) + "/" + total, w, BG_PANEL); drawn++;
            AppendDividerRow(sb, w); drawn++;

            int listH = Math.Max(1, bodyRows - drawn);
            AdjustScroll(st, st.Presets.Count, listH);

            string activePid = st.StandState != null ? JsonUtil.GetString(st.StandState, "ActivePresetId", "") : "";
            for (int r = 0; r < listH; r++)
            {
                int idx = st.ScrollOffset + r;
                if (idx >= st.Presets.Count) break;
                Dictionary<string, object> p = st.Presets[idx];
                string pid = JsonUtil.GetString(p, "Id", "");
                List<Dictionary<string, object>> vars = ExtractDictList(p, "Variants");
                bool isActive = !string.IsNullOrEmpty(activePid) && string.Equals(activePid, pid, StringComparison.OrdinalIgnoreCase);
                bool sel = idx == st.SelectedIndex;

                string rowBg = sel ? BG_BED : BG_PANEL;
                string marker = sel ? (FG_ACCENT + "▌") : (isActive ? (FG_OK + "●") : " ");
                string code = ClipPlain(JsonUtil.GetString(p, "Code", pid.ToUpperInvariant()), 12);
                string pTitle = ClipPlain(JsonUtil.GetString(p, "Title", pid), 30);
                string kind = JsonUtil.GetString(p, "Kind", "video");

                string favLabel = "";
                for (int vi = 0; vi < vars.Count; vi++)
                {
                    if (JsonUtil.GetBool(vars[vi], "IsFavorite", false))
                    {
                        favLabel = JsonUtil.GetString(vars[vi], "Label", "");
                        break;
                    }
                }
                if (string.IsNullOrEmpty(favLabel) && vars.Count > 0) favLabel = JsonUtil.GetString(vars[0], "Label", "");

                string codeCol = isActive ? FG_OK : (sel ? FG_ACCENT : FG_DIM);
                string titleCol = sel ? (FG_MAIN + BOLD) : (isActive ? FG_OK : FG_MAIN);
                string text = marker + " " + codeCol + string.Format("[{0,-12}]", code) + RST + rowBg + " " + titleCol + string.Format("{0,-30}", pTitle) + RST + rowBg + "  " + FG_MUTED + string.Format("{0,-12}", ClipPlain(kind, 12)) + "  " + FG_DIM + string.Format("вар: {0}", vars.Count) + (string.IsNullOrEmpty(favLabel) ? "" : ("  " + FG_WARN + "★ " + FG_DIM + ClipPlain(favLabel, 18)));
                AppendBoxRow(sb, text, w, rowBg);
                drawn++;
            }
            return drawn;
        }

        private static int RenderEventsTabVt(TuiState st, StringBuilder sb, int w, int bodyRows)
        {
            int drawn = 0;
            AppendBoxRow(sb, "   " + FG_MUTED + string.Format("{0,-12} {1,-12} {2,-6} {3,-12} {4,-10} {5}", "ВРЕМЯ", "ДЕТЕКТОР", "BBOX", "RULE", "ИСТОЧНИК", "СВОДКА"), w, BG_PANEL); drawn++;
            AppendDividerRow(sb, w); drawn++;

            int detailRows = 3;
            int listH = Math.Max(1, bodyRows - drawn - detailRows - 1);
            AdjustScroll(st, st.Events.Count, listH);

            if (st.Events.Count == 0)
            {
                AppendBoxRow(sb, "   " + FG_MUTED + "(событий пока нет — нажмите D для демо или I для импорта .pcapng)", w, BG_PANEL);
                drawn++;
            }
            else
            {
                for (int r = 0; r < listH; r++)
                {
                    int idx = st.ScrollOffset + r;
                    if (idx >= st.Events.Count) break;
                    Dictionary<string, object> ev = st.Events[idx];
                    bool sel = idx == st.SelectedIndex;
                    string bboxBadge = GetBBoxBadge(ev);
                    string rules = JoinList(ev, "Rules");
                    if (string.IsNullOrEmpty(rules)) rules = "-";
                    string src = JsonUtil.GetString(ev, "SourceTag", "-");
                    if (string.IsNullOrEmpty(src)) src = "live";

                    string rowBg = sel ? BG_BED : BG_PANEL;
                    string marker = sel ? (FG_ACCENT + "▌ ") : "  ";
                    string bCol = bboxBadge == "OK" ? FG_OK : (bboxBadge == "FAIL" || bboxBadge == "EMPTY" ? FG_ERR : FG_MUTED);
                    string rCol = rules == "-" ? FG_MUTED : FG_OK;
                    int sumMax = Math.Max(8, w - 62);

                    string text = marker + FG_DIM + string.Format("{0,-12}", ClipPlain(JsonUtil.GetString(ev, "ReceivedAt", ""), 12)) + " "
                        + (sel ? (FG_MAIN + BOLD) : FG_MAIN) + string.Format("{0,-12}", ClipPlain(JsonUtil.GetString(ev, "Detector", ""), 12)) + RST + rowBg + " "
                        + bCol + string.Format("{0,-6}", bboxBadge) + " "
                        + rCol + string.Format("{0,-12}", ClipPlain(rules, 12)) + " "
                        + FG_INFO + string.Format("{0,-10}", ClipPlain(src, 10)) + " "
                        + FG_DIM + ClipPlain(JsonUtil.GetString(ev, "Summary", ""), sumMax);
                    AppendBoxRow(sb, text, w, rowBg);
                    drawn++;
                }
            }

            while (drawn < bodyRows - detailRows - 1)
            {
                AppendBoxRow(sb, "", w, BG_PANEL);
                drawn++;
            }

            AppendDividerRow(sb, w); drawn++;
            if (st.Events.Count > 0)
            {
                Dictionary<string, object> sel = st.Events[ClampIndex(st.SelectedIndex, st.Events.Count)];
                string bBadge = GetBBoxBadge(sel);
                string bCol = bBadge == "OK" ? FG_OK : (bBadge == "FAIL" ? FG_ERR : FG_MUTED);
                AppendBoxRow(sb, " " + FG_MUTED + "BBox   : " + bCol + ClipPlain(FormatBBoxLine(sel), Math.Max(10, w - 13)), w, BG_PANEL); drawn++;
                AppendBoxRow(sb, " " + FG_MUTED + "Кадр   : " + FG_DIM + "declared " + JsonUtil.GetInt(sel, "DeclaredWidth", 0) + "x" + JsonUtil.GetInt(sel, "DeclaredHeight", 0)
                    + "  ·  actual " + JsonUtil.GetInt(sel, "ActualWidth", 0) + "x" + JsonUtil.GetInt(sel, "ActualHeight", 0)
                    + "  ·  crop " + JsonUtil.GetInt(sel, "CropWidth", 0) + "x" + JsonUtil.GetInt(sel, "CropHeight", 0), w, BG_PANEL); drawn++;
                string rules = JoinList(sel, "Rules");
                AppendBoxRow(sb, " " + FG_MUTED + "Rules  : " + (string.IsNullOrEmpty(rules) ? (FG_MUTED + "-") : (FG_OK + rules)) + FG_MUTED + "  ·  " + FG_DIM + ClipPlain(JsonUtil.GetString(sel, "Summary", ""), Math.Max(10, w - 30)), w, BG_PANEL); drawn++;
            }
            else
            {
                AppendBoxRow(sb, " " + FG_MUTED + "Выберите событие для просмотра BBox и размеров кадра.", w, BG_PANEL); drawn++;
                AppendBoxRow(sb, "", w, BG_PANEL); drawn++;
                AppendBoxRow(sb, "", w, BG_PANEL); drawn++;
            }
            return drawn;
        }

        private static int RenderLogsTabVt(TuiState st, StringBuilder sb, int w, int bodyRows)
        {
            int drawn = 0;
            string curLvl = LogLevels[st.LogLevelIdx];
            string lCol = curLvl == "ERROR" ? FG_ERR : (curLvl == "WARN" ? FG_WARN : (curLvl == "INFO" ? FG_OK : FG_ACCENT));
            AppendBoxRow(sb, " " + FG_MUTED + "ФИЛЬТР  " + lCol + BOLD + curLvl + RST + BG_PANEL + FG_MUTED + "  ·  Записей: " + FG_MAIN + st.Logs.Count + "/" + st.LogTotal + FG_MUTED + "  ·  " + FG_DIM + ClipPlain(st.LogPath, Math.Max(10, w - 38)), w, BG_PANEL); drawn++;
            AppendDividerRow(sb, w); drawn++;

            int listH = Math.Max(1, bodyRows - drawn);
            AdjustScroll(st, st.Logs.Count, listH);

            if (st.Logs.Count == 0)
            {
                AppendBoxRow(sb, "   " + FG_MUTED + "(записей по выбранному фильтру нет)", w, BG_PANEL);
                drawn++;
                return drawn;
            }

            for (int r = 0; r < listH; r++)
            {
                int idx = st.ScrollOffset + r;
                if (idx >= st.Logs.Count) break;
                Dictionary<string, object> lg = st.Logs[idx];
                bool sel = idx == st.SelectedIndex;
                string lvl = JsonUtil.GetString(lg, "Level", "INFO").ToUpperInvariant();
                string t = JsonUtil.GetString(lg, "Time", "");
                if (t.Length > 19) t = t.Substring(11, 12);
                string lvlCol = lvl == "ERROR" ? FG_ERR : (lvl == "WARN" ? FG_WARN : FG_OK);
                string rowBg = sel ? BG_BED : BG_PANEL;
                string marker = sel ? (FG_ACCENT + "▌ ") : "  ";
                int msgMax = Math.Max(10, w - 40);

                string text = marker + FG_MUTED + string.Format("{0,-12}", t) + " "
                    + lvlCol + string.Format("{0,-5}", ClipPlain(lvl, 5)) + " "
                    + FG_INFO + string.Format("{0,-13}", ClipPlain(JsonUtil.GetString(lg, "Source", ""), 13)) + " "
                    + FG_MAIN + ClipPlain(JsonUtil.GetString(lg, "Message", ""), msgMax);
                AppendBoxRow(sb, text, w, rowBg);
                drawn++;
            }
            return drawn;
        }

        private static void AppendDividerRow(StringBuilder sb, int w)
        {
            sb.Append(FG_LINE).Append(BG_PANEL).Append('├').Append(new string('─', w - 2)).Append('┤').Append(RST).Append('\n');
        }

        private static void AppendBoxRow(StringBuilder sb, string content, int w, string bg)
        {
            int inner = w - 2;
            sb.Append(FG_LINE).Append(BG_PANEL).Append('│');
            sb.Append(PadAnsiLine(bg + content, inner, bg));
            sb.Append(FG_LINE).Append(BG_PANEL).Append('│').Append(RST).Append('\n');
        }

        internal static string PadAnsiLine(string text, int targetWidth, string fillBg)
        {
            if (targetWidth <= 0) return "";
            StringBuilder outSb = new StringBuilder(text.Length + 32);
            int vis = 0;
            int i = 0;
            while (i < text.Length)
            {
                char ch = text[i];
                if (ch == '\x1b' && i + 1 < text.Length && text[i + 1] == '[')
                {
                    int end = text.IndexOf('m', i + 2);
                    if (end >= 0)
                    {
                        outSb.Append(text, i, end - i + 1);
                        i = end + 1;
                        continue;
                    }
                }
                if (ch == '\r' || ch == '\n' || ch == '\t')
                {
                    ch = ' ';
                }
                if (vis < targetWidth)
                {
                    outSb.Append(ch);
                    vis++;
                }
                i++;
            }
            if (vis < targetWidth)
            {
                outSb.Append(fillBg);
                outSb.Append(' ', targetWidth - vis);
            }
            return outSb.ToString();
        }

        internal static int VisibleLength(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            int vis = 0;
            int i = 0;
            while (i < text.Length)
            {
                if (text[i] == '\x1b' && i + 1 < text.Length && text[i + 1] == '[')
                {
                    int end = text.IndexOf('m', i + 2);
                    if (end >= 0)
                    {
                        i = end + 1;
                        continue;
                    }
                }
                vis++;
                i++;
            }
            return vis;
        }

        private static string ClipPlain(string s, int maxLen)
        {
            string clean = (s ?? "").Replace("\r", " ").Replace("\n", " ").Replace("\t", " ").Replace("\x1b", "");
            if (clean.Length <= maxLen) return clean;
            if (maxLen <= 1) return clean.Substring(0, Math.Max(0, maxLen));
            return clean.Substring(0, maxLen - 1) + "…";
        }

        private static string Clip(string s, int maxLen)
        {
            return ClipPlain(s, maxLen);
        }

        private static void RenderPlainFallback(TuiState st, int w, int h)
        {
            bool lanActive = st.ServerInfo != null && JsonUtil.GetBool(st.ServerInfo, "lanActive", false);
            string topLine = " ART Spot · TUI  |  " + st.BaseUrl + (lanActive ? " [LAN]" : "");
            WritePlainRow(0, PadClip(topLine, w), ConsoleColor.White, ConsoleColor.DarkMagenta);
            int bodyRows = Math.Max(4, h - 5);
            for (int i = 0; i < bodyRows; i++) WritePlainRow(2 + i, PadClip("", w), ConsoleColor.Gray, ConsoleColor.Black);
            string hotkeys;
            if (st.ActiveTab == 0) hotkeys = " [Enter] Подкл  [C] Вручн  [X] Откл  [M] Мон  [P] Probe  [D] Демо  [S] Стенд  [W] Web  [Q] Выход";
            else if (st.ActiveTab == 1) hotkeys = " [Enter] Пуск  [Space] Пауза  [←/→] Файл  [K] Чёрн  [T] Стоп  [S] Стенд  [O] Браузер  [Q] Выход";
            else if (st.ActiveTab == 2) hotkeys = " [Enter] Детали  [I] .pcapng  [V] Пруф  [D] Демо  [E] Очист  [S] Стенд  [R] Обнов  [Q] Выход";
            else hotkeys = " [F] Фильтр (" + LogLevels[st.LogLevelIdx] + ")  [E] Очист  [↑↓] Скролл  [R] Обнов  [S] Стенд  [W] Web  [Q] Выход";
            WritePlainRow(h - 2, PadClip(hotkeys, w), ConsoleColor.Black, ConsoleColor.Gray);
            WritePlainRow(h - 1, PadClip(" " + st.StatusMessage, Math.Max(1, w - 1)), ConsoleColor.Cyan, ConsoleColor.DarkBlue);
        }

        private static string GetBBoxBadge(Dictionary<string, object> ev)
        {
            Dictionary<string, object> bbox = JsonUtil.GetDict(ev, "BBox");
            if (bbox == null) return "-";
            bool hasBox = JsonUtil.GetBool(bbox, "HasBox", false);
            bool hasEmpty = JsonUtil.GetBool(bbox, "HasEmptyCoords", false);
            if (!hasBox) return hasEmpty ? "EMPTY" : "-";
            bool inBounds = JsonUtil.GetBool(bbox, "InBounds", false);
            bool resMatch = JsonUtil.GetBool(bbox, "ResolutionMatch", false);
            return (inBounds && resMatch) ? "OK" : "FAIL";
        }

        private static string FormatBBoxLine(Dictionary<string, object> ev)
        {
            Dictionary<string, object> bbox = JsonUtil.GetDict(ev, "BBox");
            if (bbox == null) return "нет данных";
            bool hasBox = JsonUtil.GetBool(bbox, "HasBox", false);
            string tl = JsonUtil.GetString(bbox, "RawTopLeft", "");
            string br = JsonUtil.GetString(bbox, "RawBottomRight", "");
            if (!hasBox) return "нет (" + tl + " / " + br + ")";
            return "[" + GetBBoxBadge(ev) + "] TL=" + tl + " BR=" + br
                + " (" + JsonUtil.GetInt(bbox, "Width", 0) + "x" + JsonUtil.GetInt(bbox, "Height", 0)
                + ", InBounds=" + (JsonUtil.GetBool(bbox, "InBounds", false) ? "yes" : "no")
                + ", ResMatch=" + (JsonUtil.GetBool(bbox, "ResolutionMatch", false) ? "yes" : "no") + ")";
        }

        private static void AdjustScroll(TuiState st, int count, int viewHeight)
        {
            if (count <= 0 || viewHeight <= 0) { st.ScrollOffset = 0; return; }
            if (st.SelectedIndex < st.ScrollOffset) st.ScrollOffset = st.SelectedIndex;
            if (st.SelectedIndex >= st.ScrollOffset + viewHeight) st.ScrollOffset = st.SelectedIndex - viewHeight + 1;
            int maxScroll = Math.Max(0, count - viewHeight);
            if (st.ScrollOffset > maxScroll) st.ScrollOffset = maxScroll;
            if (st.ScrollOffset < 0) st.ScrollOffset = 0;
        }

        private static int ClampIndex(int idx, int count)
        {
            if (count <= 0) return 0;
            if (idx < 0) return 0;
            if (idx >= count) return count - 1;
            return idx;
        }

        private static void SetStatus(TuiState st, string msg, bool isErr)
        {
            st.StatusMessage = msg;
            st.StatusIsError = isErr;
        }

        private static void WritePlainRow(int row, string text, ConsoleColor fg, ConsoleColor bg)
        {
            try
            {
                if (row < 0) return;
                Console.SetCursorPosition(0, row);
                Console.ForegroundColor = fg;
                Console.BackgroundColor = bg;
                Console.Write(text);
                Console.ResetColor();
            }
            catch
            {
            }
        }

        private static int GetConsoleWidth()
        {
            try { return Math.Max(48, Console.WindowWidth); }
            catch { return 110; }
        }

        private static int GetConsoleHeight()
        {
            try { return Math.Max(16, Console.WindowHeight); }
            catch { return 32; }
        }

        private static string PadClip(string s, int width)
        {
            if (width <= 0) return "";
            string clean = (s ?? "").Replace("\r", " ").Replace("\n", " ").Replace("\t", " ");
            if (clean.Length > width) return clean.Substring(0, width);
            if (clean.Length < width) return clean + new string(' ', width - clean.Length);
            return clean;
        }

        private static string JoinList(Dictionary<string, object> dict, string key)
        {
            if (dict == null || !dict.ContainsKey(key)) return "";
            IList arr = JsonUtil.AsIList(dict[key]);
            if (arr == null || arr.Count == 0) return "";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < arr.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(Convert.ToString(arr[i]));
            }
            return sb.ToString();
        }

        private static List<Dictionary<string, object>> ExtractDictList(Dictionary<string, object> root, string key)
        {
            List<Dictionary<string, object>> res = new List<Dictionary<string, object>>();
            if (root == null || !root.ContainsKey(key)) return res;
            IList arr = JsonUtil.AsIList(root[key]);
            if (arr == null) return res;
            foreach (object item in arr)
            {
                Dictionary<string, object> d = JsonUtil.AsDict(item);
                if (d != null) res.Add(d);
            }
            return res;
        }

        private static string NormalizeBaseUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return "http://127.0.0.1:" + LocalServer.DefaultPort + "/";
            return url.EndsWith("/") ? url : (url + "/");
        }

        private static int ExtractPort(string url)
        {
            try
            {
                Uri u = new Uri(NormalizeBaseUrl(url));
                return u.Port;
            }
            catch
            {
                return LocalServer.DefaultPort;
            }
        }

        internal static bool OpenStandWindow(string exeDir, string baseUrl, int port, out string message)
        {
            string url = NormalizeBaseUrl(baseUrl);
            string dir = string.IsNullOrEmpty(exeDir) ? AppDomain.CurrentDomain.BaseDirectory : exeDir;
            string guiExe = Path.Combine(dir, "DetectorQALab.exe");
            int targetPort = port > 0 ? port : ExtractPort(url);

            if (File.Exists(guiExe))
            {
                try
                {
                    string args = "--stand" + (targetPort > 0 ? (" --port " + targetPort) : "");
                    ProcessStartInfo psi = new ProcessStartInfo(guiExe, args);
                    psi.UseShellExecute = true;
                    psi.WorkingDirectory = dir;
                    Process.Start(psi);
                    message = "Открыто окно стенда (DetectorQALab.exe " + args + ")";
                    return true;
                }
                catch (Exception ex)
                {
                    OpenUrl(url + "stand");
                    message = "Не удалось запустить DetectorQALab.exe (" + ex.Message + ") — открыт стенд в браузере.";
                    return false;
                }
            }

            OpenUrl(url + "stand");
            message = "DetectorQALab.exe не найден — открыт стенд в браузере: " + url + "stand";
            return false;
        }

        private static void OpenUrl(string url)
        {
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

        internal static Dictionary<string, object> HttpGetJson(string url, int timeoutMs, out string error)
        {
            error = "";
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "GET";
                req.Timeout = timeoutMs;
                req.ReadWriteTimeout = timeoutMs;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    string txt = sr.ReadToEnd();
                    return JsonUtil.AsDict(JsonUtil.DeserializeObj(txt));
                }
            }
            catch (WebException wex)
            {
                error = ReadWebError(wex);
                return null;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return null;
            }
        }

        internal static Dictionary<string, object> HttpPostJson(string url, object payload, int timeoutMs, out string error)
        {
            error = "";
            try
            {
                string json = JsonUtil.Serialize(payload ?? new Dictionary<string, object>());
                byte[] bytes = Encoding.UTF8.GetBytes(json);
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "POST";
                req.ContentType = "application/json; charset=utf-8";
                req.ContentLength = bytes.Length;
                req.Timeout = timeoutMs;
                req.ReadWriteTimeout = timeoutMs;
                using (Stream reqStream = req.GetRequestStream())
                {
                    reqStream.Write(bytes, 0, bytes.Length);
                }
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    string txt = sr.ReadToEnd();
                    return JsonUtil.AsDict(JsonUtil.DeserializeObj(txt));
                }
            }
            catch (WebException wex)
            {
                error = ReadWebError(wex);
                return null;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return null;
            }
        }

        private static string ReadWebError(WebException wex)
        {
            try
            {
                if (wex.Response != null)
                {
                    using (StreamReader sr = new StreamReader(wex.Response.GetResponseStream(), Encoding.UTF8))
                    {
                        string body = sr.ReadToEnd();
                        Dictionary<string, object> d = JsonUtil.AsDict(JsonUtil.DeserializeObj(body));
                        if (d != null && d.ContainsKey("error")) return Convert.ToString(d["error"]);
                        if (!string.IsNullOrEmpty(body)) return body;
                    }
                }
            }
            catch
            {
            }
            return wex.Message;
        }
    }
}
