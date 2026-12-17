using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using BokbutRing.Settings;

namespace BokbutRing.UI
{
    /// <summary>설정 창(PLAN.md 3.5). 바꾸는 즉시 적용·저장한다.</summary>
    public partial class SettingsWindow : Window
    {
        private readonly AppController _c;
        private readonly SetTabs _previewTabs = new SetTabs();
        private readonly RingControl _previewRing = new RingControl();
        // InitializeComponent 중 슬라이더 값 변경 이벤트가 먼저 오므로 처음엔 로딩 상태로 둔다.
        private bool _loading = true;

        private Options O => _c.Settings.Options;

        public SettingsWindow(AppController controller)
        {
            _c = controller;
            InitializeComponent();
            WindowChrome.Attach(this);
            PreviewTabsHost.Content = _previewTabs;
            PreviewRingHost.Content = _previewRing;
            _previewRing.SetSlots(new[] { true, true, false, true });
            Closed += (s, e) => _c.RecordingHotkey = false;
            LoadValues();
        }

        public void Repaint()
        {
            _previewTabs.Repaint();
            _previewRing.Repaint();
        }

        private void LoadValues()
        {
            _loading = true;
            TriggerHold.IsChecked = O.Trigger.Mode != "hotkey";
            TriggerHotkey.IsChecked = O.Trigger.Mode == "hotkey";
            HotkeyBox.Text = O.Trigger.Hotkey == null ? "단축키를 누르세요" : HotkeyText(O.Trigger.Hotkey);
            HoldSlider.Value = O.Trigger.HoldMs;
            SizeSlider.Value = O.MenuDiameter;
            RestoreSlider.Value = O.RestoreDelayMs;
            Check(new[] { MotionOff, MotionFast, MotionNormal, MotionSlow }, O.MotionSpeed);
            Check(new[] { EffectScale, EffectFade }, O.OpenEffect);
            Check(new[] { AnchorCaret, AnchorMouse }, O.MenuAnchor);
            Check(new[] { PlaceCenter, PlaceBelow }, O.MenuPlacement);
            Check(new[] { ThemeLight, ThemeDark, ThemeSystem }, O.ThemeMode);
            StartupCheck.IsChecked = StartupRegistration.IsEnabled();
            CopySaveCheck.IsChecked = O.CopySave;
            ExcludedList.ItemsSource = null;
            ExcludedList.ItemsSource = O.ExcludedProcesses.ToList();
            UpdateRecentButton();
            _loading = false;
            UpdateLabels();
        }

        private static void Check(RadioButton[] buttons, string value)
        {
            foreach (var b in buttons) b.IsChecked = (string)b.Tag == value;
        }

        private void UpdateLabels()
        {
            HoldValue.Text = (int)HoldSlider.Value + " ms";
            SizeValue.Text = (int)SizeSlider.Value + " px";
            RestoreValue.Text = (int)RestoreSlider.Value + " ms";
            bool hotkey = TriggerHotkey.IsChecked == true;
            HotkeyPanel.Visibility = hotkey ? Visibility.Visible : Visibility.Collapsed;
            // Ctrl+C 길게 누르기 저장도 같은 시간을 쓰므로, 단축키 모드라도 저장 기능이 켜져 있으면 보인다.
            bool copySave = CopySaveCheck.IsChecked == true;
            HoldPanel.Visibility = hotkey && !copySave ? Visibility.Collapsed : Visibility.Visible;
            HoldHint.Text = hotkey
                ? "Ctrl+C를 이 시간보다 짧게 누르면 평소처럼 복사하고, 길게 누르면 저장할 칸을 고르는 메뉴가 열립니다."
                : copySave
                    ? "이 시간보다 짧게 누르면 평소처럼 붙여넣기·복사되고, 길게 누르면 메뉴가 열립니다(Ctrl+V·Ctrl+C 같이 적용). 아래 칸에서 직접 눌러 보세요."
                    : "이 시간보다 짧게 누르면 평소처럼 붙고, 길게 누르면 메뉴가 열립니다. 아래 칸에서 직접 눌러 보세요.";
            double d = SizeSlider.Value;
            _previewRing.Diameter = d;
            _previewTabs.SetSize(Math.Max(120, Math.Round(d * 0.68)), Math.Max(26, Math.Round(d * 0.15)));
        }

