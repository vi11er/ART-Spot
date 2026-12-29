using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

namespace DetectorQALab
{
    public static class WebServerConsole
    {
        private static readonly object _consoleLock = new object();

        public static void Run(string baseUrl, bool ownsServer, LocalServer server, ConfigStore configStore, bool openBrowser, string exeDir)
        {
            try { Console.OutputEncoding = Encoding.UTF8; } catch { }
            try { Console.Title = "ART Spot — WEB Server"; } catch { }

            string url = string.IsNullOrEmpty(baseUrl) ? ("http://127.0.0.1:" + LocalServer.DefaultPort + "/") : (baseUrl.EndsWith("/") ? baseUrl : (baseUrl + "/"));
            int port = server != null ? server.Port : ExtractPort(url);

            bool lanActive = server != null ? server.LanActive : false;
            bool lanRequested = server != null ? server.LanRequested : false;
            string lanWarning = server != null ? (server.LanWarning ?? "") : "";
            List<string> lanUrls = server != null && server.LanUrls != null ? server.LanUrls : new List<string>();
            string configPath = configStore != null ? configStore.ConfigPath : "-";
            string logPath = AppLogger.LogFilePath ?? "-";

            if (!ownsServer)
            {
                string err;
                Dictionary<string, object> info = TuiShell.HttpGetJson(url + "api/server/info", 2000, out err);
                if (info != null)
                {
                    port = JsonUtil.GetInt(info, "port", port);
                    lanActive = JsonUtil.GetBool(info, "lanActive", false);
                    lanRequested = JsonUtil.GetBool(info, "lanRequested", false);
                    lanWarning = JsonUtil.GetString(info, "lanWarning", "");
                    configPath = JsonUtil.GetString(info, "configPath", configPath);
                    logPath = JsonUtil.GetString(info, "logPath", logPath);
                    IList arr = JsonUtil.AsIList(info.ContainsKey("lanUrls") ? info["lanUrls"] : null);
                    if (arr != null)
                    {
                        lanUrls = new List<string>();
                        foreach (object o in arr)
                        {
                            if (o != null) lanUrls.Add(Convert.ToString(o));
                        }
                    }
                }
            }

            PrintBanner(url, ownsServer, lanActive, lanRequested, lanWarning, lanUrls, configPath, logPath);

            if (openBrowser)
            {
                OpenUrl(url);
            }

            ManualResetEvent exitEvent = new ManualResetEvent(false);
            ConsoleCancelEventHandler cancelHandler = delegate(object sender, ConsoleCancelEventArgs e)
            {
                e.Cancel = true;
                exitEvent.Set();
            };
            Console.CancelKeyPress += cancelHandler;

            Action<LogEntry> logHandler = null;
            Thread pollThread = null;
            volatile_bool stopFlag = new volatile_bool();

            if (ownsServer)
            {
                logHandler = delegate(LogEntry entry)
                {
                    PrintLogEntry(entry);
                };
                AppLogger.OnEntry += logHandler;
            }
            else
            {
                long lastSeq = 0;
                string initErr;
                Dictionary<string, object> initLogs = TuiShell.HttpGetJson(url + "api/logs?level=ALL", 2000, out initErr);
                if (initLogs != null && initLogs.ContainsKey("entries"))
                {
                    IList arr = JsonUtil.AsIList(initLogs["entries"]);
                    if (arr != null)
                    {
                        foreach (object item in arr)
                        {
                            Dictionary<string, object> d = JsonUtil.AsDict(item);
                            if (d != null)
                            {
                                long seq = Convert.ToInt64(JsonUtil.GetInt(d, "Seq", 0));
                                if (seq > lastSeq) lastSeq = seq;
                            }
                        }
                    }
                }

                pollThread = new Thread(delegate()
                {
                    while (!stopFlag.Value)
                    {
                        Thread.Sleep(2000);
                        if (stopFlag.Value) break;
                        string err;
                        Dictionary<string, object> resp = TuiShell.HttpGetJson(url + "api/logs?level=ALL", 2000, out err);
                        if (resp == null || !resp.ContainsKey("entries")) continue;
                        IList arr = JsonUtil.AsIList(resp["entries"]);
                        if (arr == null) continue;
                        List<Dictionary<string, object>> newer = new List<Dictionary<string, object>>();
                        foreach (object item in arr)
                        {
                            Dictionary<string, object> d = JsonUtil.AsDict(item);
                            if (d == null) continue;
                            long seq = Convert.ToInt64(JsonUtil.GetInt(d, "Seq", 0));
                            if (seq > lastSeq) newer.Add(d);
                        }
                        for (int i = newer.Count - 1; i >= 0; i--)
                        {
                            Dictionary<string, object> d = newer[i];
                            long seq = Convert.ToInt64(JsonUtil.GetInt(d, "Seq", 0));
                            if (seq > lastSeq) lastSeq = seq;
                            LogEntry e = new LogEntry
                            {
                                Seq = seq,
                                Time = JsonUtil.GetString(d, "Time", ""),
                                Level = JsonUtil.GetString(d, "Level", "INFO"),
                                Source = JsonUtil.GetString(d, "Source", ""),
                                Message = JsonUtil.GetString(d, "Message", "")
                            };
                            PrintLogEntry(e);
                        }
                    }
                });
                pollThread.IsBackground = true;
                pollThread.Start();
            }

            try
            {
                bool interactive = true;
                while (!exitEvent.WaitOne(0))
                {
                    if (interactive)
                    {
                        bool hasKey = false;
                        ConsoleKeyInfo key = new ConsoleKeyInfo();
                        try
                        {
                            if (Console.KeyAvailable)
                            {
                                key = Console.ReadKey(true);
                                hasKey = true;
                            }
                        }
                        catch (InvalidOperationException)
                        {
                            interactive = false;
                        }

                        if (hasKey)
                        {
                            if (key.Key == ConsoleKey.Q || key.Key == ConsoleKey.Escape)
                            {
                                exitEvent.Set();
                                break;
                            }
                            else if (key.Key == ConsoleKey.O)
                            {
                                OpenUrl(url);
                                PrintHint("Открыт браузер: " + url);
                            }
                            else if (key.Key == ConsoleKey.S)
                            {
                                string standMsg;
                                TuiShell.OpenStandWindow(exeDir, url, port, out standMsg);
                                PrintHint(standMsg);
                            }
                            else if (key.Key == ConsoleKey.T)
                            {
                                LaunchTui(exeDir, port);
                            }
                            else if (key.Key == ConsoleKey.G)
                            {
                                LaunchGui(exeDir, port);
                            }
                        }
                    }
                    exitEvent.WaitOne(120);
                }
            }
            finally
            {
                stopFlag.Value = true;
                Console.CancelKeyPress -= cancelHandler;
                if (logHandler != null)
                {
                    AppLogger.OnEntry -= logHandler;
                }
                if (pollThread != null)
                {
                    try { pollThread.Join(300); } catch { }
                }
                try { Console.ResetColor(); } catch { }
            }
        }

