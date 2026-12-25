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

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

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

                // BGR format
                int captionColor = isDark ? 0x00272121 : 0x00FFFFFF;
                int textColor = isDark ? 0x00E8E2E2 : 0x002A2121;
                DwmSetWindowAttribute(hwnd, DWMWA_CAPTION_COLOR, ref captionColor, sizeof(int));
                DwmSetWindowAttribute(hwnd, DWMWA_TEXT_COLOR, ref textColor, sizeof(int));
            }
            catch
            {
            }
        }
    }
}
