using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using static BokbutRing.Native.NativeMethods;

namespace BokbutRing.UI
{
    /// <summary>
    /// Ctrl+V를 길게 누르면 뜨는 원형 메뉴. 포커스를 빼앗지 않는 투명 창이며, 한 번 만들어 재사용한다.
    /// </summary>
    public sealed class RadialMenuWindow : Window
    {
        private const double ShadowPad = 32;   // 그림자 여백
        private const double Gap = 12;      // 탭과 고리 사이

        private readonly StackPanel _body = new StackPanel();
        private readonly ScaleTransform _scale = new ScaleTransform(1, 1);
        private double _d = 200, _tabsW, _tabsH;
        private double _motion = 1.0;
        private bool _scaleOpen = true;
        private bool _closing;
        private IntPtr _hwnd;

        public RingControl Ring { get; } = new RingControl();
        public SetTabs Tabs { get; } = new SetTabs();
        public bool IsOpen { get; private set; }

        public RadialMenuWindow()
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            Focusable = false;
            SizeToContent = SizeToContent.Manual;
            Title = "복붙링 메뉴";

            _body.Margin = new Thickness(ShadowPad);
            _body.HorizontalAlignment = HorizontalAlignment.Center;
            _body.VerticalAlignment = VerticalAlignment.Top;
            _body.RenderTransform = _scale;
            Tabs.HorizontalAlignment = HorizontalAlignment.Center;
            Ring.HorizontalAlignment = HorizontalAlignment.Center;
            Ring.Margin = new Thickness(0, Gap, 0, 0);
            _body.Children.Add(Tabs);
            _body.Children.Add(Ring);
            Content = _body;

