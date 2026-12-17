using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using BokbutRing.Clipboard;
using BokbutRing.Input;
using BokbutRing.Settings;
using BokbutRing.UI;
using static BokbutRing.Native.NativeMethods;

namespace BokbutRing
{
    /// <summary>
    /// 후크·상태 기계·메뉴·붙여넣기·설정을 잇는다. 모두 UI 스레드에서 돈다.
    /// </summary>
    public sealed class AppController : IDisposable
    {
        private const int VK_CONTROL = 0x11, VK_SHIFT = 0x10, VK_MENU = 0x12, VK_LWIN = 0x5B, VK_RWIN = 0x5C;
        private const double CloseAfterSelectMs = 90, CloseCancelMs = 80;
        private const int SavedShowMs = 550;          // 저장 뒤 "저장됨"을 보여 주는 시간
        private const int CopyWaitMs = 500;           // Ctrl+C 뒤 클립보드가 바뀌기를 기다리는 최대 시간
        // 관리자 권한 안내를 하지 않을 시스템 프로그램
        private static readonly HashSet<string> ElevatedNoticeSkip = new HashSet<string> { "consent.exe", "logonui.exe", "lockapp.exe", "searchhost.exe", "startmenuexperiencehost.exe", "shellexperiencehost.exe" };

        private readonly Dispatcher _dispatcher;
        private readonly InputMachine _machine = new InputMachine();
        private readonly KeyboardHook _keyboard;
        private readonly MouseHook _mouse;
        private readonly ForegroundWatcher _foreground;
        private readonly PasteEngine _paste;
        private readonly DispatcherTimer _holdTimer;
        private readonly DispatcherTimer _saveTimer;
        private readonly DispatcherTimer _hookRefreshTimer;
        private const int HookRefreshSeconds = 30;
        private readonly Dictionary<uint, string> _procNames = new Dictionary<uint, string>();
        private readonly uint _ownPid = (uint)Process.GetCurrentProcess().Id;
        // 메뉴를 연 순간의 앞 창(최상위). 이 창이 다시 앞 창 신호를 보내도 메뉴를 닫지 않는다.
        private IntPtr _menuTarget;
        private uint _menuTargetPid;
        private bool _previewMode;
        private string _saveText;          // 저장 메뉴에서 저장할 글자
        private int _warnSlot = -1;        // "덮어쓰기?" 표시 중인 칸
        private bool _saveDone;            // 저장을 마치고 닫히기를 기다리는 중
        private readonly HashSet<string> _elevatedNoticed = new HashSet<string>();
        private readonly bool _selfElevated = IsProcessElevated((uint)Process.GetCurrentProcess().Id) == true;
        private int _openToken;

        public SettingsStore Store { get; }
        public AppSettings Settings { get; }
        public RadialMenuWindow Menu { get; }
        public bool Paused { get; private set; }
        public bool RecordingHotkey { get; set; }
        public string LastExternalProcess { get; private set; }

        public event Action SettingsChanged;
        public event Action PausedChanged;
        public event Action ThemeChanged;
        /// <summary>메뉴에서 칸이 저장됨(묶음, 칸).</summary>
        public event Action<int, int> SlotSaved;
        /// <summary>관리자 권한 창이 앞에 옴(프로그램 이름). 프로그램마다 한 번.</summary>
        public event Action<string> ElevatedWindowNotice;

