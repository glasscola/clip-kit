using System;
using System.Collections.Generic;

namespace BokbutRing.Input
{
    public enum InputState { Idle, Pressing, MenuOpen }

    /// <summary>열린 메뉴의 용도: 붙여넣기(Ctrl+V 길게) / 저장(Ctrl+C 길게).</summary>
    public enum MenuKind { Paste, Save }

    public enum CommandKind
    {
        StartHoldTimer,
        CancelHoldTimer,
        ShortPaste,     // 평소 붙여넣기(원문)를 주입
        ShortCopy,      // 평소 복사를 주입
        OpenMenu,       // 붙여넣기 메뉴
        OpenSaveMenu,   // 복사한 뒤 저장 메뉴
        CloseMenu,
        SelectSlot,     // Arg = 0..3
        PasteRaw,       // 메뉴 가운데 / Enter
        SwitchSet,      // Arg = -1 / +1
    }

    public struct Command
    {
        public CommandKind Kind;
        public int Arg;
        public Command(CommandKind kind, int arg = 0) { Kind = kind; Arg = arg; }
        public override string ToString() => Arg == 0 ? Kind.ToString() : Kind + "(" + Arg + ")";
    }

    public struct Mods
    {
        public bool Ctrl, Shift, Alt, Win;
        public Mods(bool ctrl, bool shift = false, bool alt = false, bool win = false) { Ctrl = ctrl; Shift = shift; Alt = alt; Win = win; }
        public bool OnlyCtrl => Ctrl && !Shift && !Alt && !Win;
    }

    public sealed class Hotkey
    {
        public int Vk;
        public bool Ctrl, Shift, Alt, Win;
        public bool Matches(int vk, Mods m) => vk == Vk && m.Ctrl == Ctrl && m.Shift == Shift && m.Alt == Alt && m.Win == Win;
    }

    public sealed class KeyResult
    {
        public bool Swallow;
        public readonly List<Command> Commands = new List<Command>();
        public static readonly KeyResult PassThrough = new KeyResult();
        public static KeyResult SwallowOnly() => new KeyResult { Swallow = true };
    }

    /// <summary>
    /// 키 입력 판정만 하는 순수 상태 기계. 후크·타이머·창은 모른다(단위 시험 대상).
    /// Ctrl+V 짧게 = 평소 붙여넣기, 길게 = 붙여넣기 메뉴. Ctrl+C 짧게 = 평소 복사, 길게 = 복사 후 저장 메뉴.
    /// PLAN.md 4.3 참고.
    /// </summary>
    public sealed class InputMachine
    {
        public const int VK_V = 0x56;
        public const int VK_C = 0x43;
        public const int VK_RETURN = 0x0D;
        public const int VK_ESCAPE = 0x1B;
        public const int VK_LEFT = 0x25;
        public const int VK_RIGHT = 0x27;
        public const int RepeatWindowMs = 600;

        private readonly HashSet<int> _swallowedDowns = new HashSet<int>();
        private readonly Dictionary<int, int> _lastDown = new Dictionary<int, int>();
        private int _pressKey;

        public InputState State { get; private set; } = InputState.Idle;
        public MenuKind Menu { get; private set; } = MenuKind.Paste;
        public bool UseHotkey { get; set; }
        public Hotkey Hotkey { get; set; }
        /// <summary>Ctrl+C 길게 눌러 저장 메뉴 열기.</summary>
        public bool CopySaveEnabled { get; set; } = true;
        /// <summary>시각(ms). 시험에서 바꿔 끼운다.</summary>
        public Func<int> Clock { get; set; } = () => Environment.TickCount;

        public static bool IsModifier(int vk) =>
            vk == 0x10 || vk == 0x11 || vk == 0x12 || vk == 0xA0 || vk == 0xA1 || vk == 0xA2 ||
            vk == 0xA3 || vk == 0xA4 || vk == 0xA5 || vk == 0x5B || vk == 0x5C;

        public static int DigitIndex(int vk)
        {
            if (vk >= 0x31 && vk <= 0x34) return vk - 0x31;   // 1~4
            if (vk >= 0x61 && vk <= 0x64) return vk - 0x61;   // 숫자패드 1~4
            return -1;
        }

        /// <summary>지금 설정에서 이 키 조합이 길게/짧게 판정 대상인지.</summary>
        public bool IsHoldTrigger(int vk, Mods mods)
        {
            if (!mods.OnlyCtrl) return false;
            if (vk == VK_V) return !UseHotkey;
            if (vk == VK_C) return CopySaveEnabled;
            return false;
        }

        /// <param name="bypass">제외 프로그램·일시 중지·단축키 녹화 중이면 true: Idle에서 아무것도 가로채지 않는다.</param>
        public KeyResult KeyDown(int vk, Mods mods, bool bypass)
        {
            var result = KeyDownCore(vk, mods, bypass);
            if (vk == VK_V || vk == VK_C) _lastDown[vk] = Clock();
            return result;
        }

