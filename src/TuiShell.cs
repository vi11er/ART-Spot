using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;

namespace DetectorQALab
{
    public static class TuiShell
    {
        private static readonly string[] LogLevels = new string[] { "ALL", "INFO", "WARN", "ERROR" };

        private class TuiState
        {
            public string BaseUrl = "http://127.0.0.1:18760/";
            public bool OwnsServer = false;
            public int ActiveTab = 0; // 0: Camera/Server, 1: Stand, 2: Events, 3: Logs
            public int SelectedIndex = 0;
            public int ScrollOffset = 0;
            public int LogLevelIdx = 0;
            public string StatusMessage = "Готово. Навигация: 1-4 / Tab, стрелки, R обновить, Q выход.";
            public bool StatusIsError = false;
            public string LastApiError = "";
            public DateTime LastRefresh = DateTime.MinValue;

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
            try { Console.OutputEncoding = Encoding.UTF8; } catch { }
            try { Console.InputEncoding = Encoding.UTF8; } catch { }
            try { Console.Title = "ART Spot — TUI"; } catch { }

            TuiState st = new TuiState();
            st.BaseUrl = NormalizeBaseUrl(baseUrl);
            st.OwnsServer = ownsServer;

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

            try
            {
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
                        // Redirected stdin: print snapshot and exit cleanly
                        PrintStatusSnapshot(st.BaseUrl, st.OwnsServer);
                        break;
                    }

