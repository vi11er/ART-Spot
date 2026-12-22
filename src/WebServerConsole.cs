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

            string url = string.IsNullOrEmpty(baseUrl) ? "http://127.0.0.1:18760/" : (baseUrl.EndsWith("/") ? baseUrl : (baseUrl + "/"));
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
                                OpenUrl(url + "stand");
                                PrintHint("Открыт стенд: " + url + "stand");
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
            lock (_consoleLock)
            {
                WriteLineColored("==================================================================", ConsoleColor.DarkCyan);
                WriteLineColored("  ART Spot · Режим WEB-сервера (HTTP + SSE)", ConsoleColor.Cyan);
                WriteLineColored("==================================================================", ConsoleColor.DarkCyan);
                Console.WriteLine("  Статус            : " + (ownsServer ? "Собственный HTTP/SSE сервер запущен" : "Подключено к уже работающему серверу"));
                Console.WriteLine("  WEB UI (локально) : " + url);
                Console.WriteLine("  Стенд прогона     : " + url + "stand");
                if (lanActive)
                {
                    if (lanUrls.Count > 0)
                    {
                        foreach (string lu in lanUrls)
                        {
                            WriteLineColored("  WEB UI (LAN)      : " + lu + "  (стенд: " + lu + "stand)", ConsoleColor.Green);
                        }
                    }
                    else
                    {
                        WriteLineColored("  LAN-доступ        : активен (http://+:port/)", ConsoleColor.Green);
                    }
                }
                else if (lanRequested && !string.IsNullOrEmpty(lanWarning))
                {
                    WriteLineColored("  [!] LAN           : " + lanWarning, ConsoleColor.Yellow);
                }
                Console.WriteLine("  Конфигурация      : " + configPath);
                Console.WriteLine("  Журнал логов      : " + logPath);
                Console.WriteLine("------------------------------------------------------------------");
                WriteLineColored("  [O] Браузер   [S] Стенд   [T] Запустить TUI   [G] Запустить GUI   [Q / Ctrl+C] Выход", ConsoleColor.White);
                WriteLineColored("==================================================================", ConsoleColor.DarkCyan);
                Console.WriteLine();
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
                string args = "--tui" + (port > 0 && port != 18760 ? (" --port " + port) : "");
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
                string args = (port > 0 && port != 18760) ? ("--port " + port) : "";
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
                return 18760;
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
