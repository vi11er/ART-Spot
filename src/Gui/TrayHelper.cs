using System;
using System.Diagnostics;
using System.IO;
using Avalonia.Controls;
using Avalonia.Platform;

namespace DetectorQALab.Gui
{
    internal static class TrayHelper
    {
        public static TrayIcon? CreateGuiTrayIcon(
            Action onShow,
            Action onStand,
            Action onWeb,
            Action onTui,
            Action onExit)
        {
            try
            {
                using Stream icoStream = AssetLoader.Open(new Uri("avares://DetectorQALab/Assets/app.ico"));
                NativeMenu menu = new NativeMenu();

                NativeMenuItem miShow = new NativeMenuItem("Показать ART Spot");
                miShow.Click += (_, __) => onShow();

                NativeMenuItem miStand = new NativeMenuItem("Открыть окно стенда");
                miStand.Click += (_, __) => onStand();

                NativeMenuItem miWeb = new NativeMenuItem("Открыть WEB UI в браузере");
                miWeb.Click += (_, __) => onWeb();

                NativeMenuItem miTui = new NativeMenuItem("Запустить TUI (консоль)");
                miTui.Click += (_, __) => onTui();

                NativeMenuItem miExit = new NativeMenuItem("Выход");
                miExit.Click += (_, __) => onExit();

                menu.Items.Add(miShow);
                menu.Items.Add(miStand);
                menu.Items.Add(miWeb);
                menu.Items.Add(miTui);
                menu.Items.Add(new NativeMenuItemSeparator());
                menu.Items.Add(miExit);

                TrayIcon icon = new TrayIcon
                {
                    Icon = new WindowIcon(icoStream),
                    ToolTipText = "ART Spot",
                    Menu = menu,
                    IsVisible = true
                };
                icon.Clicked += (_, __) => onShow();
                return icon;
            }
            catch (Exception ex)
            {
                DetectorQALab.AppLogger.Warn("TrayIcon", "Не удалось создать иконку трея: " + ex.Message);
                return null;
            }
        }

        public static TrayIcon? CreateWebTrayIcon(GuiRuntimeContext rt, Action onExit)
        {
            try
            {
                using Stream icoStream = AssetLoader.Open(new Uri("avares://DetectorQALab/Assets/app.ico"));
                NativeMenu menu = new NativeMenu();

                string localUrl = rt.BaseUrl;
                NativeMenuItem miOpenLocal = new NativeMenuItem("Открыть WEB UI (" + localUrl + ")");
                miOpenLocal.Click += (_, __) => Program.LaunchExternalBrowser(localUrl);
                menu.Items.Add(miOpenLocal);

                if (rt.LanActive && rt.LanUrls != null && rt.LanUrls.Count > 0)
                {
                    foreach (string lu in rt.LanUrls)
                    {
                        string lanUrl = lu;
                        if (string.IsNullOrEmpty(lanUrl)) continue;
                        NativeMenuItem miLan = new NativeMenuItem("Открыть по сети (" + lanUrl + ")");
                        miLan.Click += (_, __) => Program.LaunchExternalBrowser(lanUrl);
                        menu.Items.Add(miLan);
                    }
                }

                NativeMenuItem miStand = new NativeMenuItem("Открыть окно стенда");
                miStand.Click += (_, __) => LaunchStand(rt);
                menu.Items.Add(miStand);

                NativeMenuItem miGui = new NativeMenuItem("Открыть GUI");
                miGui.Click += (_, __) => LaunchGui(rt);
                menu.Items.Add(miGui);

                NativeMenuItem miTui = new NativeMenuItem("Запустить TUI");
                miTui.Click += (_, __) => LaunchTui(rt);
                menu.Items.Add(miTui);

                menu.Items.Add(new NativeMenuItemSeparator());

                NativeMenuItem miExit = new NativeMenuItem("Остановить WEB-сервер (Выход)");
                miExit.Click += (_, __) => onExit();
                menu.Items.Add(miExit);

                TrayIcon icon = new TrayIcon
                {
                    Icon = new WindowIcon(icoStream),
                    ToolTipText = "ART Spot — WEB (порт " + rt.Port + ")",
                    Menu = menu,
                    IsVisible = true
                };
                icon.Clicked += (_, __) => Program.LaunchExternalBrowser(localUrl);
                return icon;
            }
            catch (Exception ex)
            {
                DetectorQALab.AppLogger.Warn("TrayIcon", "Не удалось создать иконку трея WEB-режима: " + ex.Message);
                return null;
            }
        }

        public static void SafeDispose(ref TrayIcon? icon)
        {
            if (icon == null) return;
            try
            {
                icon.IsVisible = false;
                icon.Dispose();
            }
            catch
            {
            }
            icon = null;
        }

        private static string ResolveGuiExe(GuiRuntimeContext rt)
        {
            if (rt != null &&
                !string.IsNullOrEmpty(rt.ExePath) &&
                rt.ExePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                File.Exists(rt.ExePath))
            {
                return rt.ExePath;
            }
            string dir = (rt != null && !string.IsNullOrEmpty(rt.ExeDir)) ? rt.ExeDir : AppContext.BaseDirectory;
            return Path.Combine(dir, "DetectorQALab.exe");
        }

        public static void LaunchStand(GuiRuntimeContext rt)
        {
            try
            {
                string exe = ResolveGuiExe(rt);
                if (!File.Exists(exe))
                {
                    Program.LaunchExternalBrowser(rt.BaseUrl + "stand");
                    return;
                }
                string args = "--stand --port " + rt.Port;
                Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true, WorkingDirectory = rt.ExeDir });
            }
            catch
            {
                Program.LaunchExternalBrowser(rt.BaseUrl + "stand");
            }
        }

        public static void LaunchGui(GuiRuntimeContext rt)
        {
            try
            {
                string exe = ResolveGuiExe(rt);
                if (!File.Exists(exe)) return;
                string args = "--port " + rt.Port;
                Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true, WorkingDirectory = rt.ExeDir });
            }
            catch
            {
            }
        }

        public static bool LaunchTui(GuiRuntimeContext rt)
        {
            string tuiExe = Path.Combine(rt.ExeDir, "DetectorQALab.Tui.exe");
            if (!File.Exists(tuiExe)) return false;
            string args = "--tui" + (rt.Port > 0 && rt.Port != DetectorQALab.LocalServer.DefaultPort ? (" --port " + rt.Port) : "");
            try
            {
                Process.Start(new ProcessStartInfo(tuiExe, args) { UseShellExecute = true, WorkingDirectory = rt.ExeDir });
                DetectorQALab.AppLogger.Info("Gui", "Запущен TUI-клиент (" + args + ")");
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