                    if (hasKey)
                    {
                        bool needRender = true;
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
                            OpenUrl(st.BaseUrl + "stand");
                            SetStatus(st, "Открыт стенд: " + st.BaseUrl + "stand", false);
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

                        if (needRender)
                        {
                            Render(st);
                        }
                    }
                    else
                    {
                        if ((DateTime.UtcNow - st.LastRefresh).TotalMilliseconds >= 2000)
                        {
                            RefreshData(st);
                            Render(st);
                        }
                        Thread.Sleep(75);
                    }
                }
            }
            finally
            {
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
                if (vars.Count > 0) vid = JsonUtil.GetString(vars[0], "Id", "");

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
                lines.Add(new string('-', 72));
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
            while (true)
            {
                int w = GetConsoleWidth();
                int h = GetConsoleHeight();
                int bodyH = Math.Max(4, h - 4);
                if (scroll > Math.Max(0, lines.Count - bodyH)) scroll = Math.Max(0, lines.Count - bodyH);

                try { Console.Clear(); } catch { }
                WriteRow(0, PadClip("  " + title, w), ConsoleColor.White, ConsoleColor.DarkBlue);
                for (int r = 0; r < bodyH; r++)
                {
                    int idx = scroll + r;
                    string txt = idx < lines.Count ? lines[idx] : "";
                    WriteRow(1 + r, PadClip(" " + txt, w), ConsoleColor.Gray, ConsoleColor.Black);
                }
                WriteRow(1 + bodyH, PadClip(" [↑↓/PgUp/PgDn] Прокрутка  [Enter/Esc/Q] Закрыть (" + (scroll + 1) + "/" + Math.Max(1, lines.Count) + ")", Math.Max(1, w - 1)), ConsoleColor.Black, ConsoleColor.Gray);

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
            try
            {
                Console.SetCursorPosition(0, Math.Max(0, h - 1));
                Console.BackgroundColor = ConsoleColor.DarkBlue;
                Console.ForegroundColor = ConsoleColor.White;
                Console.Write(PadClip(prompt, w));
                Console.SetCursorPosition(Math.Min(prompt.Length, Math.Max(0, w - 1)), Math.Max(0, h - 1));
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
                        Console.Write(maskPassword ? '*' : k.KeyChar);
                    }
                }
            }
            finally
            {
                try { Console.CursorVisible = false; Console.ResetColor(); } catch { }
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
            if (w < 40) w = 40;
            if (h < 14) h = 14;

            // Header (rows 0..1)
            bool lanActive = st.ServerInfo != null && JsonUtil.GetBool(st.ServerInfo, "lanActive", false);
            string ownerTag = st.OwnsServer ? "локальный сервер" : "внешний сервер";
            string lanTag = lanActive ? " [LAN]" : "";
            string topLine = " ART Spot · TUI  |  " + st.BaseUrl + " (" + ownerTag + ")" + lanTag;
            WriteRow(0, PadClip(topLine, w), ConsoleColor.White, ConsoleColor.DarkMagenta);

            bool connected = st.CameraStatus != null && JsonUtil.GetBool(st.CameraStatus, "Connected", false);
            string camDesc = connected
                ? ("ONLINE " + JsonUtil.GetString(st.CameraStatus, "DeviceModel", "") + " (" + JsonUtil.GetString(st.CameraStatus, "CameraIp", "") + ")")
                : "OFFLINE";
            string standMode = st.StandState != null ? JsonUtil.GetString(st.StandState, "Mode", "idle").ToUpperInvariant() : "IDLE";
            bool standPaused = st.StandState != null && JsonUtil.GetBool(st.StandState, "Paused", false);
            if (standPaused) standMode += "/PAUSED";
            string standTitle = st.StandState != null ? JsonUtil.GetString(st.StandState, "ActivePresetTitle", "-") : "-";
            int evCount = st.CameraStatus != null ? JsonUtil.GetInt(st.CameraStatus, "EventCount", st.Events.Count) : st.Events.Count;
            string subLine = " Камера: " + camDesc + "  |  Стенд: " + standMode + " (" + Clip(standTitle, 28) + ")  |  Событий: " + evCount;
            WriteRow(1, PadClip(subLine, w), ConsoleColor.Gray, ConsoleColor.DarkGray);

            // Tab bar (row 2)
            RenderTabBar(st, 2, w);

            // Body (rows 3 .. h - 3)
            int bodyStart = 3;
            int bodyRows = h - 5; // 2 header + 1 tabs + 1 hotkeys + 1 status
            int drawn = 0;
            if (st.ActiveTab == 0) drawn = RenderCameraTab(st, bodyStart, w, bodyRows);
            else if (st.ActiveTab == 1) drawn = RenderStandTab(st, bodyStart, w, bodyRows);
            else if (st.ActiveTab == 2) drawn = RenderEventsTab(st, bodyStart, w, bodyRows);
            else drawn = RenderLogsTab(st, bodyStart, w, bodyRows);

            for (int i = drawn; i < bodyRows; i++)
            {
                WriteRow(bodyStart + i, PadClip("", w), ConsoleColor.Gray, ConsoleColor.Black);
            }

            // Hotkeys bar (row h - 2)
            string hotkeys;
            if (st.ActiveTab == 0) hotkeys = " [Enter] Подкл.  [C] Вручную  [X] Откл.  [M] Монитор  [P] Probe  [D] Демо  [W] Web  [S] Стенд  [Q] Выход";
            else if (st.ActiveTab == 1) hotkeys = " [Enter] Запуск  [Space] Пауза  [N/→] След.  [B/←] Пред.  [K] Чёрный  [T] Стоп  [O] Открыть стенд  [Q] Выход";
            else if (st.ActiveTab == 2) hotkeys = " [Enter] Детали  [I] Импорт .pcapng  [V] LPR-пруф  [D] Демо  [E] Очистить  [R] Обновить  [Q] Выход";
            else hotkeys = " [F] Фильтр (" + LogLevels[st.LogLevelIdx] + ")  [E] Очистить логи  [↑↓] Прокрутка  [R] Обновить  [W] Web  [Q] Выход";
            WriteRow(h - 2, PadClip(hotkeys, w), ConsoleColor.Black, ConsoleColor.Gray);

            // Status bar (row h - 1, width w-1 to avoid scroll)
            string msg = string.IsNullOrEmpty(st.LastApiError) ? st.StatusMessage : ("API недоступен: " + st.LastApiError);
            ConsoleColor fg = (st.StatusIsError || !string.IsNullOrEmpty(st.LastApiError)) ? ConsoleColor.White : ConsoleColor.Cyan;
            ConsoleColor bg = (st.StatusIsError || !string.IsNullOrEmpty(st.LastApiError)) ? ConsoleColor.DarkRed : ConsoleColor.DarkBlue;
            WriteRow(h - 1, PadClip(" " + msg, Math.Max(1, w - 1)), fg, bg);
        }