        private class volatile_bool
        {
            public volatile bool Value = false;
        }

        private static void PrintBanner(string url, bool ownsServer, bool lanActive, bool lanRequested, string lanWarning, List<string> lanUrls, string configPath, string logPath)
        {
            bool vt = TuiShell.EnableVtIfSupported();
            int w = 78;
            lock (_consoleLock)
            {
                if (vt)
                {
                    const string rst = "\x1b[0m";
                    const string bold = "\x1b[1m";
                    const string bg = "\x1b[48;2;33;33;39m";
                    const string line = "\x1b[38;2;57;57;63m";
                    const string fg = "\x1b[38;2;226;226;232m";
                    const string dim = "\x1b[38;2;168;168;181m";
                    const string muted = "\x1b[38;2;120;120;137m";
                    const string acc = "\x1b[38;2;187;171;224m";
                    const string accBg = "\x1b[48;2;150;134;196m";
                    const string onAcc = "\x1b[38;2;23;21;30m";
                    const string ok = "\x1b[38;2;92;214;165m";
                    const string warn = "\x1b[38;2;240;190;89m";
                    const string info = "\x1b[38;2;147;176;223m";
                    const string chipBg = "\x1b[48;2;43;43;51m";

                    Console.WriteLine(line + bg + "╭" + new string('─', w - 2) + "╮" + rst);
                    Action<string> row = delegate(string txt)
                    {
                        Console.WriteLine(line + bg + "│" + TuiShell.PadAnsiLine(bg + txt, w - 2, bg) + line + bg + "│" + rst);
                    };

                    row(" " + accBg + onAcc + bold + " ART Spot " + rst + bg + "  " + acc + bold + "WEB Server (HTTP + SSE)" + rst + bg);
                    row(line + new string('─', w - 2));
                    row(" " + muted + "Статус      : " + fg + (ownsServer ? "Локальный HTTP/SSE сервер запущен" : "Подключено к работающему серверу"));
                    row(" " + muted + "WEB UI      : " + info + url);
                    row(" " + muted + "Стенд       : " + info + url + "stand");
                    if (lanActive)
                    {
                        if (lanUrls.Count > 0)
                        {
                            foreach (string lu in lanUrls)
                            {
                                row(" " + muted + "LAN UI      : " + ok + lu);
                            }
                        }
                        else
                        {
                            row(" " + muted + "LAN         : " + ok + "активен");
                        }
                    }
                    else if (lanRequested && !string.IsNullOrEmpty(lanWarning))
                    {
                        row(" " + muted + "LAN         : " + warn + lanWarning);
                    }
                    row(" " + muted + "Конфиг      : " + dim + configPath);
                    row(" " + muted + "Логи        : " + dim + logPath);
                    row(line + new string('─', w - 2));
                    row(" " + chipBg + acc + " O " + bg + dim + " Браузер  " + chipBg + acc + " S " + bg + dim + " Стенд  " + chipBg + acc + " T " + bg + dim + " TUI  " + chipBg + acc + " G " + bg + dim + " GUI  " + chipBg + acc + " Q " + bg + dim + " Выход");
                    Console.WriteLine(line + bg + "╰" + new string('─', w - 2) + "╯" + rst);
                    Console.WriteLine();
                }
                else
                {
                    Console.WriteLine("╭" + new string('─', w - 2) + "╮");
                    Console.WriteLine("│  ART Spot · Режим WEB-сервера (HTTP + SSE)" + new string(' ', Math.Max(0, w - 45)) + "│");
                    Console.WriteLine("├" + new string('─', w - 2) + "┤");
                    Console.WriteLine("│  Статус     : " + (ownsServer ? "Собственный HTTP/SSE сервер запущен" : "Подключено к уже работающему серверу"));
                    Console.WriteLine("│  WEB UI     : " + url);
                    Console.WriteLine("│  Стенд      : " + url + "stand");
                    if (lanActive)
                    {
                        if (lanUrls.Count > 0)
                        {
                            foreach (string lu in lanUrls)
                            {
                                Console.WriteLine("│  LAN UI     : " + lu + "  (стенд: " + lu + "stand)");
                            }
                        }
                        else
                        {
                            Console.WriteLine("│  LAN-доступ : активен");
                        }
                    }
                    else if (lanRequested && !string.IsNullOrEmpty(lanWarning))
                    {
                        Console.WriteLine("│  [!] LAN    : " + lanWarning);
                    }
                    Console.WriteLine("│  Конфиг     : " + configPath);
                    Console.WriteLine("│  Логи       : " + logPath);
                    Console.WriteLine("├" + new string('─', w - 2) + "┤");
                    Console.WriteLine("│  [O] Браузер   [S] Окно стенда   [T] TUI   [G] GUI   [Q / Ctrl+C] Выход");
                    Console.WriteLine("╰" + new string('─', w - 2) + "╯");
                    Console.WriteLine();
                }
            }
        }

