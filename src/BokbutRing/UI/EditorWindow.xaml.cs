using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using BokbutRing.Settings;
using static BokbutRing.Native.NativeMethods;

namespace BokbutRing.UI
{
    /// <summary>
    /// 편집 창: 왼쪽 원에서 칸을 고르고 오른쪽에서 문구를 등록한다(PLAN.md 3.2).
    /// </summary>
    public partial class EditorWindow : Window
    {
        private readonly AppController _controller;
        private readonly SetTabs _tabs = new SetTabs();
        private readonly RingControl _ring = new RingControl { EditorMode = true };
        private readonly DispatcherTimer _undoTimer;
        private int _set;
        private int _slot;          // 0~3, 4 = 가운데
        private bool _dirty;
        private bool _loading;
        private string _undoText;
        private int _undoSet = -1, _undoSlot = -1;

        public event Action SettingsRequested;

        public EditorWindow(AppController controller)
        {
            _controller = controller;
            InitializeComponent();
            WindowChrome.Attach(this);

            _tabs.SetSize(176, 36);
            _ring.Diameter = 240;
            _ring.FloatingShadow = false;
            _tabs.FloatingShadow = false;
            TabsHost.Content = _tabs;
            RingHost.Content = _ring;
            _tabs.TabClicked += i => Select(i, _slot == RingControl.CenterIndex ? 0 : _slot);
            _ring.SliceClicked += i => Select(_set, i);
            _ring.CenterClicked += () => Select(_set, RingControl.CenterIndex);

            _undoTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            _undoTimer.Tick += (s, e) => HideUndo();

            InputBindings.Add(new KeyBinding(new RelayCommand(() => SaveCurrent()), Key.S, ModifierKeys.Control));
            SourceInitialized += (s, e) =>
            {
                // 최대화 버튼은 뺀다(크기 조절은 허용).
                var h = new WindowInteropHelper(this).Handle;
                SetWindowLong(h, GWL_STYLE, GetWindowLong(h, GWL_STYLE) & ~WS_MAXIMIZEBOX);
            };
            _controller.SettingsChanged += OnSettingsChanged;
            _controller.SlotSaved += OnSlotSaved;
            Closed += (s, e) => { _controller.SettingsChanged -= OnSettingsChanged; _controller.SlotSaved -= OnSlotSaved; };

            _set = 0;
            _slot = 0;
            Load();
            Repaint();
        }

        private void OnSettingsChanged()
        {
            RefreshRing();
        }

        /// <summary>Ctrl+C 저장 메뉴 등 편집 창 밖에서 칸이 저장됐을 때. 고치던 내용이 없으면 화면도 바꾼다.</summary>
        private void OnSlotSaved(int set, int slot)
        {
            if (set == _set && slot == _slot && !_dirty) Load();
            else RefreshRing();
        }

        public void Repaint()
        {
            _tabs.MotionFactor = _controller.MotionFactor;
            _ring.MotionFactor = _controller.MotionFactor;
            _tabs.Repaint();
            _ring.Repaint();
        }

        private void Select(int set, int slot)
        {
            if (set == _set && slot == _slot) return;
            if (!ConfirmLeave()) return;
            bool setChanged = set != _set;
            _set = set;
            _slot = slot;
            _tabs.SetActive(set, setChanged);
            Load();
        }

        private void Load()
        {
            _loading = true;
            _tabs.SetActive(_set, false);
            _ring.SelectedIndex = _slot;
            bool center = _slot == RingControl.CenterIndex;
            SlotText.Visibility = center ? Visibility.Collapsed : Visibility.Visible;
            CenterInfo.Visibility = center ? Visibility.Visible : Visibility.Collapsed;
            ClearButton.Visibility = center ? Visibility.Collapsed : Visibility.Visible;
            SaveButton.Visibility = center ? Visibility.Collapsed : Visibility.Visible;
            if (center)
            {
                TitleText.Text = "가운데 · 방금 복사한 내용";
                StatusText.Text = "";
            }
            else
            {
                TitleText.Text = (_set + 1) + "묶음 · " + (_slot + 1) + "번";
                SlotText.Text = _controller.Settings.GetSlot(_set, _slot).Text;
                SlotText.CaretIndex = SlotText.Text.Length;
                SlotText.Focus();
            }
            _dirty = false;
            _loading = false;
            UpdateStatus(null);
            RefreshRing();
        }