        private void UpdateRecentButton()
        {
            var name = _c.LastExternalProcess;
            AddRecentButton.Visibility = string.IsNullOrEmpty(name) ? Visibility.Collapsed : Visibility.Visible;
            AddRecentButton.Content = "최근 사용한 프로그램 추가: " + name;
        }

        private void Changed()
        {
            if (_loading) return;
            _c.NotifySettingsChanged();
            UpdateLabels();
        }

        private void Trigger_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            if (TriggerHotkey.IsChecked == true)
            {
                if (O.Trigger.Hotkey == null || O.Trigger.Hotkey.Vk <= 0)
                {
                    // 단축키를 정하기 전까지는 Ctrl+V 길게 누르기를 유지한다.
                    UpdateLabels();
                    HotkeyBox.Focus();
                    return;
                }
                O.Trigger.Mode = "hotkey";
            }
            else
            {
                O.Trigger.Mode = "holdCtrlV";
            }
            Changed();
        }

        private void HotkeyBox_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            _c.RecordingHotkey = true;
            HotkeyHint.Text = "쓰고 싶은 단축키를 누르세요(Esc: 취소).";
        }

        private void HotkeyBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            _c.RecordingHotkey = false;
            HotkeyHint.Text = "칸을 누르고 쓰고 싶은 단축키를 누르세요. 이 모드에서는 Ctrl+V를 전혀 건드리지 않습니다.";
        }

        private void HotkeyBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            e.Handled = true;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Escape) { Keyboard.ClearFocus(); return; }
            if (key == Key.LeftCtrl || key == Key.RightCtrl || key == Key.LeftShift || key == Key.RightShift ||
                key == Key.LeftAlt || key == Key.RightAlt || key == Key.LWin || key == Key.RWin || key == Key.ImeProcessed)
                return;
            var mods = Keyboard.Modifiers;
            bool win = Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin);
            bool fKey = key >= Key.F1 && key <= Key.F24;
            if (mods == ModifierKeys.None && !win && !fKey)
            {
                HotkeyHint.Text = "Ctrl·Alt·Shift·Win 중 하나와 함께 누르세요(F1~F24는 단독 가능).";
                return;
            }
            var hk = new HotkeyData
            {
                Vk = KeyInterop.VirtualKeyFromKey(key),
                Ctrl = (mods & ModifierKeys.Control) != 0,
                Shift = (mods & ModifierKeys.Shift) != 0,
                Alt = (mods & ModifierKeys.Alt) != 0,
                Win = win,
            };
            string conflict = Conflict(hk);
            if (conflict != null && hk.Ctrl && !hk.Shift && !hk.Alt && !hk.Win && hk.Vk == 0x56)
            {
                HotkeyHint.Text = "Ctrl+V는 '길게 누르기' 모드를 쓰세요.";
                return;
            }
            O.Trigger.Hotkey = hk;
            O.Trigger.Mode = "hotkey";
            HotkeyBox.Text = HotkeyText(hk);
            HotkeyHint.Text = conflict == null ? "저장했습니다." : "저장했습니다. 주의: " + conflict + "와 겹칩니다.";
            _c.NotifySettingsChanged();
            UpdateLabels();
        }

        private static string Conflict(HotkeyData h)
        {
            bool onlyCtrl = h.Ctrl && !h.Shift && !h.Alt && !h.Win;
            if (onlyCtrl)
            {
                switch (h.Vk)
                {
                    case 0x43: return "복사(Ctrl+C)";
                    case 0x58: return "잘라내기(Ctrl+X)";
                    case 0x56: return "붙여넣기(Ctrl+V)";
                    case 0x5A: return "실행 취소(Ctrl+Z)";
                    case 0x41: return "모두 선택(Ctrl+A)";
                    case 0x53: return "저장(Ctrl+S)";
                }
            }
            if (h.Win && h.Vk == 0x56 && !h.Ctrl && !h.Alt) return "Windows 클립보드 기록(Win+V)";
            if (h.Ctrl && h.Shift && !h.Alt && !h.Win && h.Vk == 0x56) return "서식 없이 붙여넣기(Ctrl+Shift+V)";
            if (h.Alt && !h.Ctrl && h.Vk == 0x73) return "창 닫기(Alt+F4)";
            return null;
        }

        public static string HotkeyText(HotkeyData h)
        {
            var parts = new System.Collections.Generic.List<string>();
            if (h.Ctrl) parts.Add("Ctrl");
            if (h.Alt) parts.Add("Alt");
            if (h.Shift) parts.Add("Shift");
            if (h.Win) parts.Add("Win");
            var key = KeyInterop.KeyFromVirtualKey(h.Vk);
            string name = key.ToString();
            if (key >= Key.D0 && key <= Key.D9) name = name.Substring(1);
            parts.Add(name);
            return string.Join("+", parts);
        }

        private void HoldSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_loading || HoldValue == null) return;
            O.Trigger.HoldMs = (int)HoldSlider.Value;
            Changed();
        }

        private void SizeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_loading || SizeValue == null) return;
            O.MenuDiameter = (int)SizeSlider.Value;
            Changed();
        }

        private void RestoreSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_loading || RestoreValue == null) return;
            O.RestoreDelayMs = (int)RestoreSlider.Value;
            Changed();
        }

        private void Motion_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            O.MotionSpeed = (string)((RadioButton)sender).Tag;
            Changed();
        }

        private void Effect_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            O.OpenEffect = (string)((RadioButton)sender).Tag;
            Changed();
        }

        private void Anchor_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            O.MenuAnchor = (string)((RadioButton)sender).Tag;
            Changed();
        }

        private void Theme_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            O.ThemeMode = (string)((RadioButton)sender).Tag;
            Changed();
        }

        private void Place_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            O.MenuPlacement = (string)((RadioButton)sender).Tag;
            Changed();
        }

        private void AddExcludedName(string name)
        {
            name = (name ?? "").Trim().ToLowerInvariant();
            if (name.Length == 0) return;
            if (!name.EndsWith(".exe")) name += ".exe";
            if (!O.ExcludedProcesses.Contains(name)) O.ExcludedProcesses.Add(name);
            ExcludedList.ItemsSource = O.ExcludedProcesses.ToList();
            Changed();
        }

        private void AddExcluded_Click(object sender, RoutedEventArgs e)
        {
            AddExcludedName(ExcludedInput.Text);
            ExcludedInput.Text = "";
        }

        private void ExcludedInput_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            AddExcluded_Click(sender, e);
        }

        private void AddRecent_Click(object sender, RoutedEventArgs e) => AddExcludedName(_c.LastExternalProcess);

        private void RemoveExcluded_Click(object sender, RoutedEventArgs e)
        {
            if (ExcludedList.SelectedItem is string name)
            {
                O.ExcludedProcesses.Remove(name);
                ExcludedList.ItemsSource = O.ExcludedProcesses.ToList();
                Changed();
            }
        }

        private void CopySave_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            O.CopySave = CopySaveCheck.IsChecked == true;
            Changed();
        }

        private void Startup_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            bool on = StartupCheck.IsChecked == true;
            if (StartupRegistration.Set(on))
            {
                O.StartWithWindows = on;
                Changed();
            }
            else
            {
                _loading = true;
                StartupCheck.IsChecked = !on;
                _loading = false;
                MessageBox.Show(this, "시작 프로그램 등록을 바꾸지 못했습니다.", "복붙링", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void ResetDefaults_Click(object sender, RoutedEventArgs e)
        {
            var r = MessageBox.Show(this, "설정을 기본값으로 되돌릴까요? 등록한 문구는 그대로 둡니다.", "복붙링",
                MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (r != MessageBoxResult.Yes) return;
            bool startup = O.StartWithWindows;
            _c.Settings.Options = new Options { StartWithWindows = startup };
            _c.NotifySettingsChanged(true);
            LoadValues();
        }

        private void Preview_Click(object sender, RoutedEventArgs e) => _c.OpenPreview();

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            UpdateRecentButton();
        }
    }
}