        private static void PrintLogEntry(LogEntry entry)
        {
            if (entry == null) return;
            lock (_consoleLock)
            {
                string t = entry.Time ?? "";
                if (t.Length > 19) t = t.Substring(11, 12);
                ConsoleColor lvlColor = ConsoleColor.Green;
                if (entry.Level == "WARN") lvlColor = ConsoleColor.Yellow;
                else if (entry.Level == "ERROR") lvlColor = ConsoleColor.Red;

                try
                {
                    Console.ForegroundColor = ConsoleColor.DarkGray;
                    Console.Write("[" + t + "] ");
                    Console.ForegroundColor = lvlColor;
                    Console.Write("[" + (entry.Level ?? "INFO") + "] ");
                    Console.ForegroundColor = ConsoleColor.Cyan;
                    Console.Write("[" + (entry.Source ?? "App") + "] ");
                    Console.ResetColor();
                    Console.WriteLine(entry.Message ?? "");
                }
                catch
                {
                    Console.WriteLine("[" + t + "] [" + entry.Level + "] [" + entry.Source + "] " + entry.Message);
                }
            }
        }

        private static void PrintHint(string msg)
        {
            lock (_consoleLock)
            {
                WriteLineColored("  -> " + msg, ConsoleColor.Cyan);
            }
        }

        private static void WriteLineColored(string text, ConsoleColor color)
        {
            try
            {
                Console.ForegroundColor = color;
                Console.WriteLine(text);
                Console.ResetColor();
            }
            catch
            {
                Console.WriteLine(text);
            }
        }

        private static void LaunchTui(string exeDir, int port)
        {
            string tuiExe = Path.Combine(exeDir, "DetectorQALab.Tui.exe");
            if (!File.Exists(tuiExe))
            {
                PrintHint("Не найден DetectorQALab.Tui.exe — выполните tools\\build.bat");
                return;
            }
            try
            {
                string args = "--tui" + (port > 0 && port != LocalServer.DefaultPort ? (" --port " + port) : "");
                ProcessStartInfo psi = new ProcessStartInfo(tuiExe, args);
                psi.UseShellExecute = true;
                psi.WorkingDirectory = exeDir;
                Process.Start(psi);
                PrintHint("Запущен TUI в новом окне (" + args + ")");
            }
            catch (Exception ex)
            {
                PrintHint("Ошибка запуска TUI: " + ex.Message);
            }
        }

        private static void LaunchGui(string exeDir, int port)
        {
            string guiExe = Path.Combine(exeDir, "DetectorQALab.exe");
            if (!File.Exists(guiExe))
            {
                PrintHint("Не найден DetectorQALab.exe — выполните tools\\build.bat");
                return;
            }
            try
            {
                string args = (port > 0 && port != LocalServer.DefaultPort) ? ("--port " + port) : "";
                ProcessStartInfo psi = new ProcessStartInfo(guiExe, args);
                psi.UseShellExecute = true;
                psi.WorkingDirectory = exeDir;
                Process.Start(psi);
                PrintHint("Запущен GUI (DetectorQALab.exe)");
            }
            catch (Exception ex)
            {
                PrintHint("Ошибка запуска GUI: " + ex.Message);
            }
        }

        private static int ExtractPort(string url)
        {
            try
            {
                Uri u = new Uri(url);
                return u.Port;
            }
            catch
            {
                return LocalServer.DefaultPort;
            }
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
    }
}
