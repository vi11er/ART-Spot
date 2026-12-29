using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading;
using Avalonia;

namespace DetectorQALab.Gui
{
    public sealed class GuiRuntimeContext
    {
        public string BaseUrl = "http://127.0.0.1:" + DetectorQALab.LocalServer.DefaultPort + "/";
        public string ExePath = "";
        public string ExeDir = "";
        public string AppRoot = "";
        public bool OwnsServer = true;
        public bool StandOnly = false;
        public bool WebOnly = false;
        public bool LanActive = false;
        public List<string> LanUrls = new List<string>();
        public string ConfigDir = "";
        public string LogsDir = "";
        public int Port = DetectorQALab.LocalServer.DefaultPort;
        public DetectorQALab.LocalServer? Server;
        public DetectorQALab.ConfigStore? ConfigStore;
        public DetectorQALab.MediaLibrary? MediaLibrary;
    }

    internal static class Program
    {
        public static GuiRuntimeContext Runtime { get; private set; } = new GuiRuntimeContext();
        private static readonly ManualResetEvent _exitEvent = new ManualResetEvent(false);

        [STAThread]
        public static int Main(string[] args)
        {
            try
            {
                Console.OutputEncoding = Encoding.UTF8;
            }
            catch
            {
            }

            AppDomain.CurrentDomain.UnhandledException += (_, ev) =>
            {
                try { DetectorQALab.AppLogger.Error("Unhandled", Convert.ToString(ev.ExceptionObject) ?? "unknown"); } catch { }
            };
            System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (_, ev) =>
            {
                try { DetectorQALab.AppLogger.Warn("UnobservedTask", ev.Exception?.Message ?? "unknown"); } catch { }
                ev.SetObserved();
            };

            int preferredPort = 0;
            bool noOpen = false;
            bool forceBrowser = false;
            bool lanAccess = false;
            string bindHost = "";
            bool allowNewInstance = false;
            bool tuiMode = false;
            bool webMode = false;
            bool statusOnly = false;
            bool standOnly = false;

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (a == "--no-open") noOpen = true;
                else if (a == "--browser") forceBrowser = true;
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

            string? procPath = Environment.ProcessPath;
            string exeDir = (!string.IsNullOrEmpty(procPath) ? Path.GetDirectoryName(procPath) : null) ?? AppContext.BaseDirectory;
            string exePath = (!string.IsNullOrEmpty(procPath) && procPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(procPath))
                ? procPath
                : Path.Combine(exeDir, "DetectorQALab.exe");
            string appRoot = ResolveAppRoot(exeDir);
            string uiDir = Path.Combine(appRoot, "ui");
            string bundledMediaDir = Path.Combine(appRoot, "media");
            int targetPort = preferredPort > 0 ? preferredPort : DetectorQALab.LocalServer.DefaultPort;
            string existingUrl = "http://127.0.0.1:" + targetPort + "/";

            if (tuiMode || statusOnly)
            {
                return DelegateToConsoleHost(exeDir, args);
            }

            if (!Directory.Exists(uiDir))
            {
                try
                {
                    Console.WriteLine("ОШИБКА: не найдена папка интерфейса ui\\ рядом с программой (или уровнем выше для bin\\).");
                }
                catch { }
                return 1;
            }

            DetectorQALab.ConfigStore configStore = new DetectorQALab.ConfigStore(appRoot);
            string configDir = Path.GetDirectoryName(configStore.ConfigPath) ?? appRoot;
            string logsDir = Path.Combine(configDir, "logs");

            Mutex? guiMutex = null;
            bool ownsGuiMutex = false;

            try
            {
                if (standOnly && !allowNewInstance && Win32Dwm.TryFocusExistingWindowByTitle("ART Spot — Стенд"))
                {
                    DetectorQALab.AppLogger.Init(logsDir);
                    DetectorQALab.AppLogger.Info("Program", "Окно стенда уже открыто — выведено на передний план (--stand)");
                    return 0;
                }

                if (standOnly && !allowNewInstance && IsInstanceAlive(existingUrl + "api/status"))
                {
                    DetectorQALab.AppLogger.Init(logsDir);
                    DetectorQALab.AppLogger.Info("Program", "Запуск нативного окна стенда (--stand) с подключением к " + existingUrl);
                    Runtime = new GuiRuntimeContext
                    {
                        BaseUrl = existingUrl,
                        ExePath = exePath,
                        ExeDir = exeDir,
                        AppRoot = appRoot,
                        OwnsServer = false,
                        StandOnly = true,
                        ConfigDir = configDir,
                        LogsDir = logsDir,
                        Port = targetPort,
                        ConfigStore = configStore
                    };
                    TryPopulateServerInfo(existingUrl, Runtime);
                    InitVlcSafe();
                    BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
                    Services.VlcEngine.DisposeShared();
                    DetectorQALab.AppLogger.Info("Program", "Закрытие окна стенда (--stand)");
                    return 0;
                }

                if (webMode && !standOnly && !allowNewInstance && IsInstanceAlive(existingUrl + "api/status"))
                {
                    bool compatible = !lanAccess || IsExistingServerLanCompatible(existingUrl, bindHost);
                    if (compatible)
                    {
                        if (!noOpen) LaunchExternalBrowser(existingUrl);
                        return 0;
                    }
                    if (preferredPort > 0)
                    {
                        return 1;
                    }
                }

                if (!webMode && !standOnly && !allowNewInstance && !noOpen)
                {
                    bool createdNew;
                    guiMutex = new Mutex(true, "Local\\ART_Spot_Gui_Window_v1", out createdNew);
                    ownsGuiMutex = createdNew;

                    if (IsInstanceAlive(existingUrl + "api/status"))
                    {
                        if (!forceBrowser && ownsGuiMutex)
                        {
                            DetectorQALab.AppLogger.Init(logsDir);
                            DetectorQALab.AppLogger.Info("Program", "Подключение Avalonia GUI к уже работающему серверу " + existingUrl);
                            Runtime = new GuiRuntimeContext
                            {
                                BaseUrl = existingUrl,
                                ExePath = exePath,
                                ExeDir = exeDir,
                                AppRoot = appRoot,
                                OwnsServer = false,
                                ConfigDir = configDir,
                                LogsDir = logsDir,
                                Port = targetPort,
                                ConfigStore = configStore
                            };
                            TryPopulateServerInfo(existingUrl, Runtime);
                            InitVlcSafe();
                            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
                            Services.VlcEngine.DisposeShared();
                            DetectorQALab.AppLogger.Info("Program", "Закрытие GUI (внешний сервер продолжает работу)");
                            return 0;
                        }
                        else
                        {
                            LaunchExternalBrowser(existingUrl);
                            return 0;
                        }
                    }
                }

                DetectorQALab.AppLogger.Init(logsDir);
                DetectorQALab.AppLogger.Info("Program", "Запуск ART Spot Avalonia GUI (" + (configStore.IsPortableMode ? "Portable" : "UserProfile") + ")");

                DetectorQALab.MediaLibrary mediaLibrary = new DetectorQALab.MediaLibrary();
                mediaLibrary.LoadBundledMedia(bundledMediaDir);
                mediaLibrary.Rescan(configStore.GetSnapshot().MediaRoots);

                using (DetectorQALab.RaysharpClient camera = new DetectorQALab.RaysharpClient())
                using (DetectorQALab.LocalServer server = new DetectorQALab.LocalServer(uiDir, bundledMediaDir, configStore, mediaLibrary, camera))
                {
                    server.Start(preferredPort, lanAccess, bindHost);
                    DetectorQALab.AppLogger.Info("LocalServer", "Сервер запущен на " + server.BaseUrl + (server.LanActive ? " (LAN)" : ""));

                    Console.CancelKeyPress += delegate (object sender, ConsoleCancelEventArgs e)
                    {
                        e.Cancel = true;
                        _exitEvent.Set();
                    };

                    if (webMode && !standOnly)
                    {
                        if (!noOpen)
                        {
                            LaunchExternalBrowser(server.BaseUrl);
                        }
                        Runtime = new GuiRuntimeContext
                        {
                            BaseUrl = server.BaseUrl,
                            ExePath = exePath,
                            ExeDir = exeDir,
                            AppRoot = appRoot,
                            OwnsServer = true,
                            StandOnly = false,
                            WebOnly = true,
                            LanActive = server.LanActive,
                            LanUrls = server.LanUrls ?? new List<string>(),
                            ConfigDir = configDir,
                            LogsDir = logsDir,
                            Port = server.Port,
                            Server = server,
                            ConfigStore = configStore,
                            MediaLibrary = mediaLibrary
                        };

                        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
                    }
                    else if (noOpen)
                    {
                        _exitEvent.WaitOne();
                    }
                    else if (forceBrowser)
                    {
                        LaunchExternalBrowser(server.BaseUrl);
                        _exitEvent.WaitOne();
                    }
                    else
                    {
                        Runtime = new GuiRuntimeContext
                        {
                            BaseUrl = server.BaseUrl,
                            ExePath = exePath,
                            ExeDir = exeDir,
                            AppRoot = appRoot,
                            OwnsServer = true,
                            StandOnly = standOnly,
                            LanActive = server.LanActive,
                            LanUrls = server.LanUrls ?? new List<string>(),
                            ConfigDir = configDir,
                            LogsDir = logsDir,
                            Port = server.Port,
                            Server = server,
                            ConfigStore = configStore,
                            MediaLibrary = mediaLibrary
                        };

                        InitVlcSafe();
                        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
                        Services.VlcEngine.DisposeShared();
                    }

                    DetectorQALab.AppLogger.Info("Program", "Завершение работы ART Spot");
                }
            }
            catch (Exception ex)
            {
                try
                {
                    DetectorQALab.AppLogger.Error("Program", "Необработанная ошибка: " + ex);
                }
                catch { }
                return 1;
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
        }

        public static AppBuilder BuildAvaloniaApp()
        {
            return AppBuilder.Configure<App>()
                .UsePlatformDetect()
                .LogToTrace();
        }

        private static void InitVlcSafe()
        {
            try
            {
                Services.VlcEngine.EnsureInitialized();
            }
            catch (Exception ex)
            {
                DetectorQALab.AppLogger.Warn("VlcEngine", "Не удалось предварительно инициализировать LibVLC: " + ex.Message);
            }
        }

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

        private static void TryPopulateServerInfo(string baseUrl, GuiRuntimeContext ctx)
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
                    Dictionary<string, object> d = DetectorQALab.JsonUtil.AsDict(DetectorQALab.JsonUtil.DeserializeObj(json));
                    if (d != null)
                    {
                        ctx.LanActive = DetectorQALab.JsonUtil.GetBool(d, "lanActive", false);
                        ctx.Port = DetectorQALab.JsonUtil.GetInt(d, "port", ctx.Port);
                        IList arr = DetectorQALab.JsonUtil.AsIList(d.ContainsKey("lanUrls") ? d["lanUrls"] : null);
                        if (arr != null)
                        {
                            ctx.LanUrls = new List<string>();
                            foreach (object o in arr)
                            {
                                if (o != null) ctx.LanUrls.Add(Convert.ToString(o));
                            }
                        }
                    }
                }
            }
            catch
            {
            }
        }

        private static string ResolveAppRoot(string exeDir)
        {
            if (string.IsNullOrEmpty(exeDir)) return AppContext.BaseDirectory;
            if (Directory.Exists(Path.Combine(exeDir, "ui"))) return exeDir;
            try
            {
                DirectoryInfo? parent = Directory.GetParent(exeDir);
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
                    Dictionary<string, object> d = DetectorQALab.JsonUtil.AsDict(DetectorQALab.JsonUtil.DeserializeObj(sr.ReadToEnd()));
                    if (d == null || !DetectorQALab.JsonUtil.GetBool(d, "lanActive", false)) return false;
                    if (string.IsNullOrEmpty(bindHost)) return true;
                    IList arr = DetectorQALab.JsonUtil.AsIList(d.ContainsKey("lanUrls") ? d["lanUrls"] : null);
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

        public static void LaunchExternalBrowser(string url)
        {
            if (string.IsNullOrEmpty(url)) return;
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
