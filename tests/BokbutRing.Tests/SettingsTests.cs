using System;
using System.IO;
using System.Text;
using BokbutRing.Settings;
using Xunit;

namespace BokbutRing.Tests
{
    public class SettingsTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "bbr-test-" + Guid.NewGuid().ToString("N"));

        public SettingsTests() { BokbutRing.Log.FolderOverride = _dir; }

        public void Dispose()
        {
            try { Directory.Delete(_dir, true); } catch { }
        }

        [Fact]
        public void 기본값은_4묶음_4칸()
        {
            var s = AppSettings.CreateDefault();
            Assert.Equal(4, s.Sets.Count);
            Assert.All(s.Sets, set => Assert.Equal(4, set.Slots.Count));
            Assert.Equal(300, s.Options.Trigger.HoldMs);
            Assert.Equal(200, s.Options.MenuDiameter);
            Assert.Contains("mstsc.exe", s.Options.ExcludedProcesses);
        }

        [Fact]
        public void 저장_후_다시_읽으면_같은_값()
        {
            var store = new SettingsStore(_dir);
            var s = AppSettings.CreateDefault();
            s.Sets[2].Slots[1].Text = "안녕하세요 고객님\n줄바꿈 \"따옴표\"";
            s.ActiveSet = 2;
            s.Options.MenuDiameter = 240;
            s.Options.MotionSpeed = "fast";
            s.Options.Trigger.HoldMs = 450;
            store.Save(s);
            store.Save(s); // 두 번째 저장은 .bak을 만든다
            Assert.True(File.Exists(store.BackupPath));
            var loaded = new SettingsStore(_dir).Load();
            Assert.Equal("안녕하세요 고객님\n줄바꿈 \"따옴표\"", loaded.Sets[2].Slots[1].Text);
            Assert.Equal(2, loaded.ActiveSet);
            Assert.Equal(240, loaded.Options.MenuDiameter);
            Assert.Equal("fast", loaded.Options.MotionSpeed);
            Assert.Equal(450, loaded.Options.Trigger.HoldMs);
            Assert.False(File.Exists(store.FilePath + ".tmp"));
        }

        [Fact]
        public void 범위_밖_값과_빠진_항목은_기본값으로()
        {
            var json = "{\"activeSet\":9,\"options\":{\"menuDiameter\":999,\"motionSpeed\":\"warp\",\"trigger\":{\"holdMs\":5}}}";
            var s = SettingsStore.Deserialize(Encoding.UTF8.GetBytes(json));
            Assert.Equal(0, s.ActiveSet);
            Assert.Equal(200, s.Options.MenuDiameter);
            Assert.Equal("normal", s.Options.MotionSpeed);
            Assert.Equal(300, s.Options.Trigger.HoldMs);
            Assert.Equal("holdCtrlV", s.Options.Trigger.Mode);
            Assert.Equal(4, s.Sets.Count);
            Assert.NotNull(s.Options.ExcludedProcesses);
        }

        [Fact]
        public void 화면_모드는_처음_기본이고_잘못된_값은_기본으로()
        {
            Assert.Equal("light", AppSettings.CreateDefault().Options.ThemeMode);
            var s = SettingsStore.Deserialize(Encoding.UTF8.GetBytes("{\"options\":{\"themeMode\":\"neon\"}}"));
            Assert.Equal("light", s.Options.ThemeMode);
            var d = SettingsStore.Deserialize(Encoding.UTF8.GetBytes("{\"options\":{\"themeMode\":\"dark\"}}"));
            Assert.Equal("dark", d.Options.ThemeMode);
        }

        [Fact]
        public void 단축키_모드인데_단축키가_없으면_길게_누르기로()
        {
            var s = SettingsStore.Deserialize(Encoding.UTF8.GetBytes("{\"options\":{\"trigger\":{\"mode\":\"hotkey\"}}}"));
            Assert.Equal("holdCtrlV", s.Options.Trigger.Mode);
        }

        [Fact]
        public void 본파일이_깨지면_bak으로_복구하고_깨진_파일은_보존()
        {
            var store = new SettingsStore(_dir);
            var s = AppSettings.CreateDefault();
            s.Sets[0].Slots[0].Text = "백업본";
            store.Save(s);
            s.Sets[0].Slots[0].Text = "새 값";
            store.Save(s);                              // .bak = "백업본"
            File.WriteAllText(store.FilePath, "{ 깨진 json");
            var loaded = new SettingsStore(_dir).Load();
            Assert.Equal("백업본", loaded.Sets[0].Slots[0].Text);
            Assert.NotEmpty(Directory.GetFiles(_dir, "settings.json.corrupt-*"));
        }

        [Fact]
        public void 둘_다_깨지면_빈_설정으로_시작()
        {
            Directory.CreateDirectory(_dir);
            var store = new SettingsStore(_dir);
            File.WriteAllText(store.FilePath, "xx");
            File.WriteAllText(store.BackupPath, "");
            var loaded = store.Load();
            Assert.False(store.WasFirstRun);
            Assert.Equal("", loaded.Sets[0].Slots[0].Text);
        }

        [Fact]
        public void 파일이_없으면_첫_실행()
        {
            var store = new SettingsStore(_dir);
            store.Load();
            Assert.True(store.WasFirstRun);
        }

        [Fact]
        public void Ctrl_C_저장은_예전_파일에서도_켜짐이고_끈_값은_유지()
        {
            var old = SettingsStore.Deserialize(Encoding.UTF8.GetBytes("{\"options\":{}}"));
            Assert.True(old.Options.CopySave);
            var s = AppSettings.CreateDefault();
            s.Options.CopySave = false;
            var back = SettingsStore.Deserialize(SettingsStore.Serialize(s));
            Assert.False(back.Options.CopySave);
        }
    }
}
