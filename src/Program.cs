using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading;

namespace DetectorQALab
{
    internal static class Program
    {
        private static readonly ManualResetEvent _exitEvent = new ManualResetEvent(false);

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
#if !CONSOLE_HOST
            bool forceBrowser = false;
#endif
            bool lanAccess = false;
            string bindHost = "";
            bool allowNewInstance = false;
            bool tuiMode = false;
            bool webMode = false;
            bool statusOnly = false;

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (a == "--no-open") noOpen = true;
#if !CONSOLE_HOST
                else if (a == "--browser") forceBrowser = true;
#endif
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
                else if (a == "--port" && i + 1 < args.Length)
                {
                    int p;
                    if (int.TryParse(args[++i], out p)) preferredPort = p;
                }
            }

            string exeDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            string appRoot = ResolveAppRoot(exeDir);
            string uiDir = Path.Combine(appRoot, "ui");
            string bundledMediaDir = Path.Combine(appRoot, "media");
            int targetPort = preferredPort > 0 ? preferredPort : 18760;
            string existingUrl = "http://127.0.0.1:" + targetPort + "/";

#if CONSOLE_HOST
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

            if (tuiMode && !statusOnly && !allowNewInstance && IsInstanceAlive(existingUrl + "api/status"))
            {
                TuiShell.Run(existingUrl, false);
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
                    if (statusOnly)
                    {
                        return TuiShell.PrintStatusSnapshot(srv.BaseUrl, true);
                    }
                    TuiShell.Run(srv.BaseUrl, true);
                    AppLogger.Info("Program", "Завершение работы ART Spot TUI");
                }
                return 0;
            }
#else
            // Delegate --tui / --web / --server / --status to DetectorQALab.Tui.exe
            if (tuiMode || webMode || statusOnly)
            {
                return DelegateToConsoleHost(exeDir, args);
            }

            if (!Directory.Exists(uiDir))
            {
                Console.WriteLine("ОШИБКА: не найдена папка интерфейса ui\\ рядом с программой (или уровнем выше для bin\\).");
                return 1;
            }

            ConfigStore configStore = new ConfigStore(appRoot);
            string configDir = Path.GetDirectoryName(configStore.ConfigPath);
            string logsDir = Path.Combine(configDir, "logs");
            string wv2Dir = Path.Combine(configDir, "webview2");

            Mutex guiMutex = null;
            bool ownsGuiMutex = false;

            try
            {
                if (!allowNewInstance && !noOpen)
                {
                    bool createdNew;
                    guiMutex = new Mutex(true, "Local\\ART_Spot_Gui_Window_v1", out createdNew);
                    ownsGuiMutex = createdNew;

                    if (IsInstanceAlive(existingUrl + "api/status"))
                    {
                        if (!forceBrowser && ownsGuiMutex)
                        {
                            AppLogger.Init(logsDir);
                            AppLogger.Info("Program", "Подключение GUI к уже работающему серверу " + existingUrl);
                            GuiLaunchOptions extOpts = new GuiLaunchOptions();
                            extOpts.BaseUrl = existingUrl;
                            extOpts.UserDataFolder = wv2Dir;
                            extOpts.ExePath = Assembly.GetExecutingAssembly().Location;
                            extOpts.OwnsServer = false;
                            extOpts.ConfigDir = configDir;
                            extOpts.LogsDir = logsDir;
                            extOpts.Port = targetPort;
                            TryPopulateServerInfo(existingUrl, extOpts);

                            bool okExt = GuiShell.Run(extOpts);
                            if (!okExt)
                            {
                                LaunchUiWindow(existingUrl, true);
                            }
                            AppLogger.Info("Program", "Закрытие GUI (внешний сервер продолжает работу)");
                            return 0;
                        }
                        else
                        {
                            LaunchUiWindow(existingUrl, forceBrowser);
                            return 0;
                        }
                    }
                }

                AppLogger.Init(logsDir);
                AppLogger.Info("Program", "Запуск ART Spot (" + (configStore.IsPortableMode ? "Portable" : "UserProfile") + ")");

                MediaLibrary mediaLibrary = new MediaLibrary();
                mediaLibrary.LoadBundledMedia(bundledMediaDir);
                mediaLibrary.Rescan(configStore.GetSnapshot().MediaRoots);

                using (RaysharpClient camera = new RaysharpClient())
                using (LocalServer server = new LocalServer(uiDir, bundledMediaDir, configStore, mediaLibrary, camera))
                {
                    server.OnThemeChanged = GuiShell.ApplyTheme;
                    server.Start(preferredPort, lanAccess, bindHost);
                    AppLogger.Info("LocalServer", "Сервер запущен на " + server.BaseUrl + (server.LanActive ? " (LAN)" : ""));

                    Console.WriteLine("==================================================");
                    Console.WriteLine("  ART Spot  |  Портативный стенд для QA");
                    Console.WriteLine("==================================================");
                    Console.WriteLine("  Основное окно : " + server.BaseUrl);
                    Console.WriteLine("  Окно стенда   : " + server.BaseUrl + "stand");
                    Console.WriteLine("  Конфиг        : " + configStore.ConfigPath);
                    Console.WriteLine("  Режим         : " + (configStore.IsPortableMode ? "Portable (data\\config.json)" : "Профиль пользователя (%APPDATA%)"));
                    Console.WriteLine("--------------------------------------------------");
                    Console.WriteLine("  Закройте это окно или нажмите Ctrl+C для выхода.");
                    Console.WriteLine();

                    Console.CancelKeyPress += delegate(object sender, ConsoleCancelEventArgs e)
                    {
                        e.Cancel = true;
                        _exitEvent.Set();
                    };

                    if (noOpen)
                    {
                        _exitEvent.WaitOne();
                    }
                    else if (forceBrowser)
                    {
                        LaunchUiWindow(server.BaseUrl, true);
                        _exitEvent.WaitOne();
                    }
                    else
                    {
                        GuiLaunchOptions opts = new GuiLaunchOptions();
                        opts.BaseUrl = server.BaseUrl;
                        opts.UserDataFolder = wv2Dir;
                        opts.ExePath = Assembly.GetExecutingAssembly().Location;
                        opts.OwnsServer = true;
                        opts.LanActive = server.LanActive;
                        opts.LanUrls = server.LanUrls;
                        opts.ConfigDir = configDir;
                        opts.LogsDir = logsDir;
                        opts.Port = server.Port;

                        bool guiOk = GuiShell.Run(opts);
                        if (!guiOk)
                        {
                            LaunchUiWindow(server.BaseUrl, true);
                            _exitEvent.WaitOne();
                        }
                    }
                    AppLogger.Info("Program", "Завершение работы ART Spot");
                }
            }
            finally
            {
                if (guiMutex != null)
                {
                    if (ownsGuiMutex)
                    {
                        try { guiMutex.ReleaseMutex(); } catch { }
                    }
                    try { guiMutex.Dispose(); } catch { }
                }
            }

            return 0;
