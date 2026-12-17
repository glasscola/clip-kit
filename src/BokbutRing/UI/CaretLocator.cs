using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Text;
using static BokbutRing.Native.NativeMethods;

namespace BokbutRing.UI
{
    /// <summary>입력 커서(캐럿) 위치를 화면 픽셀 좌표로 찾는다. 실패하면 null.</summary>
    internal static class CaretLocator
    {
        public struct CaretInfo
        {
            public int X, Y;        // 캐럿 중심
            public int Height;      // 캐럿 높이(아래 배치 때 사용)
        }

        /// <summary>① GetGUIThreadInfo: 빠르다. 메모장·일반 Win32 입력칸.</summary>
        public static CaretInfo? FromGuiThread()
        {
            IntPtr fg = GetForegroundWindow();
            if (fg == IntPtr.Zero) return null;
            uint tid = GetWindowThreadProcessId(fg, out _);
            var info = new GUITHREADINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(GUITHREADINFO)) };
            if (!GetGUIThreadInfo(tid, ref info) || info.hwndCaret == IntPtr.Zero) return null;
            var r = info.rcCaret;
            if (r.Right - r.Left <= 0 && r.Bottom - r.Top <= 0) return null;
            var p = new POINT { X = r.Left, Y = r.Top };
            if (!ClientToScreen(info.hwndCaret, ref p)) return null;
            int h = Math.Max(1, r.Bottom - r.Top);
            return new CaretInfo { X = p.X, Y = p.Y + h / 2, Height = h };
        }

        /// <summary>② UI 자동화: Chrome·Office 등. 느릴 수 있어 백그라운드에서 부르고 제한 시간을 둔다.</summary>
        public static Task<CaretInfo?> FromAutomationAsync()
        {
            return Task.Run(() =>
            {
                try
                {
                    var el = AutomationElement.FocusedElement;
                    if (el == null) return (CaretInfo?)null;
                    if (!el.TryGetCurrentPattern(TextPattern.Pattern, out object pat)) return null;
                    var tp = (TextPattern)pat;
                    var sel = tp.GetSelection();
                    if (sel == null || sel.Length == 0) return null;
                    var range = sel[0];
                    var rects = range.GetBoundingRectangles();
                    if (rects == null || rects.Length == 0)
                    {
                        var clone = range.Clone();
                        clone.ExpandToEnclosingUnit(TextUnit.Character);
                        rects = clone.GetBoundingRectangles();
                    }
                    if (rects == null || rects.Length == 0) return null;
                    Rect last = rects[rects.Length - 1];
                    if (last.IsEmpty || double.IsNaN(last.X)) return null;
                    return new CaretInfo
                    {
                        X = (int)last.Left,
                        Y = (int)(last.Top + last.Height / 2),
                        Height = Math.Max(1, (int)last.Height),
                    };
                }
                catch
                {
                    return null;
                }
            });
        }

        /// <summary>첫 UI 자동화 호출은 느리므로 시작 시 미리 한 번 불러 둔다.</summary>
        public static void WarmUp()
        {
            Task.Run(() => { try { var _ = AutomationElement.FocusedElement; } catch { } });
        }

        public static CaretInfo Mouse()
        {
            GetCursorPos(out var p);
            return new CaretInfo { X = p.X, Y = p.Y, Height = 0 };
        }
    }
}