        private KeyResult KeyDownCore(int vk, Mods mods, bool bypass)
        {
            switch (State)
            {
                case InputState.Idle:
                    // 메뉴가 닫힌 뒤에도 키를 계속 누르고 있으면 오는 자동 반복: 새 누르기로 보지 않는다.
                    // 키업을 놓친 경우(잠금 화면 등)에 키가 영영 막히지 않도록, 마지막 입력 뒤 600ms 안의 것만 반복으로 본다.
                    if ((vk == VK_V || vk == VK_C) && _swallowedDowns.Contains(vk))
                    {
                        _lastDown.TryGetValue(vk, out int last);
                        if (unchecked(Clock() - last) < RepeatWindowMs) return KeyResult.SwallowOnly();
                        _swallowedDowns.Remove(vk);
                    }
                    if (bypass) return KeyResult.PassThrough;
                    if (UseHotkey && Hotkey != null && Hotkey.Matches(vk, mods))
                    {
                        State = InputState.MenuOpen;
                        Menu = MenuKind.Paste;
                        return Swallow(vk, new Command(CommandKind.OpenMenu));
                    }
                    if (IsHoldTrigger(vk, mods))
                    {
                        State = InputState.Pressing;
                        _pressKey = vk;
                        return Swallow(vk, new Command(CommandKind.StartHoldTimer));
                    }
                    return KeyResult.PassThrough;

                case InputState.Pressing:
                    if (vk == _pressKey) return Swallow(vk);           // 자동 반복
                    if (IsModifier(vk)) return KeyResult.PassThrough;
                    // 다른 키가 끼어들면 짧게 누르기로 확정하고 그 키는 통과
                    State = InputState.Idle;
                    var r = new KeyResult();
                    r.Commands.Add(new Command(CommandKind.CancelHoldTimer));
                    r.Commands.Add(new Command(ShortKind(_pressKey)));
                    return r;

                case InputState.MenuOpen:
                    if (IsModifier(vk)) return KeyResult.PassThrough;
                    int d = DigitIndex(vk);
                    if (d >= 0) return Swallow(vk, new Command(CommandKind.SelectSlot, d));
                    if (vk == VK_RETURN)
                        return Menu == MenuKind.Paste ? Swallow(vk, new Command(CommandKind.PasteRaw)) : Swallow(vk);
                    if (vk == VK_ESCAPE) { State = InputState.Idle; return Swallow(vk, new Command(CommandKind.CloseMenu)); }
                    if (vk == VK_LEFT) return Swallow(vk, new Command(CommandKind.SwitchSet, -1));
                    if (vk == VK_RIGHT) return Swallow(vk, new Command(CommandKind.SwitchSet, +1));
                    if (vk == VK_V || vk == VK_C) return Swallow(vk);
                    if (UseHotkey && Hotkey != null && vk == Hotkey.Vk) return Swallow(vk);
                    // 그 밖의 키: 메뉴를 닫고 키는 그대로 통과(Q5)
                    State = InputState.Idle;
                    var close = new KeyResult();
                    close.Commands.Add(new Command(CommandKind.CloseMenu));
                    return close;
            }
            return KeyResult.PassThrough;
        }

        private static CommandKind ShortKind(int key) => key == VK_C ? CommandKind.ShortCopy : CommandKind.ShortPaste;

        public KeyResult KeyUp(int vk)
        {
            var r = new KeyResult();
            if (_swallowedDowns.Remove(vk)) r.Swallow = true;
            if (State == InputState.Pressing && vk == _pressKey)
            {
                State = InputState.Idle;
                r.Swallow = true;
                r.Commands.Add(new Command(CommandKind.CancelHoldTimer));
                r.Commands.Add(new Command(ShortKind(_pressKey)));
            }
            return r;
        }

        public KeyResult HoldElapsed()
        {
            var r = new KeyResult();
            if (State == InputState.Pressing)
            {
                State = InputState.MenuOpen;
                Menu = _pressKey == VK_C ? MenuKind.Save : MenuKind.Paste;
                r.Commands.Add(new Command(Menu == MenuKind.Save ? CommandKind.OpenSaveMenu : CommandKind.OpenMenu));
            }
            return r;
        }

        /// <summary>메뉴가 선택·바깥 클릭·포커스 변경 등으로 닫혔을 때 호출.</summary>
        public void MenuClosed()
        {
            if (State == InputState.MenuOpen) State = InputState.Idle;
        }

        /// <summary>설정에서 연 미리보기 메뉴처럼 키 입력 없이 메뉴를 열 때.</summary>
        public void MenuOpenedExternally()
        {
            State = InputState.MenuOpen;
            Menu = MenuKind.Paste;
        }

        public void Reset()
        {
            State = InputState.Idle;
            _swallowedDowns.Clear();
        }

        private KeyResult Swallow(int vk, params Command[] cmds)
        {
            var r = new KeyResult { Swallow = true };
            _swallowedDowns.Add(vk);
            r.Commands.AddRange(cmds);
            return r;
        }
    }
}
