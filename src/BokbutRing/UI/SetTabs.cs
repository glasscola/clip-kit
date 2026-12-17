using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace BokbutRing.UI
{
    /// <summary>위쪽 1~4 묶음 탭(작은 세그먼트 컨트롤). 선택 표시가 옆 탭으로 미끄러진다.</summary>
    public sealed class SetTabs : Border
    {
        private const double Pad = 3;
        private readonly Canvas _canvas = new Canvas();
        private readonly Border _pill = new Border();
        private readonly TranslateTransform _pillMove = new TranslateTransform();
        private readonly TextBlock[] _labels = new TextBlock[4];
        private readonly Border[] _hits = new Border[4];
        private readonly DropShadowEffect _shadow = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Direction = 270, Opacity = 0.12 };
        private readonly DropShadowEffect _pillShadow = new DropShadowEffect { BlurRadius = 6, ShadowDepth = 1, Direction = 270, Opacity = 0.25 };
        private int _active;
        private int _hover = -1;
        private double _w = 136, _h = 30;

        public event Action<int> TabClicked;
        public double MotionFactor { get; set; } = 1.0;
        public bool FloatingShadow { get; set; } = true;

        // 접근성·자동 시험에서 이 그림 요소를 찾을 수 있게 한다.
        protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

        public SetTabs()
        {
            AutomationProperties.SetAutomationId(this, "SetTabs");
            AutomationProperties.SetName(this, "묶음 1~4");
            Child = _canvas;
            Effect = _shadow;
            _pill.RenderTransform = _pillMove;
            _pill.Effect = _pillShadow;
            _canvas.Children.Add(_pill);
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                _labels[i] = new TextBlock
                {
                    Text = (i + 1).ToString(),
                    FontFamily = Theme.NumberFont,
                    FontWeight = FontWeights.Normal,
                    TextAlignment = TextAlignment.Center,
                    IsHitTestVisible = false,
                };
                _hits[i] = new Border { Background = Brushes.Transparent, Cursor = Cursors.Hand };
                _hits[i].MouseLeftButtonUp += (s, e) => { e.Handled = true; TabClicked?.Invoke(idx); };
                _hits[i].MouseEnter += (s, e) => { _hover = idx; Repaint(); };
                _hits[i].MouseLeave += (s, e) => { if (_hover == idx) { _hover = -1; Repaint(); } };
                _canvas.Children.Add(_labels[i]);
                _canvas.Children.Add(_hits[i]);
            }
            SetSize(136, 30);
        }

        public void SetSize(double w, double h)
        {
            _w = w; _h = h;
            Width = w; Height = h;
            CornerRadius = new CornerRadius(h / 2);
            BorderThickness = new Thickness(0);
            Padding = new Thickness(Pad);
            double inner = h - Pad * 2;
            double tabW = (w - Pad * 2) / 4;
            _pill.Width = tabW; _pill.Height = inner;
            _pill.CornerRadius = new CornerRadius(inner / 2);
            for (int i = 0; i < 4; i++)
            {
                _labels[i].FontSize = Math.Round(h * 0.44);
                _labels[i].Width = tabW;
                Canvas.SetLeft(_labels[i], tabW * i);
                Canvas.SetTop(_labels[i], (inner - _labels[i].FontSize * 1.33) / 2);
                _hits[i].Width = tabW; _hits[i].Height = inner;
                Canvas.SetLeft(_hits[i], tabW * i);
            }
            _pillMove.BeginAnimation(TranslateTransform.XProperty, null);
            _pillMove.X = tabW * _active;
            Repaint();
        }

        public int Active
        {
            get => _active;
            set => SetActive(value, false);
        }

        public void SetActive(int index, bool animate)
        {
            _active = Math.Max(0, Math.Min(3, index));
            double tabW = (_w - Pad * 2) / 4;
            double to = tabW * _active;
            if (animate && MotionFactor > 0)
            {
                var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(140 * MotionFactor))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                _pillMove.BeginAnimation(TranslateTransform.XProperty, a);
            }
            else
            {
                _pillMove.BeginAnimation(TranslateTransform.XProperty, null);
                _pillMove.X = to;
            }
            Repaint();
        }

        public void Repaint()
        {
            var p = Theme.Current;
            var bg = new LinearGradientBrush(p.SurfaceTop, p.SurfaceBottom, 90);
            bg.Freeze();
            Background = bg;
            _shadow.Color = p.Shadow;
            _shadow.Opacity = FloatingShadow ? (p.IsDark ? 0.45 : 0.13) : (p.IsDark ? 0.25 : 0.06);
            var pill = new LinearGradientBrush(p.AccentTop, p.AccentBottom, 90);
            pill.Freeze();
            _pill.Background = pill;
            _pillShadow.Color = p.AccentBottom;
            _pillShadow.Opacity = p.IsDark ? 0.35 : 0.3;
            for (int i = 0; i < 4; i++)
            {
                bool on = i == _active;
                _labels[i].Foreground = Theme.B(on ? p.AccentText : (_hover == i ? p.Accent : p.TextSub));
            }
        }
    }
}