        private static void RenderTabBar(TuiState st, int row, int w)
        {
            string[] names = new string[]
            {
                " [1] Камера и сервер ",
                " [2] Стенд прогона ",
                " [3] События / LPR / Rule ",
                " [4] Журнал логов "
            };
            int used = 0;
            try
            {
                Console.SetCursorPosition(0, row);
                for (int i = 0; i < names.Length; i++)
                {
                    if (used >= w) break;
                    string chunk = names[i];
                    if (used + chunk.Length > w) chunk = chunk.Substring(0, w - used);
                    if (i == st.ActiveTab)
                    {
                        Console.BackgroundColor = ConsoleColor.Cyan;
                        Console.ForegroundColor = ConsoleColor.Black;
                    }
                    else
                    {
                        Console.BackgroundColor = ConsoleColor.Black;
                        Console.ForegroundColor = ConsoleColor.Gray;
                    }
                    Console.Write(chunk);
                    used += chunk.Length;
                }
                Console.BackgroundColor = ConsoleColor.Black;
                Console.ForegroundColor = ConsoleColor.DarkGray;
                if (used < w)
                {
                    Console.Write(new string('─', Math.Max(0, w - used)));
                }
                Console.ResetColor();
            }
            catch
            {
            }
        }

        private static int RenderCameraTab(TuiState st, int y0, int w, int bodyRows)
        {
            int drawn = 0;
            string standUrl = st.ServerInfo != null ? JsonUtil.GetString(st.ServerInfo, "standUrl", st.BaseUrl + "stand") : (st.BaseUrl + "stand");
            string cfgPath = st.ServerInfo != null ? JsonUtil.GetString(st.ServerInfo, "configPath", "-") : "-";
            string logPath = st.ServerInfo != null ? JsonUtil.GetString(st.ServerInfo, "logPath", "-") : "-";
            bool lanActive = st.ServerInfo != null && JsonUtil.GetBool(st.ServerInfo, "lanActive", false);
            string lanWarn = st.ServerInfo != null ? JsonUtil.GetString(st.ServerInfo, "lanWarning", "") : "";

            WriteRow(y0 + drawn, PadClip(" СЕРВЕР: " + st.BaseUrl + "  |  Стенд: " + standUrl, w), ConsoleColor.Yellow, ConsoleColor.Black); drawn++;
            if (lanActive && st.ServerInfo != null)
            {
                string lanStr = JoinList(st.ServerInfo, "lanUrls");
                WriteRow(y0 + drawn, PadClip(" LAN URL: " + (string.IsNullOrEmpty(lanStr) ? "активен" : lanStr), w), ConsoleColor.Green, ConsoleColor.Black); drawn++;
            }
            else if (!string.IsNullOrEmpty(lanWarn))
            {
                WriteRow(y0 + drawn, PadClip(" LAN: " + lanWarn, w), ConsoleColor.DarkYellow, ConsoleColor.Black); drawn++;
            }
            WriteRow(y0 + drawn, PadClip(" Профиль: " + cfgPath, w), ConsoleColor.DarkGray, ConsoleColor.Black); drawn++;
            WriteRow(y0 + drawn, PadClip(" Логи   : " + logPath, w), ConsoleColor.DarkGray, ConsoleColor.Black); drawn++;

            if (st.CameraStatus != null)
            {
                bool conn = JsonUtil.GetBool(st.CameraStatus, "Connected", false);
                bool poll = JsonUtil.GetBool(st.CameraStatus, "Polling", false);
                string model = JsonUtil.GetString(st.CameraStatus, "DeviceModel", "-");
                string fw = JsonUtil.GetString(st.CameraStatus, "FirmwareVersion", "-");
                int hb = JsonUtil.GetInt(st.CameraStatus, "HeartbeatOkCount", 0);
                string le = JsonUtil.GetString(st.CameraStatus, "LastError", "");
                WriteRow(y0 + drawn, PadClip(" КАМЕРА : " + (conn ? "ONLINE" : "OFFLINE") + " | Модель: " + model + " | FW: " + fw + " | HB: " + hb + " | Монитор: " + (poll ? "ON" : "OFF"), w), conn ? ConsoleColor.Green : ConsoleColor.Gray, ConsoleColor.Black); drawn++;
                if (!string.IsNullOrEmpty(le))
                {
                    WriteRow(y0 + drawn, PadClip(" Ошибка : " + le, w), ConsoleColor.Red, ConsoleColor.Black); drawn++;
                }
            }

            WriteRow(y0 + drawn, PadClip(new string('─', w), w), ConsoleColor.DarkGray, ConsoleColor.Black); drawn++;
            WriteRow(y0 + drawn, PadClip(" Сохранённые профили камер (" + st.Cameras.Count + ") — выберите стрелками и нажмите Enter:", w), ConsoleColor.Cyan, ConsoleColor.Black); drawn++;

            int listH = Math.Max(1, bodyRows - drawn);
            AdjustScroll(st, st.Cameras.Count, listH);

            if (st.Cameras.Count == 0)
            {
                WriteRow(y0 + drawn, PadClip("  (список пуст — нажмите C для подключения по IP)", w), ConsoleColor.DarkGray, ConsoleColor.Black); drawn++;
                return drawn;
            }

            for (int r = 0; r < listH; r++)
            {
                int idx = st.ScrollOffset + r;
                if (idx >= st.Cameras.Count) break;
                Dictionary<string, object> c = st.Cameras[idx];
                string line = string.Format(" {0} {1,-22} {2}://{3}:{4}  ({5})",
                    idx == st.SelectedIndex ? ">" : " ",
                    Clip(JsonUtil.GetString(c, "Name", "Без имени"), 22),
                    JsonUtil.GetString(c, "Protocol", "http"),
                    JsonUtil.GetString(c, "Ip", ""),
                    JsonUtil.GetInt(c, "Port", 80),
                    JsonUtil.GetString(c, "Username", "admin"));
                if (idx == st.SelectedIndex) WriteRow(y0 + drawn, PadClip(line, w), ConsoleColor.Black, ConsoleColor.Cyan);
                else WriteRow(y0 + drawn, PadClip(line, w), ConsoleColor.Gray, ConsoleColor.Black);
                drawn++;
            }
            return drawn;
        }