        public AppController(Dispatcher dispatcher, SettingsStore store, AppSettings settings)
        {
            _dispatcher = dispatcher;
            Store = store;
            Settings = settings;
            _paste = new PasteEngine(dispatcher, () => Settings.Options.RestoreDelayMs);

            Menu = new RadialMenuWindow();
            Menu.Ring.SliceClicked += i => Execute(new Command(CommandKind.SelectSlot, i));
            Menu.Ring.CenterClicked += () => Execute(new Command(CommandKind.PasteRaw));
            Menu.Tabs.TabClicked += i => SwitchTo(i, true);
            Menu.Prepare();

            _holdTimer = new DispatcherTimer(DispatcherPriority.Send, dispatcher);
            _holdTimer.Tick += (s, e) =>
            {
                _holdTimer.Stop();
                Run(_machine.HoldElapsed());
            };
            _saveTimer = new DispatcherTimer(DispatcherPriority.Background, dispatcher) { Interval = TimeSpan.FromMilliseconds(400) };
            _saveTimer.Tick += (s, e) => { _saveTimer.Stop(); SaveNow(); };

            _keyboard = new KeyboardHook(OnKey);
            _mouse = new MouseHook((x, y) => _dispatcher.BeginInvoke(new Action(() => OnMouseDown(x, y))));
            _foreground = new ForegroundWatcher(OnForegroundChanged);

            ApplyOptions();
            // 화면 캡처 등 시험용: BOKBUTRING_NO_HOOK=1이면 키보드를 가로채지 않는다.
            if (Environment.GetEnvironmentVariable("BOKBUTRING_NO_HOOK") != "1") _keyboard.Install();
            // Windows가 응답이 늦은 후크를 몰래 떼어 내도 30초 안에 되살린다(입력을 처리하는 중에는 건드리지 않음).
            _hookRefreshTimer = new DispatcherTimer(DispatcherPriority.Background, dispatcher) { Interval = TimeSpan.FromSeconds(HookRefreshSeconds) };
            _hookRefreshTimer.Tick += (s, e) =>
            {
                if (!Paused && _keyboard.IsInstalled && _machine.State == InputState.Idle && !_paste.HasRestorePending)
                {
                    _keyboard.Refresh();
                    Log.Trace("hook refreshed installed=" + _keyboard.IsInstalled);
                }
            };
            _hookRefreshTimer.Start();
            CaretLocator.WarmUp();
        }

        // ───────────── 설정 ─────────────

        public void ApplyOptions()
        {
            var o = Settings.Options;
            _machine.UseHotkey = o.Trigger.Mode == "hotkey";
            _machine.CopySaveEnabled = o.CopySave;
            var hk = o.Trigger.Hotkey;
            _machine.Hotkey = hk == null ? null : new Hotkey { Vk = hk.Vk, Ctrl = hk.Ctrl, Shift = hk.Shift, Alt = hk.Alt, Win = hk.Win };
            _holdTimer.Interval = TimeSpan.FromMilliseconds(o.Trigger.HoldMs);
            Menu.Configure(o.MenuDiameter, MotionFactor, o.OpenEffect == "fadeScale");
        }

        /// <summary>Windows "애니메이션 효과"가 꺼져 있으면 모션 0.</summary>
        public double MotionFactor => SystemParameters.ClientAreaAnimation ? Settings.Options.MotionFactor : 0;

        public void NotifySettingsChanged(bool saveNow = false)
        {
            Settings.Normalize();
            ApplyOptions();
            RefreshTheme();
            if (saveNow) SaveNow(); else SaveSoon();
            SettingsChanged?.Invoke();
        }

        public void SaveSoon()
        {
            _saveTimer.Stop();
            _saveTimer.Start();
        }

        public bool SaveNow()
        {
            _saveTimer.Stop();
            try
            {
                Store.Save(Settings);
                return true;
            }
            catch (Exception ex)
            {
                Log.Write("설정 저장 실패: " + ex.GetType().Name + " " + ex.Message);
                return false;
            }
        }

        public void SetPaused(bool paused)
        {
            Paused = paused;
            if (paused)
            {
                _keyboard.Uninstall();
                ForceCloseMenu();
                _holdTimer.Stop();
                _machine.Reset();
            }
            else
            {
                _keyboard.Install();
            }
            PausedChanged?.Invoke();
        }

        public void RefreshTheme()
        {
            if (Theme.Refresh(Application.Current.Resources, Settings.Options.ThemeMode))
                ThemeChanged?.Invoke();
        }

        // ───────────── 키 입력 ─────────────

        private bool OnKey(int vk, bool down)
        {
            KeyResult r;
            if (vk == 0x56 || vk == 0x43) Log.Trace("key " + (vk == 0x56 ? "V " : "C ") + (down ? "down" : "up") + " state=" + _machine.State);
            if (down)
            {
                var mods = new Mods(Pressed(VK_CONTROL), Pressed(VK_SHIFT), Pressed(VK_MENU), Pressed(VK_LWIN) || Pressed(VK_RWIN));
                bool bypass = false;
                if (_machine.State == InputState.Idle && IsTriggerCandidate(vk, mods))
                    bypass = Paused || RecordingHotkey || ForegroundExcluded();
                r = _machine.KeyDown(vk, mods, bypass);
            }
            else
            {
                r = _machine.KeyUp(vk);
            }
            if (r.Commands.Count > 0) Run(r);
            return r.Swallow;
        }

        private bool IsTriggerCandidate(int vk, Mods mods)
        {
            if (_machine.UseHotkey && _machine.Hotkey != null && _machine.Hotkey.Matches(vk, mods)) return true;
            return _machine.IsHoldTrigger(vk, mods);
        }

