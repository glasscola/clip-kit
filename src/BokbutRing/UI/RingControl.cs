using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace BokbutRing.UI
{
    /// <summary>
    /// 네 조각 고리 + 가운데 원. 원형 메뉴와 편집 창이 함께 쓴다.
    /// 홈이 파인 원판 하나처럼 보이게: 바탕 원판(홈 색) 위에 틈을 둔 네 조각과 가운데 원을 올린다.
    /// 조각 순서: 0=위(1), 1=오른쪽(2), 2=아래(3), 3=왼쪽(4).
    /// </summary>
    public sealed class RingControl : Canvas
    {
        public const int CenterIndex = 4;
        private const double InnerRatio = 0.27;   // 가운데 원 반지름 / 지름
        private const double GapPx = 3;           // 조각 사이 틈
        private const double LiftPx = 3;          // 마우스를 올린 조각이 바깥으로 뜨는 거리

        private readonly Ellipse _base = new Ellipse { IsHitTestVisible = false };
        private readonly DropShadowEffect _ambient = new DropShadowEffect { BlurRadius = 30, ShadowDepth = 8, Direction = 270, Opacity = 0.16 };
        private readonly Path[] _slices = new Path[4];
        private readonly Path[] _sliceHighlights = new Path[4];
        private readonly TextBlock[] _numbers = new TextBlock[4];
        private readonly TextBlock[] _snippets = new TextBlock[4];
        private readonly TranslateTransform[] _moves = new TranslateTransform[5];
        private readonly Ellipse _center = new Ellipse();
        private readonly TextBlock _centerTitle = new TextBlock { IsHitTestVisible = false, TextAlignment = TextAlignment.Center, FontWeight = FontWeights.SemiBold };
        private readonly TextBlock _centerSub = new TextBlock { IsHitTestVisible = false, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis };
        private bool _centerAccent;
        private int _warn = -1;
        private bool _showSnippets;
        private bool[] _filled = new bool[4];
        private int _hover = -1;
        private int _selected = -1;
        private bool _centerDim;
        private double _diameter = 200;

        public event Action<int> SliceClicked;
        public event Action CenterClicked;

        /// <summary>편집 창이면 true: 조각에 문구 앞부분을 작게 보여 주고 선택 칸을 강조한다.</summary>
        public bool EditorMode { get; set; }
        public double MotionFactor { get; set; } = 1.0;

        /// <summary>원형 메뉴(저장 모드)에서도 칸에 문구 앞부분을 보여 줄지.</summary>
        public bool ShowSnippets
        {
            get => _showSnippets;
            set { if (_showSnippets == value) return; _showSnippets = value; Layout(_diameter); }
        }

        private bool SnippetsVisible => EditorMode || _showSnippets;
        /// <summary>바깥 그림자를 그릴지(원형 메뉴: 예, 편집 창: 약하게).</summary>
        public bool FloatingShadow { get; set; } = true;

        // 접근성·자동 시험에서 이 그림 요소를 찾을 수 있게 한다.
        protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

        public RingControl()
        {
            AutomationProperties.SetAutomationId(this, "Ring");
            AutomationProperties.SetName(this, "문구 칸 1~4");
            for (int i = 0; i < 5; i++) _moves[i] = new TranslateTransform();
            _base.Effect = _ambient;
            Children.Add(_base);

            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                var p = new Path { Cursor = Cursors.Hand, RenderTransform = _moves[i] };
                p.MouseEnter += (s, e) => SetHover(idx);
                p.MouseLeave += (s, e) => { if (_hover == idx) SetHover(-1); };
                p.MouseLeftButtonUp += (s, e) => { e.Handled = true; SliceClicked?.Invoke(idx); };
                _slices[i] = p;
                Children.Add(p);
                // 윗면 반사광(얇은 밝은 테두리)
                _sliceHighlights[i] = new Path { IsHitTestVisible = false, RenderTransform = _moves[i], StrokeThickness = 1 };
                Children.Add(_sliceHighlights[i]);
            }
            for (int i = 0; i < 4; i++)
            {
                _numbers[i] = new TextBlock
                {
                    Text = (i + 1).ToString(),
                    FontFamily = Theme.NumberFont,
                    FontWeight = FontWeights.Normal,
                    IsHitTestVisible = false,
                    TextAlignment = TextAlignment.Center,
                    RenderTransform = _moves[i],
                };
                _snippets[i] = new TextBlock
                {
                    FontFamily = Theme.UiFont,
                    IsHitTestVisible = false,
                    TextAlignment = TextAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    RenderTransform = _moves[i],
                };
                Children.Add(_numbers[i]);
                Children.Add(_snippets[i]);
            }
            _center.Cursor = Cursors.Hand;
            _center.RenderTransform = _moves[4];
            _center.MouseEnter += (s, e) => SetHover(CenterIndex);
            _center.MouseLeave += (s, e) => { if (_hover == CenterIndex) SetHover(-1); };
            _center.MouseLeftButtonUp += (s, e) => { e.Handled = true; CenterClicked?.Invoke(); };
            Children.Add(_center);
            Children.Add(_centerTitle);
            Children.Add(_centerSub);
            _centerTitle.RenderTransform = _moves[4];
            _centerSub.RenderTransform = _moves[4];
            Layout(_diameter);
        }

        public double Diameter
        {
            get => _diameter;
            set { _diameter = value; Layout(value); }
        }

        public int SelectedIndex
        {
            get => _selected;
            set { _selected = value; Repaint(); }
        }

        public void SetSlots(bool[] filled, string[] snippets = null)
        {
            _filled = filled ?? new bool[4];
            for (int i = 0; i < 4; i++)
                _snippets[i].Text = snippets != null && SnippetsVisible ? Snip(snippets[i]) : "";
            _warn = -1;
            Repaint();
        }

        /// <summary>가운데 원 안 글자(저장 모드 안내 등). title이 null이면 비운다.</summary>
        public void SetCenterText(string title, string sub, bool accent = false)
        {
            _centerTitle.Text = title ?? "";
            _centerSub.Text = sub ?? "";
            _centerAccent = accent;
            Repaint(false);
        }

        /// <summary>이 칸을 "덮어쓰기?" 상태로 표시한다(-1이면 해제).</summary>
        public void SetWarn(int index, string label)
        {
            if (_warn >= 0 && _warn != index) { _snippets[_warn].Text = _warnRestore ?? ""; Layout(_diameter); }
            _warn = index;
            if (index >= 0)
            {
                _warnRestore = _snippets[index].Text;
                _snippets[index].Text = label;
                // 좌우 칸은 좁아서 경고 글자가 잘리지 않게 넓힌다.
                var sn = _snippets[index];
                double left = GetLeft(sn) + sn.Width / 2;
                sn.Width = _diameter * 0.27;
                SetLeft(sn, left - sn.Width / 2);
            }
            Repaint();
        }
        private string _warnRestore;

        public void SetCenterDim(bool dim)
        {
            _centerDim = dim;
            Repaint();
        }

        public void ForceHover(int index)
        {
            _hover = index;
            Repaint(animate: false);
        }

        public void ResetHover()
        {
            _hover = -1;
            Repaint(animate: false);
        }

        private static string Snip(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Replace("\r", " ").Replace("\n", " ").Trim();
            return s.Length <= 7 ? s : s.Substring(0, 6) + "…";
        }

        private void SetHover(int idx)
        {
            _hover = idx;
            Repaint();
        }

        public void Repaint() => Repaint(true);

        private void Repaint(bool animate)
        {
            var p = Theme.Current;
            _base.Fill = Theme.B(p.Groove);
            _ambient.Color = p.Shadow;
            _ambient.Opacity = FloatingShadow ? (p.IsDark ? 0.5 : 0.16) : (p.IsDark ? 0.3 : 0.08);
            _ambient.BlurRadius = FloatingShadow ? 30 : 16;
            _ambient.ShadowDepth = FloatingShadow ? 8 : 3;

            for (int i = 0; i < 4; i++)
            {
                bool active = _hover == i || (EditorMode && _selected == i);
                if (_warn == i)
                {
                    _slices[i].Fill = Theme.B(Mix(p.SurfaceTop, p.Danger, 0.22));
                    _sliceHighlights[i].Stroke = Theme.B(p.Highlight);
                    _numbers[i].Foreground = Theme.B(p.Danger);
                    _numbers[i].Opacity = 1.0;
                    _snippets[i].Foreground = Theme.B(p.Danger);
                    Lift(i, true, animate);
                    continue;
                }
                // 편집 창에서 마우스만 올린 칸(선택 아님)은 옅은 강조
                bool soft = EditorMode && _hover == i && _selected != i;
                _slices[i].Fill = active && !soft ? AccentFill(p) : soft ? Theme.B(Mix(p.SurfaceTop, p.Accent, 0.10)) : SurfaceFill(p);
                _sliceHighlights[i].Stroke = Theme.B(active && !soft ? Color.FromArgb(60, 255, 255, 255) : p.Highlight);
                var numColor = active && !soft ? p.AccentText : soft ? p.Accent : p.Number;
                _numbers[i].Foreground = Theme.B(numColor);
                _numbers[i].Opacity = (_filled[i] || (active && !soft)) ? 1.0 : 0.28;
                _snippets[i].Foreground = Theme.B(active && !soft ? Color.FromArgb(220, 255, 255, 255) : p.TextSub);
                Lift(i, _hover == i && !EditorMode, animate);
            }
            bool centerHot = _hover == CenterIndex;
            bool centerSel = EditorMode && _selected == CenterIndex;
            _center.Fill = centerSel ? Theme.B(Mix(p.CenterTop, p.Accent, 0.22))
                : centerHot ? Theme.B(Mix(p.CenterTop, p.Accent, 0.12))
                : CenterFill(p);
            _center.Stroke = centerSel || centerHot ? Theme.B(Color.FromArgb(90, p.Accent.R, p.Accent.G, p.Accent.B)) : Brushes.Transparent;
            _center.Opacity = _centerDim && !EditorMode && _centerTitle.Text.Length == 0 ? 0.5 : 1.0;
            _centerTitle.Foreground = Theme.B(_centerAccent ? p.Accent : p.Text);
            _centerSub.Foreground = Theme.B(p.TextSub);
        }

        private void Lift(int i, bool up, bool animate)
        {
            double mid = -45 + 90 * i + 45;
            double rad = mid * Math.PI / 180;
            double dx = up ? LiftPx * Math.Sin(rad) : 0, dy = up ? -LiftPx * Math.Cos(rad) : 0;
            var t = _moves[i];
            if (animate && MotionFactor > 0)
            {
                var dur = TimeSpan.FromMilliseconds(90 * MotionFactor);
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                t.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(dx, dur) { EasingFunction = ease });
                t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(dy, dur) { EasingFunction = ease });
            }
            else
            {
                t.BeginAnimation(TranslateTransform.XProperty, null);
                t.BeginAnimation(TranslateTransform.YProperty, null);
                t.X = dx; t.Y = dy;
            }
        }

        private static Brush SurfaceFill(Palette p) => Grad(p.SurfaceTop, p.SurfaceBottom);
        private static Brush CenterFill(Palette p) => Grad(p.CenterTop, p.CenterBottom);
        private static Brush AccentFill(Palette p) => Grad(p.AccentTop, p.AccentBottom);

        private static Brush Grad(Color top, Color bottom)
        {
            var g = new LinearGradientBrush(top, bottom, new Point(0.5, 0), new Point(0.5, 1));
            g.MappingMode = BrushMappingMode.RelativeToBoundingBox;
            g.Freeze();
            return g;
        }

        private static Color Mix(Color a, Color b, double t) =>
            Color.FromArgb((byte)(a.A + (b.A - a.A) * t), (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

        private void Layout(double d)
        {
            Width = d;
            Height = d;
            double c = d / 2, rOut = d / 2, rIn = d * InnerRatio;

            _base.Width = d; _base.Height = d;
            SetLeft(_base, 0); SetTop(_base, 0);

            for (int i = 0; i < 4; i++)
            {
                double a0 = -45 + 90 * i, a1 = a0 + 90;
                var geo = Sector(c, rIn + GapPx / 2, rOut - 0.5, a0, a1, GapPx / 2);
                _slices[i].Data = geo;
                _sliceHighlights[i].Data = Sector(c, rIn + GapPx / 2 + 0.5, rOut - 1, a0, a1, GapPx / 2 + 0.5);

                double mid = a0 + 45, rMid = (rIn + rOut) / 2 + 1;
                var pt = Polar(c, rMid, mid);
                double numSize = Math.Round(d * 0.105);
                var num = _numbers[i];
                num.FontSize = numSize;
                num.Width = d * 0.3;
                SetLeft(num, pt.X - num.Width / 2);
                double numTop = pt.Y - numSize * 0.66;
                if (SnippetsVisible) numTop -= d * 0.035;
                SetTop(num, numTop);

                var sn = _snippets[i];
                sn.FontSize = Math.Max(10, Math.Round(d * 0.046));
                sn.Width = i % 2 == 1 ? d * 0.19 : d * 0.26; // 좌우 칸은 고리 폭이 좁다
                SetLeft(sn, pt.X - sn.Width / 2);
                SetTop(sn, numTop + numSize * 1.3);
            }

            double cr = rIn - GapPx / 2;
            _center.Width = cr * 2; _center.Height = cr * 2;
            _center.StrokeThickness = 1;
            SetLeft(_center, c - cr); SetTop(_center, c - cr);

            double inner = cr * 2 * 0.9; // 글이 지름 근처에 놓이므로 넓게 써도 원 밖으로 안 나간다
            _centerTitle.FontFamily = Theme.UiFont; _centerSub.FontFamily = Theme.UiFont;
            _centerTitle.FontSize = Math.Max(11, Math.Round(d * 0.062));
            _centerSub.FontSize = Math.Max(10, Math.Round(d * 0.046));
            _centerTitle.Width = inner; _centerSub.Width = inner;
            SetLeft(_centerTitle, c - inner / 2); SetTop(_centerTitle, c - _centerTitle.FontSize * 1.25);
            SetLeft(_centerSub, c - inner / 2); SetTop(_centerSub, c + _centerSub.FontSize * 0.05);
            Repaint(false);
        }

        private static Point Polar(double c, double r, double deg)
        {
            double rad = deg * Math.PI / 180;
            return new Point(c + r * Math.Sin(rad), c - r * Math.Cos(rad));
        }

        /// <summary>틈(halfGap px)을 둔 고리 조각. 틈의 폭이 반지름과 관계없이 일정하다.</summary>
        private static Geometry Sector(double c, double rIn, double rOut, double a0, double a1, double halfGap)
        {
            double dOut = halfGap / rOut * 180 / Math.PI;
            double dIn = halfGap / rIn * 180 / Math.PI;
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(Polar(c, rOut, a0 + dOut), true, true);
                ctx.ArcTo(Polar(c, rOut, a1 - dOut), new Size(rOut, rOut), 0, false, SweepDirection.Clockwise, true, true);
                ctx.LineTo(Polar(c, rIn, a1 - dIn), true, true);
                ctx.ArcTo(Polar(c, rIn, a0 + dIn), new Size(rIn, rIn), 0, false, SweepDirection.Counterclockwise, true, true);
            }
            g.Freeze();
            return g;
        }

        /// <summary>빈칸을 눌렀을 때 좌우로 살짝 흔든다.</summary>
        public void Shake(int index)
        {
            if (index < 0 || index > 4 || MotionFactor <= 0) return;
            var t = _moves[index];
            var anim = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(160 * MotionFactor) };
            double[] xs = { -3, 3, -2, 2, 0 };
            for (int k = 0; k < xs.Length; k++)
                anim.KeyFrames.Add(new EasingDoubleKeyFrame(xs[k], KeyTime.FromPercent((k + 1) / (double)xs.Length)));
            t.BeginAnimation(TranslateTransform.XProperty, anim);
        }
    }
}
