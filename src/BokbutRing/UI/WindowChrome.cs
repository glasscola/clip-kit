using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace BokbutRing.UI
{
    /// <summary>창 제목 표시줄을 다크 모드에 맞춘다(Windows 10 20H1 이상).</summary>
    public static class WindowChrome
    {
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        public static void ApplyDarkTitleBar(Window w, bool dark)
        {
            try
            {
                var h = new WindowInteropHelper(w).Handle;
                if (h == IntPtr.Zero) return;
                int v = dark ? 1 : 0;
                DwmSetWindowAttribute(h, DWMWA_USE_IMMERSIVE_DARK_MODE, ref v, sizeof(int));
            }
            catch
            {
                // 지원하지 않는 Windows에서는 제목 표시줄만 밝게 남는다.
            }
        }

        /// <summary>창이 만들어질 때 현재 테마를 적용하도록 연결한다.</summary>
        public static void Attach(Window w)
        {
            w.SourceInitialized += (s, e) => ApplyDarkTitleBar(w, Theme.Current.IsDark);
        }
    }
}
