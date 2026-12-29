using System;
using System.Runtime.InteropServices;
using Avalonia.Controls;

namespace DetectorQALab.Gui
{
    internal static class Win32Dwm
    {
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE_OLD = 19;
        private const int DWMWA_CAPTION_COLOR = 35;
        private const int DWMWA_TEXT_COLOR = 36;
        private const int SW_SHOW = 5;
        private const int SW_RESTORE = 9;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string? lpClassName, string? lpWindowName);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        public static bool TryFocusExistingWindowByTitle(string title)
        {
            if (!OperatingSystem.IsWindows() || string.IsNullOrEmpty(title)) return false;
            try
            {
                IntPtr hwnd = FindWindow(null, title);
                if (hwnd == IntPtr.Zero) return false;
                ShowWindow(hwnd, IsIconic(hwnd) ? SW_RESTORE : SW_SHOW);
                SetForegroundWindow(hwnd);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static void ApplyWindowTheme(Window window, bool isDark)
        {
            if (!OperatingSystem.IsWindows() || window == null) return;
            try
            {
                var platformHandle = window.TryGetPlatformHandle();
                IntPtr hwnd = platformHandle != null ? platformHandle.Handle : IntPtr.Zero;
                if (hwnd == IntPtr.Zero) return;

                int dark = isDark ? 1 : 0;
                if (DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int)) != 0)
                {
                    DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE_OLD, ref dark, sizeof(int));
                }

                // BGR format (COLORREF: 0x00BBGGRR)
                int captionColor = isDark ? 0x00272121 : 0x00E6E2E1;
                int textColor = isDark ? 0x00E8E2E2 : 0x00282120;
                DwmSetWindowAttribute(hwnd, DWMWA_CAPTION_COLOR, ref captionColor, sizeof(int));
                DwmSetWindowAttribute(hwnd, DWMWA_TEXT_COLOR, ref textColor, sizeof(int));
            }
            catch
            {
            }
        }
    }
}