        private static bool Pressed(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

        private bool ForegroundExcluded()
        {
            var name = ForegroundProcessName(out _);
            return name != null && Settings.Options.ExcludedProcesses.Contains(name);
        }

        private string ForegroundProcessName(out uint pid)
        {
            pid = 0;
            IntPtr fg = GetForegroundWindow();
            if (fg == IntPtr.Zero) return null;
            GetWindowThreadProcessId(fg, out pid);
            if (pid == 0) return null;
            if (_procNames.TryGetValue(pid, out var cached)) return cached;
            var name = GetProcessName(pid);
            if (_procNames.Count > 200) _procNames.Clear();
            _procNames[pid] = name;
            return name;
        }

        private void Run(KeyResult r)
        {
            foreach (var c in r.Commands)
            {
                var cmd = c;
                Log.Trace("cmd " + cmd + " state=" + _machine.State);
                switch (cmd.Kind)
                {
                    case CommandKind.StartHoldTimer:
                        _holdTimer.Stop();
                        _holdTimer.Start();
                        break;
                    case CommandKind.CancelHoldTimer:
                        _holdTimer.Stop();
                        break;
                    default:
                        // 주입·창 표시는 후크 콜백이 끝난 뒤에 한다.
                        _dispatcher.BeginInvoke(new Action(() => Execute(cmd)));
                        break;
                }
            }
        }

        private void Execute(Command cmd)
        {
            try
            {
                switch (cmd.Kind)
                {
                    case CommandKind.ShortPaste:
                        _paste.PasteRaw();
                        break;
                    case CommandKind.ShortCopy:
                        _paste.SendCopy();
                        break;
                    case CommandKind.OpenSaveMenu:
                        _previewMode = false;
                        OpenSaveMenuAsync();
                        break;
                    case CommandKind.OpenMenu:
                        _previewMode = false;
                        OpenMenuAsync();
                        break;
                    case CommandKind.CloseMenu:
                        CloseMenu(CloseCancelMs);
                        break;
                    case CommandKind.SwitchSet:
                        SwitchTo((Settings.ActiveSet + cmd.Arg + Limits.SetCount) % Limits.SetCount, true);
                        break;
                    case CommandKind.SelectSlot:
                        SelectSlot(cmd.Arg);
                        break;
                    case CommandKind.PasteRaw:
                        SelectCenter();
                        break;
                }
            }
            catch (Exception ex)
            {
                Log.Write("명령 처리 오류(" + cmd.Kind + "): " + ex.GetType().Name + " " + ex.Message);
                ForceCloseMenu();
            }
        }

        // ───────────── 메뉴 ─────────────

        private void OpenMenuAsync() => OpenMenuCore(++_openToken);

        /// <summary>Ctrl+C 길게: 복사를 보낸 뒤 클립보드가 바뀌면 그 글자로 저장 메뉴를 연다.</summary>
        private async void OpenSaveMenuAsync()
        {
            int token = ++_openToken;
            uint seq = GetClipboardSequenceNumber();
            _paste.SendCopy();
            int waited = 0;
            while (GetClipboardSequenceNumber() == seq && waited < CopyWaitMs)
            {
                await Task.Delay(25);
                waited += 25;
            }
            if (token != _openToken) return;
            // 선택한 글자가 없어 복사가 안 됐으면 원래 클립보드 글자를 쓴다.
            _saveText = _paste.ReadText();
            // 엑셀 셀 복사처럼 끝에 붙는 줄바꿈은 저장하지 않는다(붙일 때 줄이 하나 더 생기지 않게).
            if (_saveText != null) _saveText = _saveText.TrimEnd('\r', '\n');
            Log.Trace("save menu text " + (_saveText == null ? "none" : _saveText.Length + " chars") + " copied=" + (GetClipboardSequenceNumber() != seq));
            OpenMenuCore(token);
        }

        private bool SaveMode => _machine.Menu == MenuKind.Save && !_previewMode;

        private async void OpenMenuCore(int token)
        {
            _menuTarget = GetAncestor(GetForegroundWindow(), GA_ROOT);
            GetWindowThreadProcessId(_menuTarget, out _menuTargetPid);
            _warnSlot = -1;
            _saveDone = false;
            RefreshTheme();
            var o = Settings.Options;
            CaretLocator.CaretInfo anchor;
            if (o.MenuAnchor == "mouse")
            {
                anchor = CaretLocator.Mouse();
            }
            else
            {
                var gui = CaretLocator.FromGuiThread();
                if (gui.HasValue) anchor = gui.Value;
                else
                {
                    var task = CaretLocator.FromAutomationAsync();
                    var done = await Task.WhenAny(task, Task.Delay(80));
                    anchor = done == task && task.Result.HasValue ? task.Result.Value : CaretLocator.Mouse();
                }
            }
            // 기다리는 동안 메뉴가 취소됐으면 열지 않는다.
            if (token != _openToken || _machine.State != InputState.MenuOpen)
            {
                Log.Trace("open cancelled token=" + token + "/" + _openToken + " state=" + _machine.State);
                return;
            }
            Log.Trace("open at " + anchor.X + "," + anchor.Y + " h=" + anchor.Height);
            ShowMenuAt(anchor);
            Log.Trace("opened visible=" + Menu.IsVisible);
        }

        private void ShowMenuAt(CaretLocator.CaretInfo anchor)
        {
            UpdateMenuContent();
            Menu.Tabs.SetActive(Settings.ActiveSet, false);
            Menu.OpenAt(anchor.X, anchor.Y, anchor.Height, Settings.Options.MenuPlacement);
            _mouse.Install();
        }

        /// <summary>설정 창의 "메뉴 열어 보기": 붙여넣지 않고 모양만 확인.</summary>
        public void OpenPreview()
        {
            ForceCloseMenu();
            _previewMode = true;
            RefreshTheme();
            _machine.MenuOpenedExternally();
            ShowMenuAt(CaretLocator.Mouse());
        }

        private void UpdateMenuContent()
        {
            var set = Settings.Sets[Settings.ActiveSet];
            _warnSlot = -1;
            if (SaveMode)
            {
                // 저장 모드: 모든 칸을 고를 수 있고, 들어 있는 문구를 작게 보여 준다.
                var texts = new string[4];
                for (int i = 0; i < 4; i++) texts[i] = string.IsNullOrEmpty(set.Slots[i].Text) ? "빈칸" : set.Slots[i].Text;
                Menu.Ring.ShowSnippets = true;
                Menu.Ring.SetSlots(new[] { true, true, true, true }, texts);
                if (string.IsNullOrEmpty(_saveText)) Menu.Ring.SetCenterText("저장", "복사 내용 없음");
                else if (_saveText.Length > Limits.MaxSlotChars) Menu.Ring.SetCenterText("저장 불가", "2만 자까지 저장");
                else Menu.Ring.SetCenterText("저장", CenterPreview(_saveText));
                return;
            }
            var filled = new bool[4];
            for (int i = 0; i < 4; i++) filled[i] = !string.IsNullOrEmpty(set.Slots[i].Text);
            Menu.Ring.ShowSnippets = false;
            Menu.Ring.SetCenterText(null, null);
            Menu.Ring.SetSlots(filled);
            Menu.Ring.SetCenterDim(!PasteEngine.ClipboardHasContent());
        }

        private static string CenterPreview(string s)
        {
            s = s.Replace("\r", " ").Replace("\n", " ").Trim();
            return s.Length <= 9 ? s : s.Substring(0, 8) + "…";
        }

        private void SwitchTo(int index, bool animate)
        {
            if (index == Settings.ActiveSet || _saveDone) return;
            Settings.ActiveSet = index;
            Menu.Tabs.SetActive(index, animate);
            UpdateMenuContent();
            SaveSoon();
        }

        private void SelectSlot(int i)
        {
            if (!Menu.IsOpen && !_previewMode && _machine.State != InputState.MenuOpen) return;
            if (SaveMode) { SaveToSlot(i); return; }
            string text = Settings.Sets[Settings.ActiveSet].Slots[i].Text;
            if (string.IsNullOrEmpty(text))
            {
                Menu.Ring.Shake(i);   // 빈칸: 아무것도 붙이지 않고 메뉴 유지
                return;
            }
            bool preview = _previewMode;
            CloseMenu(CloseAfterSelectMs);
            if (!preview) _paste.PasteText(text);
        }

        /// <summary>저장 메뉴에서 칸을 골랐을 때. 문구가 있는 칸은 한 번 더 골라야 덮어쓴다.</summary>
        private void SaveToSlot(int i)
        {
            if (_saveDone) return;
            if (string.IsNullOrEmpty(_saveText) || _saveText.Length > Limits.MaxSlotChars)
            {
                Menu.Ring.Shake(i);
                return;
            }
            int set = Settings.ActiveSet;
            var slot = Settings.GetSlot(set, i);
            if (!string.IsNullOrEmpty(slot.Text) && slot.Text != _saveText && _warnSlot != i)
            {
                _warnSlot = i;
                Menu.Ring.SetWarn(i, "덮어쓰기");
                Menu.Ring.SetCenterText("덮어쓰기?", "다시 누르기");
                return;
            }
            slot.Text = _saveText;
            bool ok = SaveNow();
            _saveDone = true;
            _warnSlot = -1;
            var texts = new string[4];
            for (int k = 0; k < 4; k++) texts[k] = string.IsNullOrEmpty(Settings.Sets[set].Slots[k].Text) ? "빈칸" : Settings.Sets[set].Slots[k].Text;
            Menu.Ring.SetSlots(new[] { true, true, true, true }, texts);
            Menu.Ring.SetCenterText(ok ? "저장됨" : "저장 실패", (set + 1) + "묶음 · " + (i + 1) + "번", ok);
            Log.Trace("saved to set " + set + " slot " + i);
            SlotSaved?.Invoke(set, i);
            int token = _openToken;
            var t = new DispatcherTimer(DispatcherPriority.Normal, _dispatcher) { Interval = TimeSpan.FromMilliseconds(SavedShowMs) };
            t.Tick += (s, e) => { t.Stop(); if (token == _openToken) CloseMenu(CloseCancelMs); };
            t.Start();
        }

        private void SelectCenter()
        {
            if (SaveMode) return; // 저장 메뉴의 가운데는 안내만 한다
            if (!PasteEngine.ClipboardHasContent())
            {
                Menu.Ring.Shake(RingControl.CenterIndex);
                return;
            }
            bool preview = _previewMode;
            CloseMenu(CloseAfterSelectMs);
            if (!preview) _paste.PasteRaw();
        }

        private void CloseMenu(double fadeMs)
        {
            _openToken++;
            _mouse.Uninstall();
            Menu.CloseMenu(fadeMs);
            _machine.MenuClosed();
            _previewMode = false;
        }

        private void ForceCloseMenu()
        {
            _openToken++;
            _mouse.Uninstall();
            Menu.CloseMenu(0);
            _machine.MenuClosed();
            _previewMode = false;
        }

        private void OnMouseDown(int x, int y)
        {
            if (!Menu.IsOpen) return;
            if (!Menu.ContainsScreenPoint(x, y)) { Log.Trace("outside click"); CloseMenu(CloseCancelMs); }
        }

        private void OnForegroundChanged(IntPtr hwnd)
        {
            uint pid = 0;
            if (hwnd != IntPtr.Zero)
            {
                GetWindowThreadProcessId(hwnd, out pid);
                if (pid != 0 && pid != _ownPid)
                {
                    var name = GetProcessName(pid);
                    if (name != null)
                    {
                        LastExternalProcess = name;
                        CheckElevated(pid, name);
                    }
                }
            }
            if (!Menu.IsOpen || _previewMode) return;
            // 메뉴를 연 프로그램이 다시 앞 창 신호를 보내거나(메모장 등) 복붙링 자신의 창이면 무시한다.
            if (hwnd == IntPtr.Zero || pid == _ownPid || pid == _menuTargetPid || GetAncestor(hwnd, GA_ROOT) == _menuTarget)
            {
                Log.Trace("foreground event ignored");
                return;
            }
            Log.Trace("foreground changed");
            CloseMenu(CloseCancelMs);
        }

        /// <summary>
        /// 관리자 권한 창에는 Windows 보안 때문에 키보드 후크가 닿지 않아 메뉴가 열리지 않는다.
        /// 고장으로 오해하지 않게 프로그램마다 한 번 알린다.
        /// </summary>
        private void CheckElevated(uint pid, string name)
        {
            if (_selfElevated || Paused || _elevatedNoticed.Contains(name) || ElevatedNoticeSkip.Contains(name)) return;
            if (IsProcessElevated(pid) != true) return;
            _elevatedNoticed.Add(name);
            Log.Trace("elevated window: " + name);
            ElevatedWindowNotice?.Invoke(GetProcessDisplayName(pid) ?? name);
        }

        public void Dispose()
        {
            _hookRefreshTimer.Stop();
            _keyboard.Dispose();
            _mouse.Dispose();
            _foreground.Dispose();
            _paste.Dispose();
            SaveNow();
        }
    }
}