#endif
        }

#if !CONSOLE_HOST
        private static int DelegateToConsoleHost(string exeDir, string[] args)
        {
            string tuiExe = Path.Combine(exeDir, "DetectorQALab.Tui.exe");
            if (!File.Exists(tuiExe)) return 1;
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < args.Length; i++)
            {
                if (i > 0) sb.Append(' ');
                string a = args[i] ?? "";
                if (a.IndexOf(' ') >= 0) sb.Append('"').Append(a).Append('"');
                else sb.Append(a);
            }
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(tuiExe, sb.ToString());
                psi.UseShellExecute = true;
                psi.WorkingDirectory = exeDir;
                Process.Start(psi);
                return 0;
            }
            catch
            {
                return 1;
            }
        }

        private static void TryPopulateServerInfo(string baseUrl, GuiLaunchOptions opts)
        {
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(baseUrl + "api/server/info");
                req.Method = "GET";
                req.Timeout = 1000;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    string json = sr.ReadToEnd();
                    Dictionary<string, object> d = JsonUtil.AsDict(JsonUtil.DeserializeObj(json));
                    if (d != null)
                    {
                        opts.LanActive = JsonUtil.GetBool(d, "lanActive", false);
                        opts.Port = JsonUtil.GetInt(d, "port", opts.Port);
                        IList arr = JsonUtil.AsIList(d.ContainsKey("lanUrls") ? d["lanUrls"] : null);
                        if (arr != null)
                        {
                            opts.LanUrls = new List<string>();
                            foreach (object o in arr)
                            {
                                if (o != null) opts.LanUrls.Add(Convert.ToString(o));
                            }
                        }
                    }
                }
            }
            catch
            {
            }
        }
#endif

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

        private static void LaunchUiWindow(string url, bool forceBrowser)
        {
            if (!forceBrowser)
            {
                string[] appBrowsers = new string[]
                {
                    @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
                    @"C:\Program Files\Microsoft\Edge\Application\msedge.exe",
                    @"C:\Program Files\Google\Chrome\Application\chrome.exe",
                    @"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe"
                };

                foreach (string b in appBrowsers)
                {
                    if (File.Exists(b))
                    {
                        try
                        {
                            ProcessStartInfo psi = new ProcessStartInfo(b, "--app=\"" + url + "\" --window-size=1420,900");
                            psi.UseShellExecute = true;
                            Process.Start(psi);
                            return;
                        }
                        catch
                        {
                        }
                    }
                }
            }

            try
            {
                ProcessStartInfo def = new ProcessStartInfo(url);
                def.UseShellExecute = true;
                Process.Start(def);
            }
            catch
            {
            }
        }
    }
}
