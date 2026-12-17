using System;
using System.Drawing;
using System.Reflection;
using WinForms = System.Windows.Forms;

namespace BokbutRing.UI
{
    /// <summary>알림 영역 아이콘과 메뉴: 편집 열기, 설정, 일시 중지, 종료.</summary>
    public sealed class TrayIcon : IDisposable
    {
        private readonly WinForms.NotifyIcon _icon;
        private readonly WinForms.ToolStripMenuItem _pause;
        private readonly Icon _normal;

        public event Action OpenEditor;
        public event Action OpenSettings;
        public event Action<bool> PauseToggled;
        public event Action ExitRequested;

        public TrayIcon()
        {
            _normal = Icon.ExtractAssociatedIcon(Assembly.GetEntryAssembly().Location) ?? SystemIcons.Application;
            var menu = new WinForms.ContextMenuStrip();
            menu.Items.Add("편집 열기", null, (s, e) => OpenEditor?.Invoke());
            menu.Items.Add("설정", null, (s, e) => OpenSettings?.Invoke());
            _pause = new WinForms.ToolStripMenuItem("일시 중지") { CheckOnClick = true };
            _pause.Click += (s, e) => PauseToggled?.Invoke(_pause.Checked);
            menu.Items.Add(_pause);
            menu.Items.Add(new WinForms.ToolStripSeparator());
            menu.Items.Add("종료", null, (s, e) => ExitRequested?.Invoke());

            _icon = new WinForms.NotifyIcon
            {
                Icon = _normal,
                Text = "복붙링 - Ctrl+V 길게: 붙여넣기 · Ctrl+C 길게: 저장",
                ContextMenuStrip = menu,
                Visible = true,
            };
            _icon.DoubleClick += (s, e) => OpenEditor?.Invoke();
        }

        public void SetPaused(bool paused)
        {
            _pause.Checked = paused;
            _icon.Text = paused ? "복붙링 - 일시 중지됨" : "복붙링 - Ctrl+V 길게: 붙여넣기 · Ctrl+C 길게: 저장";
        }

        /// <summary>알림 영역 풍선 알림.</summary>
        public void ShowNotice(string title, string text)
        {
            _icon.BalloonTipTitle = title;
            _icon.BalloonTipText = text;
            _icon.BalloonTipIcon = WinForms.ToolTipIcon.Info;
            _icon.ShowBalloonTip(6000);
        }

        public void SetHint(string text)
        {
            if (!_pause.Checked) _icon.Text = text.Length > 63 ? text.Substring(0, 63) : text;
        }

        public void Dispose()
        {
            _icon.Visible = false;
            _icon.Dispose();
        }
    }
}