        private static int RenderStandTab(TuiState st, int y0, int w, int bodyRows)
        {
            int drawn = 0;
            string mode = st.StandState != null ? JsonUtil.GetString(st.StandState, "Mode", "idle").ToUpperInvariant() : "IDLE";
            bool paused = st.StandState != null && JsonUtil.GetBool(st.StandState, "Paused", false);
            string title = st.StandState != null ? JsonUtil.GetString(st.StandState, "ActivePresetTitle", "-") : "-";
            int curIdx = st.StandState != null ? JsonUtil.GetInt(st.StandState, "CurrentIndex", -1) : -1;
            int total = st.StandState != null ? JsonUtil.GetInt(st.StandState, "TotalItems", 0) : 0;

            WriteRow(y0 + drawn, PadClip(" СТЕНД: " + mode + (paused ? " (PAUSED)" : "") + "  |  " + title + "  |  Элемент: " + (curIdx + 1) + "/" + total, w), ConsoleColor.Yellow, ConsoleColor.Black); drawn++;
            WriteRow(y0 + drawn, PadClip(new string('─', w), w), ConsoleColor.DarkGray, ConsoleColor.Black); drawn++;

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
                string line = string.Format(" {0}{1} [{2,-9}] {3,-32} ({4}, вар.: {5})",
                    idx == st.SelectedIndex ? ">" : " ",
                    isActive ? "*" : " ",
                    Clip(JsonUtil.GetString(p, "Code", pid.ToUpperInvariant()), 9),
                    Clip(JsonUtil.GetString(p, "Title", pid), 32),
                    JsonUtil.GetString(p, "Kind", "video"),
                    vars.Count);
                if (idx == st.SelectedIndex) WriteRow(y0 + drawn, PadClip(line, w), ConsoleColor.Black, ConsoleColor.Cyan);
                else if (isActive) WriteRow(y0 + drawn, PadClip(line, w), ConsoleColor.Green, ConsoleColor.Black);
                else WriteRow(y0 + drawn, PadClip(line, w), ConsoleColor.Gray, ConsoleColor.Black);
                drawn++;
            }
            return drawn;
        }

        private static int RenderEventsTab(TuiState st, int y0, int w, int bodyRows)
        {
            int drawn = 0;
            WriteRow(y0 + drawn, PadClip(string.Format("   {0,-12} {1,-10} {2,-6} {3,-14} {4,-10} {5}", "ВРЕМЯ", "ДЕТЕКТОР", "BBOX", "RULE", "ИСТОЧНИК", "СВОДКА"), w), ConsoleColor.Yellow, ConsoleColor.Black); drawn++;
            WriteRow(y0 + drawn, PadClip(new string('─', w), w), ConsoleColor.DarkGray, ConsoleColor.Black); drawn++;

            int detailRows = 3;
            int listH = Math.Max(1, bodyRows - drawn - detailRows - 1);
            AdjustScroll(st, st.Events.Count, listH);

            if (st.Events.Count == 0)
            {
                WriteRow(y0 + drawn, PadClip("  (событий пока нет — нажмите D для демо-события или I для импорта .pcapng)", w), ConsoleColor.DarkGray, ConsoleColor.Black);
                drawn++;
            }
            else
            {
                for (int r = 0; r < listH; r++)
                {
                    int idx = st.ScrollOffset + r;
                    if (idx >= st.Events.Count) break;
                    Dictionary<string, object> ev = st.Events[idx];
                    string bboxBadge = GetBBoxBadge(ev);
                    string rules = JoinList(ev, "Rules");
                    if (string.IsNullOrEmpty(rules)) rules = "-";
                    string src = JsonUtil.GetString(ev, "SourceTag", "-");
                    if (string.IsNullOrEmpty(src)) src = "live";
                    string line = string.Format(" {0} {1,-12} {2,-10} {3,-6} {4,-14} {5,-10} {6}",
                        idx == st.SelectedIndex ? ">" : " ",
                        Clip(JsonUtil.GetString(ev, "ReceivedAt", ""), 12),
                        Clip(JsonUtil.GetString(ev, "Detector", ""), 10),
                        bboxBadge,
                        Clip(rules, 14),
                        Clip(src, 10),
                        JsonUtil.GetString(ev, "Summary", ""));
                    ConsoleColor fg = ConsoleColor.Gray;
                    if (bboxBadge == "OK") fg = ConsoleColor.Green;
                    else if (bboxBadge == "FAIL") fg = ConsoleColor.Red;
                    if (idx == st.SelectedIndex) WriteRow(y0 + drawn, PadClip(line, w), ConsoleColor.Black, ConsoleColor.Cyan);
                    else WriteRow(y0 + drawn, PadClip(line, w), fg, ConsoleColor.Black);
                    drawn++;
                }
            }

            while (drawn < bodyRows - detailRows - 1)
            {
                WriteRow(y0 + drawn, PadClip("", w), ConsoleColor.Gray, ConsoleColor.Black);
                drawn++;
            }

            WriteRow(y0 + drawn, PadClip(new string('─', w), w), ConsoleColor.DarkGray, ConsoleColor.Black); drawn++;
            if (st.Events.Count > 0)
            {
                Dictionary<string, object> sel = st.Events[ClampIndex(st.SelectedIndex, st.Events.Count)];
                WriteRow(y0 + drawn, PadClip(" BBox  : " + FormatBBoxLine(sel), w), ConsoleColor.Cyan, ConsoleColor.Black); drawn++;
                WriteRow(y0 + drawn, PadClip(" Кадр  : declared " + JsonUtil.GetInt(sel, "DeclaredWidth", 0) + "x" + JsonUtil.GetInt(sel, "DeclaredHeight", 0)
                    + " | actual " + JsonUtil.GetInt(sel, "ActualWidth", 0) + "x" + JsonUtil.GetInt(sel, "ActualHeight", 0)
                    + " | crop " + JsonUtil.GetInt(sel, "CropWidth", 0) + "x" + JsonUtil.GetInt(sel, "CropHeight", 0), w), ConsoleColor.Gray, ConsoleColor.Black); drawn++;
                string rules = JoinList(sel, "Rules");
                WriteRow(y0 + drawn, PadClip(" Rules : " + (string.IsNullOrEmpty(rules) ? "-" : rules) + "  |  Сводка: " + JsonUtil.GetString(sel, "Summary", ""), w), ConsoleColor.Gray, ConsoleColor.Black); drawn++;
            }
            else
            {
                WriteRow(y0 + drawn, PadClip(" Выберите событие для просмотра BBox и размеров кадра.", w), ConsoleColor.DarkGray, ConsoleColor.Black); drawn++;
                WriteRow(y0 + drawn, PadClip("", w), ConsoleColor.Gray, ConsoleColor.Black); drawn++;
                WriteRow(y0 + drawn, PadClip("", w), ConsoleColor.Gray, ConsoleColor.Black); drawn++;
            }
            return drawn;
        }

        private static int RenderLogsTab(TuiState st, int y0, int w, int bodyRows)
        {
            int drawn = 0;
            WriteRow(y0 + drawn, PadClip(" Фильтр: " + LogLevels[st.LogLevelIdx] + "  |  Показано: " + st.Logs.Count + "/" + st.LogTotal + "  |  Файл: " + st.LogPath, w), ConsoleColor.Yellow, ConsoleColor.Black); drawn++;
            WriteRow(y0 + drawn, PadClip(new string('─', w), w), ConsoleColor.DarkGray, ConsoleColor.Black); drawn++;

            int listH = Math.Max(1, bodyRows - drawn);
            AdjustScroll(st, st.Logs.Count, listH);

            if (st.Logs.Count == 0)
            {
                WriteRow(y0 + drawn, PadClip("  (записей по выбранному фильтру нет)", w), ConsoleColor.DarkGray, ConsoleColor.Black);
                drawn++;
                return drawn;
            }

            for (int r = 0; r < listH; r++)
            {
                int idx = st.ScrollOffset + r;
                if (idx >= st.Logs.Count) break;
                Dictionary<string, object> lg = st.Logs[idx];
                string lvl = JsonUtil.GetString(lg, "Level", "INFO");
                string t = JsonUtil.GetString(lg, "Time", "");
                if (t.Length > 19) t = t.Substring(11, 12);
                string line = string.Format(" {0} {1,-12} [{2,-5}] [{3,-11}] {4}",
                    idx == st.SelectedIndex ? ">" : " ",
                    t,
                    lvl,
                    Clip(JsonUtil.GetString(lg, "Source", ""), 11),
                    JsonUtil.GetString(lg, "Message", ""));

                ConsoleColor fg = ConsoleColor.Gray;
                if (lvl == "WARN") fg = ConsoleColor.Yellow;
                else if (lvl == "ERROR") fg = ConsoleColor.Red;
                else if (lvl == "INFO") fg = ConsoleColor.Green;

                if (idx == st.SelectedIndex) WriteRow(y0 + drawn, PadClip(line, w), ConsoleColor.Black, ConsoleColor.Cyan);
                else WriteRow(y0 + drawn, PadClip(line, w), fg, ConsoleColor.Black);
                drawn++;
            }
            return drawn;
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

        private static void WriteRow(int row, string text, ConsoleColor fg, ConsoleColor bg)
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
            try { return Math.Max(40, Console.WindowWidth); }
            catch { return 100; }
        }

        private static int GetConsoleHeight()
        {
            try { return Math.Max(14, Console.WindowHeight); }
            catch { return 30; }
        }

        private static string PadClip(string s, int width)
        {
            if (width <= 0) return "";
            string clean = (s ?? "").Replace("\r", " ").Replace("\n", " ").Replace("\t", " ");
            if (clean.Length > width) return clean.Substring(0, width);
            if (clean.Length < width) return clean + new string(' ', width - clean.Length);
            return clean;
        }

        private static string Clip(string s, int maxLen)
        {
            string clean = (s ?? "").Replace("\r", " ").Replace("\n", " ");
            if (clean.Length <= maxLen) return clean;
            if (maxLen <= 1) return clean.Substring(0, Math.Max(0, maxLen));
            return clean.Substring(0, maxLen - 1) + "…";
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
            if (string.IsNullOrEmpty(url)) return "http://127.0.0.1:18760/";
            return url.EndsWith("/") ? url : (url + "/");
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
