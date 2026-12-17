using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace BokbutRing.UI
{
    /// <summary>
    /// 개발용: 키 입력 없이 원형 메뉴를 PNG로 그린다.
    /// BokbutRing.exe --render-menu 파일.png [light|dark] [hover:-1~4] [diameter] [paste|save|warn|saved|empty|toolong]
    /// </summary>
    public static class DevRender
    {
        public static void RenderMenu(string path, bool dark, int hover, int diameter, string mode = "paste")
        {
            Theme.ForceForRender(Application.Current.Resources, dark);
            var w = new RadialMenuWindow();
            w.Configure(diameter, 1.0, true);
            w.Tabs.SetActive(0, false);
            if (mode == "paste")
            {
                w.Ring.SetSlots(new[] { true, true, false, true });
            }
            else
            {
                // 저장 모드 예시(가상 문구)
                var texts = new[] { "안녕하세요 고객님", "배송은 2~3일 걸립니다.", "빈칸", "감사합니다." };
                w.Ring.ShowSnippets = true;
                w.Ring.SetSlots(new[] { true, true, true, true }, texts);
                if (mode == "saved") w.Ring.SetCenterText("저장됨", "1묶음 · 3번", true);
                else if (mode == "warn") w.Ring.SetCenterText("덮어쓰기?", "다시 누르기");
                else if (mode == "empty") w.Ring.SetCenterText("저장", "복사 내용 없음");
                else if (mode == "toolong") w.Ring.SetCenterText("저장 불가", "2만 자까지 저장");
                else w.Ring.SetCenterText("저장", "주문번호 1001…");
                if (mode == "warn") w.Ring.SetWarn(1, "덮어쓰기");
            }
            w.Ring.ForceHover(hover);
            w.Repaint();
            var body = w.DetachBody();
            var host = new Grid
            {
                Background = new SolidColorBrush(dark ? Color.FromRgb(0x1C, 0x1F, 0x24) : Color.FromRgb(0xFF, 0xFF, 0xFF)),
                Width = body.Width + 120,
                Height = body.Height + 80,
            };
            // 메모장 같은 배경 위에 뜬 모습을 흉내 낸다.
            var lines = new StackPanel { Margin = new Thickness(24, 20, 0, 0) };
            for (int i = 0; i < 9; i++)
                lines.Children.Add(new Border { Height = 8, Width = 140 + (i * 37 % 160), Margin = new Thickness(0, 0, 0, 22),
                    Background = new SolidColorBrush(dark ? Color.FromRgb(0x33, 0x37, 0x3E) : Color.FromRgb(0xE8, 0xEB, 0xF0)),
                    CornerRadius = new CornerRadius(4), HorizontalAlignment = HorizontalAlignment.Left });
            host.Children.Add(lines);
            body.HorizontalAlignment = HorizontalAlignment.Center;
            body.VerticalAlignment = VerticalAlignment.Center;
            host.Children.Add(body);
            host.Measure(new Size(host.Width, host.Height));
            host.Arrange(new Rect(0, 0, host.Width, host.Height));
            host.UpdateLayout();
            var rtb = new RenderTargetBitmap((int)(host.Width * 2), (int)(host.Height * 2), 192, 192, PixelFormats.Pbgra32);
            rtb.Render(host);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            using (var fs = File.Create(path)) enc.Save(fs);
            w.Close();
        }
    }
}
