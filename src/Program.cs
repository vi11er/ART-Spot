using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;

namespace DetectorQALab
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            try
            {
                Console.OutputEncoding = Encoding.UTF8;
            }
            catch
            {
            }

            int preferredPort = 0;
            bool noOpen = false;
            bool lanAccess = false;
            string bindHost = "";
            bool allowNewInstance = false;
            bool tuiMode = false;
            bool webMode = false;
            bool statusOnly = false;
            bool standOnly = false;
            bool showHelp = false;

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (a == "--help" || a == "-h" || a == "/?") showHelp = true;
                else if (a == "--no-open") noOpen = true;
                else if (a == "--lan") lanAccess = true;
                else if (a == "--host" && i + 1 < args.Length)
                {
                    bindHost = args[++i];
                    lanAccess = true;
                }
                else if (a == "--new") allowNewInstance = true;
                else if (a == "--tui") tuiMode = true;
                else if (a == "--web" || a == "--server") webMode = true;
                else if (a == "--status") statusOnly = true;
                else if (a == "--stand") standOnly = true;
                else if (a == "--port" && i + 1 < args.Length)
                {
                    int p;
                    if (int.TryParse(args[++i], out p)) preferredPort = p;
                }
            }

            if (showHelp)
            {
                Console.WriteLine("ART Spot — CLI / TUI / WEB-сервер");
                Console.WriteLine("Использование: DetectorQALab.Tui.exe [параметры]");
                Console.WriteLine("  --tui             Запустить интерактивный консольный TUI (по умолчанию)");
                Console.WriteLine("  --web             Запустить консольный HTTP/SSE WEB-сервер с живыми логами");
                Console.WriteLine("  --lan             Разрешить доступ по локальной сети (LAN)");
                Console.WriteLine("  --host <IP>       Привязать LAN-прокси к конкретному IP");
                Console.WriteLine("  --stand           Открыть нативное окно стенда (или /stand в браузере)");
                Console.WriteLine("  --status          Вывести краткий статус сервера и выйти (код 0 / 1)");
                Console.WriteLine("  --port <номер>    Порт сервера (по умолчанию свободный из 8888..8927)");
                Console.WriteLine("  --no-open         Не открывать браузер при запуске --web");
                Console.WriteLine("  --new             Запустить отдельный экземпляр сервера");
                Console.WriteLine("  --help, -h        Показать эту справку");
                return 0;
            }

            string exeDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            string appRoot = ResolveAppRoot(exeDir);
            string uiDir = Path.Combine(appRoot, "ui");
            string bundledMediaDir = Path.Combine(appRoot, "media");
            int targetPort = preferredPort > 0 ? preferredPort : LocalServer.DefaultPort;
            string existingUrl = "http://127.0.0.1:" + targetPort + "/";

            if (!webMode && !tuiMode) tuiMode = true;

            if (statusOnly)
            {
                if (IsInstanceAlive(existingUrl + "api/status"))
                {
                    return TuiShell.PrintStatusSnapshot(existingUrl, false);
                }
                if (!allowNewInstance)
                {
                    Console.WriteLine("Сервер ART Spot не запущен на " + existingUrl);
                    return 1;
                }
            }

            if (standOnly)
            {
                bool alive = !allowNewInstance && IsInstanceAlive(existingUrl + "api/status");
                string guiExe = Path.Combine(exeDir, "DetectorQALab.exe");
                if (alive)
                {
                    string standMsg;
                    TuiShell.OpenStandWindow(exeDir, existingUrl, preferredPort > 0 ? preferredPort : targetPort, out standMsg);
                    Console.WriteLine(standMsg);
                    return 0;
                }
                if (File.Exists(guiExe))
                {
                    StringBuilder sb = new StringBuilder("--stand");
                    if (preferredPort > 0) sb.Append(" --port ").Append(preferredPort);
                    if (allowNewInstance) sb.Append(" --new");
                    if (lanAccess && !string.IsNullOrEmpty(bindHost))
                    {
                        sb.Append(" --host ");
                        if (bindHost.IndexOf(' ') >= 0) sb.Append('"').Append(bindHost).Append('"');
                        else sb.Append(bindHost);
                    }
                    else if (lanAccess)
                    {
                        sb.Append(" --lan");
                    }
                    try
                    {
                        System.Diagnostics.ProcessStartInfo psi = new System.Diagnostics.ProcessStartInfo(guiExe, sb.ToString());
                        psi.UseShellExecute = true;
                        psi.WorkingDirectory = exeDir;
                        System.Diagnostics.Process.Start(psi);
                        Console.WriteLine("Открыто нативное окно стенда (DetectorQALab.exe " + sb.ToString() + ").");
                        return 0;
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine("Не удалось запустить DetectorQALab.exe: " + ex.Message + ". Запускаю браузерный стенд...");
                    }
                }
                else
                {
                    Console.WriteLine("DetectorQALab.exe не найден в " + exeDir + " — запускаю локальный сервер и стенд в браузере...");
                }
            }

            if (tuiMode && !statusOnly && !standOnly && !allowNewInstance && IsInstanceAlive(existingUrl + "api/status"))
            {
                TuiShell.Run(existingUrl, false, exeDir);
                return 0;
            }

            if (webMode && !allowNewInstance && IsInstanceAlive(existingUrl + "api/status"))
            {
                bool canAttach = true;
                if (lanAccess)
                {
                    canAttach = IsExistingServerLanCompatible(existingUrl, bindHost);
                }
                if (canAttach)
                {
                    ConfigStore attachCfg = Directory.Exists(uiDir) ? new ConfigStore(appRoot) : null;
                    WebServerConsole.Run(existingUrl, false, null, attachCfg, !noOpen, exeDir);
                    return 0;
                }
                if (preferredPort > 0)
                {
                    Console.WriteLine("ОШИБКА: порт " + preferredPort + " уже занят локальным сервером без запрошенного LAN-доступа. Остановите старый экземпляр или укажите другой --port.");
                    return 1;
                }
            }

            if (!Directory.Exists(uiDir))
            {
                Console.WriteLine("ОШИБКА: не найдена папка интерфейса ui\\ рядом с программой (или уровнем выше для bin\\).");
                return 1;
            }

            ConfigStore cfgStore = new ConfigStore(appRoot);
            string cLogsDir = Path.Combine(Path.GetDirectoryName(cfgStore.ConfigPath), "logs");

            if (webMode)
            {
                AppLogger.Init(cLogsDir);
                AppLogger.Info("Program", "Запуск ART Spot WEB Server (" + (cfgStore.IsPortableMode ? "Portable" : "UserProfile") + ")");
                MediaLibrary mediaLib = new MediaLibrary();
                mediaLib.LoadBundledMedia(bundledMediaDir);
                mediaLib.Rescan(cfgStore.GetSnapshot().MediaRoots);

                using (RaysharpClient cam = new RaysharpClient())
                using (LocalServer srv = new LocalServer(uiDir, bundledMediaDir, cfgStore, mediaLib, cam))
                {
                    srv.Start(preferredPort, lanAccess, bindHost);
                    AppLogger.Info("LocalServer", "Сервер запущен на " + srv.BaseUrl + (srv.LanActive ? " (LAN)" : ""));
                    WebServerConsole.Run(srv.BaseUrl, true, srv, cfgStore, !noOpen, exeDir);
                    AppLogger.Info("Program", "Завершение работы ART Spot WEB Server");
                }
                return 0;
            }
            else
            {
                AppLogger.Init(cLogsDir);
                AppLogger.Info("Program", "Запуск ART Spot TUI (" + (cfgStore.IsPortableMode ? "Portable" : "UserProfile") + ")");
                MediaLibrary mediaLib = new MediaLibrary();
                mediaLib.LoadBundledMedia(bundledMediaDir);
                mediaLib.Rescan(cfgStore.GetSnapshot().MediaRoots);

                using (RaysharpClient cam = new RaysharpClient())
                using (LocalServer srv = new LocalServer(uiDir, bundledMediaDir, cfgStore, mediaLib, cam))
                {
                    srv.Start(preferredPort, lanAccess, bindHost);
                    AppLogger.Info("LocalServer", "Сервер запущен на " + srv.BaseUrl + (srv.LanActive ? " (LAN)" : ""));
                    if (standOnly)
                    {
                        string standUrl = srv.BaseUrl + "stand";
                        try
                        {
                            System.Diagnostics.ProcessStartInfo bPsi = new System.Diagnostics.ProcessStartInfo(standUrl);
                            bPsi.UseShellExecute = true;
                            System.Diagnostics.Process.Start(bPsi);
                        }
                        catch { }
                        Console.WriteLine("Локальный сервер запущен на " + srv.BaseUrl);
                        Console.WriteLine("Стенд открыт в браузере: " + standUrl);
                        Console.WriteLine("Нажмите Ctrl+C для завершения.");
                        System.Threading.ManualResetEvent stopEv = new System.Threading.ManualResetEvent(false);
                        Console.CancelKeyPress += delegate(object sender, ConsoleCancelEventArgs e)
                        {
                            e.Cancel = true;
                            stopEv.Set();
                        };
                        stopEv.WaitOne();
                        AppLogger.Info("Program", "Завершение работы ART Spot (browser stand fallback)");
                        return 0;
                    }
                    if (statusOnly)
                    {
                        return TuiShell.PrintStatusSnapshot(srv.BaseUrl, true);
                    }
                    TuiShell.Run(srv.BaseUrl, true, exeDir);
                    AppLogger.Info("Program", "Завершение работы ART Spot TUI");
                }
                return 0;
            }
        }

        private static string ResolveAppRoot(string exeDir)
        {
            if (string.IsNullOrEmpty(exeDir)) return AppDomain.CurrentDomain.BaseDirectory;
            if (Directory.Exists(Path.Combine(exeDir, "ui"))) return exeDir;
            try
            {
                DirectoryInfo parent = Directory.GetParent(exeDir);
                if (parent != null && Directory.Exists(Path.Combine(parent.FullName, "ui")))
                {
                    return parent.FullName;
                }
            }
            catch
            {
            }
            return exeDir;
        }

        private static bool IsExistingServerLanCompatible(string baseUrl, string bindHost)
        {
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(baseUrl + "api/server/info");
                req.Method = "GET";
                req.Timeout = 1000;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    Dictionary<string, object> d = JsonUtil.AsDict(JsonUtil.DeserializeObj(sr.ReadToEnd()));
                    if (d == null || !JsonUtil.GetBool(d, "lanActive", false)) return false;
                    if (string.IsNullOrEmpty(bindHost)) return true;
                    IList arr = JsonUtil.AsIList(d.ContainsKey("lanUrls") ? d["lanUrls"] : null);
                    if (arr == null) return false;
                    foreach (object o in arr)
                    {
                        if (o != null && Convert.ToString(o).IndexOf("://" + bindHost.Trim() + ":", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            return true;
                        }
                    }
                    return false;
                }
            }
            catch
            {
                return false;
            }
        }

        private static bool IsInstanceAlive(string statusUrl)
        {
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(statusUrl);
                req.Method = "GET";
                req.Timeout = 500;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    return (int)resp.StatusCode == 200;
                }
            }
            catch
            {
                return false;
            }
        }
    }
}