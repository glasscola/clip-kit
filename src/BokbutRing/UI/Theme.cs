using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace BokbutRing.UI
{
    /// <summary>
    /// 색·글꼴 값을 한 곳에 모은다(PLAN.md 3.4). Windows 앱 테마(라이트/다크)를 따른다.
    /// 편집·설정 창은 DynamicResource 키로, 원형 메뉴는 Current 값으로 쓴다.
    /// </summary>
    public sealed class Palette
    {
        public Color WindowBg, Surface, SurfaceAlt, Border, Divider, Text, TextSub, Accent, AccentText,
            RingFill, RingStroke, CenterFill, CenterHover, Shadow, Danger,
            SurfaceTop, SurfaceBottom, Groove, Highlight, Number, CenterTop, CenterBottom, AccentTop, AccentBottom;
        public bool IsDark;
    }

    public static class Theme
    {
        public static readonly FontFamily NumberFont = new FontFamily("Segoe UI Semibold, Malgun Gothic");
        public static readonly FontFamily UiFont = new FontFamily("Segoe UI, Malgun Gothic");

        public static readonly Palette Light = new Palette
        {
            IsDark = false,
            WindowBg = C("#F3F6FB"),
            Surface = C("#FFFFFF"),
            SurfaceAlt = C("#F7F9FC"),
            Border = C("#D5DBE5"),
            Divider = C("#C9D1DD"),
            Text = C("#0B1B3F"),
            TextSub = C("#5A6782"),
            Accent = C("#0A5CFF"),
            AccentText = C("#FFFFFF"),
            RingFill = C("#F5FBFCFE"),
            RingStroke = C("#CBD3DF"),
            CenterFill = C("#E3EAF5"),
            CenterHover = C("#D2DDF0"),
            Shadow = C("#0F1B33"),
            Danger = C("#C42B1C"),
            SurfaceTop = C("#FFFFFF"),
            SurfaceBottom = C("#F4F6FA"),
            Groove = C("#E2E7EF"),
            Highlight = C("#B3FFFFFF"),
            Number = C("#1D2433"),
            CenterTop = C("#F0F3F8"),
            CenterBottom = C("#E7ECF3"),
            AccentTop = C("#4C8BFF"),
            AccentBottom = C("#1D61F2"),
        };

        public static readonly Palette Dark = new Palette
        {
            IsDark = true,
            WindowBg = C("#1F2329"),
            Surface = C("#2B2F36"),
            SurfaceAlt = C("#262A30"),
            Border = C("#3A404A"),
            Divider = C("#4A5260"),
            Text = C("#F2F5FA"),
            TextSub = C("#A7B0C0"),
            Accent = C("#3D7BFF"),
            AccentText = C("#FFFFFF"),
            RingFill = C("#F52B2F36"),
            RingStroke = C("#454C58"),
            CenterFill = C("#353B45"),
            CenterHover = C("#414957"),
            Shadow = C("#000000"),
            Danger = C("#FF6B5E"),
            SurfaceTop = C("#353943"),
            SurfaceBottom = C("#2C3038"),
            Groove = C("#1B1E23"),
            Highlight = C("#18FFFFFF"),
            Number = C("#EEF1F6"),
            CenterTop = C("#2A2E35"),
            CenterBottom = C("#24272D"),
            AccentTop = C("#5B95FF"),
            AccentBottom = C("#2D68F5"),
        };

        public static Palette Current { get; private set; } = Light;

        public static bool SystemUsesDark()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    var v = key?.GetValue("AppsUseLightTheme");
                    return v is int i && i == 0;
                }
            }
            catch { return false; }
        }

        /// <summary>화면 모드(light | dark | system)에 맞춰 리소스를 갱신한다. 바뀌었으면 true.</summary>
        public static bool Refresh(ResourceDictionary res, string mode)
        {
            bool dark = mode == "dark" || (mode == "system" && SystemUsesDark());
            var next = dark ? Dark : Light;
            bool changed = next != Current;
            Current = next;
            Apply(res, next);
            return changed;
        }

        /// <summary>개발용 렌더링에서 테마를 강제로 정한다.</summary>
        public static void ForceForRender(ResourceDictionary res, bool dark)
        {
            Current = dark ? Dark : Light;
            Apply(res, Current);
        }

        private static void Apply(ResourceDictionary r, Palette p)
        {
            r["WindowBgBrush"] = B(p.WindowBg);
            r["SurfaceBrush"] = B(p.Surface);
            r["SurfaceAltBrush"] = B(p.SurfaceAlt);
            r["BorderBrush"] = B(p.Border);
            r["DividerBrush"] = B(p.Divider);
            r["TextBrush"] = B(p.Text);
            r["TextSubBrush"] = B(p.TextSub);
            r["AccentBrush"] = B(p.Accent);
            r["AccentTextBrush"] = B(p.AccentText);
            r["DangerBrush"] = B(p.Danger);
            r["UiFont"] = UiFont;
            r["NumberFont"] = NumberFont;
        }

        public static SolidColorBrush B(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        private static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);
    }
}