            SourceInitialized += (s, e) =>
            {
                _hwnd = new WindowInteropHelper(this).Handle;
                int ex = GetWindowLong(_hwnd, GWL_EXSTYLE);
                SetWindowLong(_hwnd, GWL_EXSTYLE, ex | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TOPMOST);
                HwndSource.FromHwnd(_hwnd).AddHook(WndProc);
            };
            Configure(200, 1.0, true);
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_MOUSEACTIVATE)
            {
                handled = true;
                return new IntPtr(MA_NOACTIVATE);
            }
            return IntPtr.Zero;
        }

        /// <summary>개발용 렌더링: 내용물을 창에서 떼어 낸다.</summary>
        public FrameworkElement DetachBody()
        {
            Content = null;
            _body.Opacity = 1;
            _body.Width = Width - ShadowPad * 2 + ShadowPad * 2;
            _body.Height = Height;
            _body.Margin = new Thickness(0);
            var holder = new Grid { Width = Width, Height = Height };
            _body.Margin = new Thickness(ShadowPad);
            _body.Width = double.NaN; _body.Height = double.NaN;
            holder.Children.Add(_body);
            return holder;
        }

        /// <summary>미리 창 핸들을 만들어 첫 표시를 빠르게 한다.</summary>
        public void Prepare()
        {
            new WindowInteropHelper(this).EnsureHandle();
        }

        public void Configure(double diameter, double motionFactor, bool scaleOpen)
        {
            _d = diameter;
            _motion = motionFactor;
            _scaleOpen = scaleOpen;
            _tabsW = Math.Max(120, Math.Round(diameter * 0.68));
            _tabsH = Math.Max(26, Math.Round(diameter * 0.15));
            Tabs.SetSize(_tabsW, _tabsH);
            Tabs.MotionFactor = motionFactor;
            Ring.Diameter = diameter;
            Ring.MotionFactor = motionFactor;
            Width = diameter + ShadowPad * 2;
            Height = _tabsH + Gap + diameter + ShadowPad * 2;
            _scale.CenterX = diameter / 2;
            _scale.CenterY = _tabsH + Gap + diameter / 2;
        }

        public void Repaint()
        {
            Tabs.Repaint();
            Ring.Repaint();
        }

        /// <summary>
        /// 기준점(화면 픽셀)에 맞춰 연다. placement: center = 고리 중심이 기준점, below = 탭 윗변이 기준점 바로 아래.
        /// </summary>
        public void OpenAt(int ax, int ay, int caretHeight, string placement)
        {
            _closing = false;
            Ring.ResetHover();
            Repaint();

            var pt = new POINT { X = ax, Y = ay };
            IntPtr mon = MonitorFromPoint(pt, MONITOR_DEFAULTTONEAREST);
            double scale = 1.0;
            try
            {
                if (GetDpiForMonitor(mon, 0, out uint dpiX, out _) == 0 && dpiX > 0) scale = dpiX / 96.0;
            }
            catch { }
            var mi = new MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(MONITORINFO)) };
            GetMonitorInfo(mon, ref mi);
            var work = mi.rcWork;

            double wPx = Width * scale, hPx = Height * scale, m = ShadowPad * scale;
            double ringCenterY = (ShadowPad + _tabsH + Gap + _d / 2) * scale;
            double x = ax - wPx / 2;
            double y;
            if (placement == "below")
            {
                double halfCaret = caretHeight / 2.0;
                y = ay + halfCaret + 6 * scale - m;
                if (y + hPx - m > work.Bottom)
                    y = ay - halfCaret - 6 * scale - (hPx - m); // 화면 아래 끝이면 위로
            }
            else
            {
                y = ay - ringCenterY;
            }
            // 보이는 부분(그림자 여백 제외)이 작업 영역 안에 들어오게 밀어 넣는다.
            x = Math.Max(work.Left - m, Math.Min(x, work.Right - wPx + m));
            y = Math.Max(work.Top - m, Math.Min(y, work.Bottom - hPx + m));

            _body.BeginAnimation(OpacityProperty, null);
            _body.Opacity = 0;
            if (!IsVisible) Show();
            SetWindowPos(_hwnd, IntPtr.Zero, (int)Math.Round(x), (int)Math.Round(y), (int)Math.Round(wPx), (int)Math.Round(hPx), SWP_NOZORDER | SWP_NOACTIVATE);
            IsOpen = true;

            var dur = TimeSpan.FromMilliseconds(120 * _motion);
            if (_motion <= 0)
            {
                _body.Opacity = 1;
                _scale.ScaleX = _scale.ScaleY = 1;
                return;
            }
            var ease = new QuarticEase { EasingMode = EasingMode.EaseOut };
            _body.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, dur) { EasingFunction = ease });
            if (_scaleOpen)
            {
                var sa = new DoubleAnimation(0.92, 1, dur) { EasingFunction = ease };
                _scale.BeginAnimation(ScaleTransform.ScaleXProperty, sa);
                _scale.BeginAnimation(ScaleTransform.ScaleYProperty, sa);
            }
            else
            {
                _scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                _scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                _scale.ScaleX = _scale.ScaleY = 1;
            }
        }

        /// <summary>닫기. fadeMs가 0이면 즉시 숨긴다.</summary>
        public void CloseMenu(double fadeMs)
        {
            if (!IsOpen) return;
            IsOpen = false;
            double ms = fadeMs * _motion;
            if (ms <= 0)
            {
                _body.BeginAnimation(OpacityProperty, null);
                Hide();
                return;
            }
            _closing = true;
            var a = new DoubleAnimation(_body.Opacity, 0, TimeSpan.FromMilliseconds(ms));
            a.Completed += (s, e) => { if (_closing && !IsOpen) Hide(); _closing = false; };
            _body.BeginAnimation(OpacityProperty, a);
        }

        public bool ContainsScreenPoint(int x, int y)
        {
            if (_hwnd == IntPtr.Zero || !IsOpen) return false;
            try
            {
                // 투명한 모서리는 바깥으로 본다: 고리 원 또는 탭 사각형 안일 때만 안쪽.
                var rp = Ring.PointFromScreen(new Point(x, y));
                double c = _d / 2, dx = rp.X - c, dy = rp.Y - c;
                if (dx * dx + dy * dy <= c * c) return true;
                var tp = Tabs.PointFromScreen(new Point(x, y));
                return tp.X >= 0 && tp.X <= Tabs.ActualWidth && tp.Y >= 0 && tp.Y <= Tabs.ActualHeight;
            }
            catch
            {
                GetWindowRect(_hwnd, out var r);
                return x >= r.Left && x < r.Right && y >= r.Top && y < r.Bottom;
            }
        }
    }
}
