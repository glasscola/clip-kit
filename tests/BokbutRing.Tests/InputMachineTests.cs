using System.Linq;
using BokbutRing.Input;
using Xunit;

namespace BokbutRing.Tests
{
    public class InputMachineTests
    {
        private const int V = 0x56, ONE = 0x31, FOUR = 0x34, NUM2 = 0x62, A = 0x41, CTRL = 0xA2;
        private static readonly Mods Ctrl = new Mods(true);
        private static readonly Mods None = new Mods(false);

        private static CommandKind[] Kinds(KeyResult r) => r.Commands.Select(c => c.Kind).ToArray();

        [Fact]
        public void 짧게_누르면_평소_붙여넣기()
        {
            var m = new InputMachine();
            var down = m.KeyDown(V, Ctrl, false);
            Assert.True(down.Swallow);
            Assert.Equal(new[] { CommandKind.StartHoldTimer }, Kinds(down));
            var up = m.KeyUp(V);
            Assert.True(up.Swallow);
            Assert.Equal(new[] { CommandKind.CancelHoldTimer, CommandKind.ShortPaste }, Kinds(up));
            Assert.Equal(InputState.Idle, m.State);
        }

        [Fact]
        public void 길게_누르면_메뉴_열리고_떼도_유지()
        {
            var m = new InputMachine();
            m.KeyDown(V, Ctrl, false);
            Assert.True(m.KeyDown(V, Ctrl, false).Swallow);         // 자동 반복은 삼키고 명령 없음
            Assert.Empty(m.KeyDown(V, Ctrl, false).Commands);
            Assert.Equal(new[] { CommandKind.OpenMenu }, Kinds(m.HoldElapsed()));
            var up = m.KeyUp(V);
            Assert.True(up.Swallow);
            Assert.Empty(up.Commands);                                 // 손을 떼도 붙여넣지 않음
            Assert.Equal(InputState.MenuOpen, m.State);
            Assert.False(m.KeyUp(CTRL).Swallow);
        }

        [Fact]
        public void 메뉴에서_숫자는_칸_선택()
        {
            var m = Open();
            var r = m.KeyDown(ONE, None, false);
            Assert.True(r.Swallow);
            Assert.Equal(CommandKind.SelectSlot, r.Commands[0].Kind);
            Assert.Equal(0, r.Commands[0].Arg);
            Assert.True(m.KeyUp(ONE).Swallow);
            Assert.Equal(3, m.KeyDown(FOUR, Ctrl, false).Commands[0].Arg);   // Ctrl을 누른 채 숫자도 인정
            Assert.Equal(1, m.KeyDown(NUM2, None, false).Commands[0].Arg);   // 숫자패드
        }

        [Fact]
        public void 메뉴에서_Enter_Esc_방향키()
        {
            var m = Open();
            Assert.Equal(CommandKind.PasteRaw, m.KeyDown(InputMachine.VK_RETURN, None, false).Commands[0].Kind);
            var left = m.KeyDown(InputMachine.VK_LEFT, None, false);
            Assert.Equal(CommandKind.SwitchSet, left.Commands[0].Kind);
            Assert.Equal(-1, left.Commands[0].Arg);
            Assert.Equal(1, m.KeyDown(InputMachine.VK_RIGHT, None, false).Commands[0].Arg);
            var esc = m.KeyDown(InputMachine.VK_ESCAPE, None, false);
            Assert.True(esc.Swallow);
            Assert.Equal(CommandKind.CloseMenu, esc.Commands[0].Kind);
            Assert.Equal(InputState.Idle, m.State);
        }

        [Fact]
        public void 메뉴에서_다른_글자는_메뉴를_닫고_통과()
        {
            var m = Open();
            var r = m.KeyDown(A, None, false);
            Assert.False(r.Swallow);
            Assert.Equal(new[] { CommandKind.CloseMenu }, Kinds(r));
            Assert.Equal(InputState.Idle, m.State);
            Assert.False(m.KeyUp(A).Swallow);
        }

        [Fact]
        public void 누르는_중_다른_키가_오면_짧게_누르기로_확정()
        {
            var m = new InputMachine();
            m.KeyDown(V, Ctrl, false);
            var r = m.KeyDown(A, Ctrl, false);
            Assert.False(r.Swallow);
            Assert.Equal(new[] { CommandKind.CancelHoldTimer, CommandKind.ShortPaste }, Kinds(r));
            Assert.True(m.KeyUp(V).Swallow);       // 삼킨 V의 키업도 삼킴
            Assert.Empty(m.KeyUp(V).Commands);
        }

        [Fact]
        public void 다른_조합과_제외_프로그램은_건드리지_않음()
        {
            var m = new InputMachine();
            Assert.False(m.KeyDown(V, new Mods(true, shift: true), false).Swallow);   // Ctrl+Shift+V
            Assert.False(m.KeyDown(V, new Mods(true, alt: true), false).Swallow);     // Ctrl+Alt+V
            Assert.False(m.KeyDown(V, new Mods(false, win: true), false).Swallow);    // Win+V
            Assert.False(m.KeyDown(V, None, false).Swallow);                          // V
            Assert.False(m.KeyDown(V, Ctrl, true).Swallow);                           // 제외·일시 중지
            Assert.False(m.KeyUp(V).Swallow);
            Assert.Equal(InputState.Idle, m.State);
        }