        private void RefreshRing()
        {
            var filled = new bool[4];
            var snippets = new string[4];
            for (int i = 0; i < 4; i++)
            {
                snippets[i] = _controller.Settings.GetSlot(_set, i).Text;
                filled[i] = !string.IsNullOrEmpty(snippets[i]);
            }
            _ring.SetSlots(filled, snippets);
        }

        private void UpdateStatus(string state)
        {
            if (_slot == RingControl.CenterIndex) { StatusText.Text = ""; return; }
            string count = "글자 " + SlotText.Text.Length.ToString("N0");
            if (state == null) state = _dirty ? "저장 안 됨" : (SlotText.Text.Length == 0 ? "비어 있음" : "저장됨");
            StatusText.Text = count + " · " + state;
        }

        private void SlotText_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            if (_loading) return;
            _dirty = true;
            UpdateStatus(null);
        }

        private bool SaveCurrent()
        {
            if (_slot == RingControl.CenterIndex) return true;
            string text = SlotText.Text ?? "";
            if (text.Length > Limits.MaxSlotChars)
            {
                MessageBox.Show(this, "한 칸에는 " + Limits.MaxSlotChars.ToString("N0") + "자까지 저장할 수 있습니다.", "복붙링",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
            _controller.Settings.GetSlot(_set, _slot).Text = text;
            bool ok = _controller.SaveNow();
            if (ok) _dirty = false;
            UpdateStatus(ok ? "저장됨" : "저장 실패 - 다시 눌러 주세요");
            RefreshRing();
            return ok;
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e) => SaveCurrent();

        private void ClearButton_Click(object sender, RoutedEventArgs e)
        {
            var slot = _controller.Settings.GetSlot(_set, _slot);
            string before = slot.Text;
            if (string.IsNullOrEmpty(before) && string.IsNullOrEmpty(SlotText.Text)) return;
            _undoText = before;
            _undoSet = _set;
            _undoSlot = _slot;
            _loading = true;
            SlotText.Text = "";
            _loading = false;
            slot.Text = "";
            bool ok = _controller.SaveNow();
            _dirty = !ok;
            UpdateStatus(ok ? "비웠습니다" : "저장 실패");
            RefreshRing();
            if (!string.IsNullOrEmpty(before))
            {
                UndoButton.Visibility = Visibility.Visible;
                _undoTimer.Stop();
                _undoTimer.Start();
            }
        }

        private void UndoButton_Click(object sender, RoutedEventArgs e)
        {
            if (_undoSet < 0) return;
            // HideUndo가 되돌릴 칸 정보를 지우므로 먼저 보관한다.
            int set = _undoSet, slotIndex = _undoSlot;
            string text = _undoText;
            _controller.Settings.GetSlot(set, slotIndex).Text = text;
            _controller.SaveNow();
            HideUndo();
            if (set == _set && slotIndex == _slot)
            {
                _loading = true;
                SlotText.Text = text;
                _loading = false;
                _dirty = false;
                UpdateStatus("되돌렸습니다");
            }
            RefreshRing();
        }

        private void HideUndo()
        {
            _undoTimer.Stop();
            UndoButton.Visibility = Visibility.Collapsed;
            _undoSet = _undoSlot = -1;
            _undoText = null;
        }

        private void SettingsButton_Click(object sender, RoutedEventArgs e) => SettingsRequested?.Invoke();

        /// <summary>저장하지 않은 내용이 있으면 저장/버리기/취소를 묻는다. 계속해도 되면 true.</summary>
        public bool ConfirmLeave()
        {
            if (!_dirty) return true;
            var r = MessageBox.Show(this, "저장하지 않은 내용이 있습니다. 저장할까요?", "복붙링",
                MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (r == MessageBoxResult.Cancel) return false;
            if (r == MessageBoxResult.Yes) return SaveCurrent();
            _dirty = false; // 버리기
            return true;
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (!ConfirmLeave()) e.Cancel = true;
            else _undoTimer.Stop();
            base.OnClosing(e);
        }
    }

    internal sealed class RelayCommand : ICommand
    {
        private readonly Action _run;
        public RelayCommand(Action run) { _run = run; }
        public event EventHandler CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object parameter) => true;
        public void Execute(object parameter) => _run();
    }
}
