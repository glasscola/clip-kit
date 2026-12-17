using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using BokbutRing.Input;
using static BokbutRing.Native.NativeMethods;

namespace BokbutRing.Clipboard
{
    /// <summary>
    /// 붙여넣기 실행. 원문은 시스템 클립보드에 그대로 둔다.
    /// 저장 문구는 "클립보드 스냅숏 → 문구로 교체 → Ctrl+V 주입 → 대기 → 원문 복원" 순서(PLAN.md 4.4).
    /// </summary>
    internal sealed class PasteEngine : IDisposable
    {
        private const int VK_CONTROL = 0x11;
        private const int VK_V = 0x56;
        private const int VK_C = 0x43;
        private const int RetryIntervalMs = 100;   // 복원 재시도 간격
        private const int MaxRestoreAttempts = 30;  // 약 3초
        // 클립보드를 바꾼 직후에는 대상 앱(새 메모장 등)이 변경 알림을 처리하느라 Ctrl+V를 놓칠 수 있어 잠깐 기다린다.
        private const int SendAfterSetMs = 60;

        private readonly Dispatcher _dispatcher;
        private readonly Func<int> _restoreDelayMs;
        private readonly Win32Clipboard _clip = new Win32Clipboard();
        private DispatcherTimer _restoreTimer;
        private DispatcherTimer _sendTimer;
        private ClipboardSnapshot _pending;
        private uint _ourSequence;
        private int _attempts;

        public PasteEngine(Dispatcher dispatcher, Func<int> restoreDelayMs)
        {
            _dispatcher = dispatcher;
            _restoreDelayMs = restoreDelayMs;
        }

        public bool HasRestorePending => _pending != null;

        public static bool ClipboardHasContent()
        {
            try { return CountClipboardFormats() > 0; } catch { return true; }
        }

        /// <summary>평소 붙여넣기: 클립보드를 건드리지 않고 Ctrl+V만 보낸다.</summary>
        public void PasteRaw()
        {
            FinishPendingRestore();
            Log.Trace("raw send Ctrl+V");
            SendCtrlV();
        }

        /// <summary>평소 복사: Ctrl+C를 보낸다(대기 중인 원문 복원은 먼저 끝낸다).</summary>
        public void SendCopy()
        {
            FinishPendingRestore();
            Log.Trace("send Ctrl+C");
            SendCtrlKey(VK_C);
        }

        /// <summary>지금 클립보드의 글자(저장 메뉴용).</summary>
        public string ReadText() => _clip.GetText(10);

        /// <summary>저장 문구 붙여넣기.</summary>
        public bool PasteText(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            FinishPendingRestore();

            var snapshot = _clip.TakeSnapshot(10);
            if (snapshot == null)
            {
                Log.Write("클립보드 스냅숏 실패 - 원문을 지키기 위해 문구 붙여넣기를 취소합니다.");
                return false;
            }
            if (!_clip.SetText(text, 10))
            {
                Log.Write("클립보드에 문구를 넣지 못했습니다.");
                return false;
            }
            _ourSequence = GetClipboardSequenceNumber();
            _pending = snapshot;
            _attempts = 0;
            Log.Trace("phrase set");
            _sendTimer = new DispatcherTimer(DispatcherPriority.Normal, _dispatcher) { Interval = TimeSpan.FromMilliseconds(SendAfterSetMs) };
            _sendTimer.Tick += (s, e) => SendPendingPaste();
            _sendTimer.Start();
            return true;
        }

        private void SendPendingPaste()
        {
            if (_sendTimer == null) return;
            _sendTimer.Stop();
            _sendTimer = null;
            Log.Trace("send Ctrl+V for phrase");
            SendCtrlV();
            Schedule(_restoreDelayMs());
        }

        private void Schedule(int ms)
        {
            _restoreTimer?.Stop();
            _restoreTimer = new DispatcherTimer(DispatcherPriority.Normal, _dispatcher) { Interval = TimeSpan.FromMilliseconds(ms) };
            _restoreTimer.Tick += (s, e) => TryRestore(false);
            _restoreTimer.Start();
        }

        /// <summary>대기 중인 원문 복원을 지금 끝낸다. 그 사이 사용자가 새로 복사했으면 복원하지 않는다.</summary>
        public void FinishPendingRestore() => TryRestore(true);

        /// <param name="now">true면 지금 바로(조금 더 오래) 시도하고 결과와 관계없이 끝낸다.</param>
        private void TryRestore(bool now)
        {
            if (_sendTimer != null)
            {
                // 문구용 Ctrl+V를 보내기 전에 다음 붙여넣기가 왔다: 먼저 보내고, 대상 앱이 읽을 시간을 준 뒤 복원한다.
                SendPendingPaste();
                if (now) Thread.Sleep(_restoreDelayMs());
            }
            _restoreTimer?.Stop();
            _restoreTimer = null;
            if (_pending == null) return;

            if (GetClipboardSequenceNumber() != _ourSequence)
            {
                Log.Trace("restore skipped(new copy)");
                _pending = null;
                return; // 사용자의 새 복사를 보호
            }

            int t0 = Environment.TickCount;
            bool ok = _clip.Restore(_pending, now ? 25 : 3);
            Log.Trace("restore " + (ok ? "done" : "busy") + " ms=" + (Environment.TickCount - t0) + " try=" + (_attempts + 1));
            if (ok || now || ++_attempts >= MaxRestoreAttempts)
            {
                if (!ok) Log.Write("클립보드 원문을 되돌리지 못했습니다(다른 프로그램이 클립보드를 쓰는 중).");
                _pending = null;
                return;
            }
            Schedule(RetryIntervalMs); // 다른 프로그램이 클립보드를 쓰는 중: 멈추지 않고 잠시 뒤 다시
        }

        public void Dispose()
        {
            FinishPendingRestore();
            _clip.Dispose();
        }

        /// <summary>
        /// Ctrl+V 주입. 사용자가 Ctrl을 누르고 있으면 V만, 아니면 Ctrl까지 보낸다.
        /// </summary>
        public static void SendCtrlV() => SendCtrlKey(VK_V);

        private static void SendCtrlKey(int key)
        {
            bool ctrlHeld = (GetAsyncKeyState(VK_CONTROL) & 0x8000) != 0;
            var inputs = new List<INPUT>();
            if (!ctrlHeld) inputs.Add(Key(VK_CONTROL, false));
            inputs.Add(Key(key, false));
            inputs.Add(Key(key, true));
            if (!ctrlHeld) inputs.Add(Key(VK_CONTROL, true));
            var arr = inputs.ToArray();
            uint sent = SendInput((uint)arr.Length, arr, Marshal.SizeOf(typeof(INPUT)));
            if (sent != arr.Length)
            {
                Log.Write("SendInput 일부 실패(" + sent + "/" + arr.Length + "), 다시 시도합니다.");
                if (sent == 0) SendInput((uint)arr.Length, arr, Marshal.SizeOf(typeof(INPUT)));
            }
        }

        private static INPUT Key(int vk, bool up)
        {
            return new INPUT
            {
                type = INPUT_KEYBOARD,
                U = new InputUnion
                {
                    ki = new KEYBDINPUT
                    {
                        wVk = (ushort)vk,
                        wScan = (ushort)MapVirtualKey((uint)vk, 0),
                        dwFlags = up ? KEYEVENTF_KEYUP : 0,
                        dwExtraInfo = InjectionMark.Value,
                    }
                }
            };
        }
    }
}