        [Fact]
        public void 단축키_모드에서는_CtrlV를_통과()
        {
            var m = new InputMachine { UseHotkey = true, Hotkey = new Hotkey { Vk = 0x20, Ctrl = true, Shift = true } };
            Assert.False(m.KeyDown(V, Ctrl, false).Swallow);
            Assert.False(m.KeyUp(V).Swallow);
            var r = m.KeyDown(0x20, new Mods(true, shift: true), false);
            Assert.True(r.Swallow);
            Assert.Equal(new[] { CommandKind.OpenMenu }, Kinds(r));
            Assert.Equal(InputState.MenuOpen, m.State);
            Assert.True(m.KeyDown(0x20, new Mods(true, shift: true), false).Swallow); // 반복
        }

        [Fact]
        public void 메뉴가_밖에서_닫히면_Idle()
        {
            var m = Open();
            m.MenuClosed();
            Assert.Equal(InputState.Idle, m.State);
            Assert.False(m.KeyDown(ONE, None, false).Swallow);
        }

        private static InputMachine Open()
        {
            var m = new InputMachine();
            m.KeyDown(V, Ctrl, false);
            m.HoldElapsed();
            m.KeyUp(V);
            return m;
        }

        [Fact]
        public void 메뉴가_닫힌_뒤_V를_계속_누르고_있으면_반복은_무시()
        {
            int t = 1000;
            var m = new InputMachine { Clock = () => t };
            m.KeyDown(V, Ctrl, false);
            m.HoldElapsed();
            m.MenuClosed();                                           // 앞 창 변경 등으로 메뉴가 닫힘
            t += 40;
            var rep = m.KeyDown(V, Ctrl, false);                      // 아직 누르고 있어 오는 자동 반복
            Assert.True(rep.Swallow);
            Assert.Empty(rep.Commands);
            Assert.Equal(InputState.Idle, m.State);
            var up = m.KeyUp(V);
            Assert.True(up.Swallow);
            Assert.Empty(up.Commands);                                // 떼도 붙여넣지 않음
            t += 50;
            Assert.Equal(new[] { CommandKind.StartHoldTimer }, Kinds(m.KeyDown(V, Ctrl, false)));  // 다음 누르기는 정상
        }

        [Fact]
        public void V_키업을_놓쳐도_잠시_뒤_새_누르기는_정상()
        {
            int t = 1000;
            var m = new InputMachine { Clock = () => t };
            m.KeyDown(V, Ctrl, false);
            m.HoldElapsed();
            m.MenuClosed();                                           // 키업이 오지 않은 채로 닫힘
            t += 5000;
            Assert.Equal(new[] { CommandKind.StartHoldTimer }, Kinds(m.KeyDown(V, Ctrl, false)));
        }

        private const int C = 0x43, ENTER = 0x0D;

        [Fact]
        public void Ctrl_C_짧게는_평소_복사()
        {
            var m = new InputMachine();
            var down = m.KeyDown(C, Ctrl, false);
            Assert.True(down.Swallow);
            Assert.Equal(new[] { CommandKind.StartHoldTimer }, Kinds(down));
            Assert.Equal(new[] { CommandKind.CancelHoldTimer, CommandKind.ShortCopy }, Kinds(m.KeyUp(C)));
            Assert.Equal(InputState.Idle, m.State);
        }

        [Fact]
        public void Ctrl_C_길게는_저장_메뉴_Enter는_아무것도_안함()
        {
            var m = new InputMachine();
            m.KeyDown(C, Ctrl, false);
            Assert.Equal(new[] { CommandKind.OpenSaveMenu }, Kinds(m.HoldElapsed()));
            Assert.Equal(MenuKind.Save, m.Menu);
            Assert.Empty(m.KeyUp(C).Commands);
            var enter = m.KeyDown(ENTER, None, false);
            Assert.True(enter.Swallow);
            Assert.Empty(enter.Commands);
            Assert.Equal(new[] { CommandKind.SelectSlot }, Kinds(m.KeyDown(ONE, None, false)));
            Assert.Equal(InputState.MenuOpen, m.State);
        }

        [Fact]
        public void Ctrl_C_저장을_끄거나_다른_조합이면_건드리지_않음()
        {
            var m = new InputMachine { CopySaveEnabled = false };
            Assert.False(m.KeyDown(C, Ctrl, false).Swallow);
            var m2 = new InputMachine();
            Assert.False(m2.KeyDown(C, new Mods(true, shift: true), false).Swallow);   // Ctrl+Shift+C
            Assert.False(m2.KeyDown(C, Ctrl, true).Swallow);                          // 제외 프로그램
        }

        [Fact]
        public void 붙여넣기_메뉴는_Paste_종류()
        {
            var m = new InputMachine();
            m.KeyDown(V, Ctrl, false);
            Assert.Equal(new[] { CommandKind.OpenMenu }, Kinds(m.HoldElapsed()));
            Assert.Equal(MenuKind.Paste, m.Menu);
        }
    }
}
