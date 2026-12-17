using System;
using System.Runtime.InteropServices;
using BokbutRing.Native;
using static BokbutRing.Native.NativeMethods;

namespace BokbutRing.Input
{
    /// <summary>프로그램이 직접 주입한 입력을 표시하는 값(dwExtraInfo).</summary>
    internal static class InjectionMark
    {
        public static readonly IntPtr Value = new IntPtr(0x42425231); // "BBR1"
    }

    /// <summary>
    /// 전역 저수준 키보드 후크. 콜백은 판정만 하고 즉시 돌아온다(파일·클립보드 작업 금지).
    /// </summary>
    internal sealed class KeyboardHook : IDisposable
    {
        public delegate bool KeyHandler(int vk, bool down);

        private readonly LowLevelProc _proc;   // GC 방지
        private readonly KeyHandler _handler;
        private IntPtr _hook;

        /// <summary>
        /// 자동 시험 전용: BOKBUTRING_ACCEPT_INJECTED=1이면 다른 프로그램이 주입한 키도 처리한다.
        /// 이 프로그램이 주입한 키(표식)는 언제나 통과시킨다.
        /// </summary>
        private static readonly bool AcceptInjected =
            Environment.GetEnvironmentVariable("BOKBUTRING_ACCEPT_INJECTED") == "1";

        public KeyboardHook(KeyHandler handler)
        {
            _handler = handler;
            _proc = Callback;
        }

        public bool IsInstalled => _hook != IntPtr.Zero;

        public void Install()
        {
            if (_hook != IntPtr.Zero) return;
            _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(null), 0);
            if (_hook == IntPtr.Zero)
                Log.Write("키보드 후크 설치 실패: " + Marshal.GetLastWin32Error());
        }

        public void Uninstall()
        {
            if (_hook == IntPtr.Zero) return;
            UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }

        /// <summary>
        /// 후크를 다시 건다(새로 건 뒤 옛것을 풀어 빈틈이 없다).
        /// UI 스레드가 잠깐 막혀 후크 응답이 늦으면 Windows 7 이후는 후크를 알리지 않고 떼어 버리므로, 주기적으로 되살린다.
        /// </summary>
        public void Refresh()
        {
            if (_hook == IntPtr.Zero) return;
            IntPtr fresh = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(null), 0);
            if (fresh == IntPtr.Zero) return;   // 실패하면 기존 후크를 그대로 둔다
            UnhookWindowsHookEx(_hook);
            _hook = fresh;
        }

        private IntPtr Callback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                try
                {
                    var data = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
                    // 다른 프로그램(매크로·원격 도구)이나 이 프로그램이 주입한 입력은 건드리지 않는다.
                    bool injected = (data.flags & LLKHF_INJECTED) != 0;
                    bool ours = data.dwExtraInfo == InjectionMark.Value;
                    if (!ours && (!injected || AcceptInjected))
                    {
                        int msg = wParam.ToInt32();
                        bool down = msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN;
                        bool up = msg == WM_KEYUP || msg == WM_SYSKEYUP;
                        if ((down || up) && _handler((int)data.vkCode, down))
                            return new IntPtr(1);
                    }
                }
                catch (Exception ex)
                {
                    Log.Write("키보드 후크 처리 오류: " + ex.GetType().Name);
                }
            }
            return CallNextHookEx(_hook, nCode, wParam, lParam);
        }

        public void Dispose() => Uninstall();
    }

    /// <summary>메뉴가 열려 있는 동안만 켜는 마우스 후크(메뉴 밖 클릭 감지). 클릭은 삼키지 않는다.</summary>
    internal sealed class MouseHook : IDisposable
    {
        private readonly LowLevelProc _proc;
        private readonly Action<int, int> _onButtonDown;
        private IntPtr _hook;

        public MouseHook(Action<int, int> onButtonDown)
        {
            _onButtonDown = onButtonDown;
            _proc = Callback;
        }

        public void Install()
        {
            if (_hook != IntPtr.Zero) return;
            _hook = SetWindowsHookEx(WH_MOUSE_LL, _proc, GetModuleHandle(null), 0);
        }

        public void Uninstall()
        {
            if (_hook == IntPtr.Zero) return;
            UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }

        private IntPtr Callback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                int msg = wParam.ToInt32();
                if (msg == WM_LBUTTONDOWN || msg == WM_RBUTTONDOWN || msg == WM_MBUTTONDOWN)
                {
                    var data = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
                    try { _onButtonDown(data.pt.X, data.pt.Y); } catch { }
                }
            }
            return CallNextHookEx(_hook, nCode, wParam, lParam);
        }

        public void Dispose() => Uninstall();
    }

    /// <summary>앞 창이 바뀌는 것을 알려 준다(메뉴 닫기, 최근 사용 프로그램 기록).</summary>
    internal sealed class ForegroundWatcher : IDisposable
    {
        private readonly WinEventProc _proc;
        private readonly Action<IntPtr> _onChange;
        private IntPtr _hook;

        public ForegroundWatcher(Action<IntPtr> onChange)
        {
            _onChange = onChange;
            _proc = Callback;
            _hook = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _proc, 0, 0, WINEVENT_OUTOFCONTEXT);
        }

        private void Callback(IntPtr h, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
        {
            try { _onChange(hwnd); } catch { }
        }

        public void Dispose()
        {
            if (_hook != IntPtr.Zero) { UnhookWinEvent(_hook); _hook = IntPtr.Zero; }
        }
    }
}
