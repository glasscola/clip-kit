using System;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using BokbutRing.Settings;
using BokbutRing.UI;
using Microsoft.Win32;

namespace BokbutRing
{
    public partial class App : Application
    {
        private const string MutexName = @"Local\BokbutRing.SingleInstance";
        private const string ShowEventName = @"Local\BokbutRing.ShowEditor";

        private Mutex _mutex;
        private EventWaitHandle _showEvent;
        private RegisteredWaitHandle _showWait;
        private AppController _controller;
        private TrayIcon _tray;
        private EditorWindow _editor;
        private SettingsWindow _settingsWindow;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            if (e.Args.Length >= 2 && e.Args[0] == "--render-menu")
            {
                try
                {
                    bool dark = e.Args.Length > 2 && e.Args[2] == "dark";
                    int hover = e.Args.Length > 3 ? int.Parse(e.Args[3]) : -1;
                    int d = e.Args.Length > 4 ? int.Parse(e.Args[4]) : 200;
                    string mode = e.Args.Length > 5 ? e.Args[5] : "paste";
                    DevRender.RenderMenu(e.Args[1], dark, hover, d, mode);
                }
                catch (Exception ex) { Log.Write("render 실패: " + ex); }
                Shutdown();
                return;
            }

            _mutex = new Mutex(true, MutexName, out bool first);
            if (!first)
            {
                // 이미 실행 중이면 그쪽 편집 창을 앞으로 부르고 끝낸다.
                try { EventWaitHandle.OpenExisting(ShowEventName).Set(); } catch { }
                Shutdown();
                return;
            }

            DispatcherUnhandledException += (s, ex) =>
            {
                Log.Write("처리되지 않은 오류: " + ex.Exception);
                ex.Handled = true;
            };
            AppDomain.CurrentDomain.UnhandledException += (s, ex) => Log.Write("치명적 오류: " + ex.ExceptionObject);

            var store = new SettingsStore(SettingsStore.DefaultFolder);
            var settings = store.Load();
            Theme.Refresh(Resources, settings.Options.ThemeMode);
            bool firstRun = store.WasFirstRun;
            StartupRegistration.FixPathIfMoved();

            _controller = new AppController(Dispatcher, store, settings);
            _controller.ThemeChanged += () =>
            {
                _editor?.Repaint();
                _settingsWindow?.Repaint();
                foreach (Window w in Windows) WindowChrome.ApplyDarkTitleBar(w, Theme.Current.IsDark);
            };
            _controller.PausedChanged += () => _tray?.SetPaused(_controller.Paused);

            _tray = new TrayIcon();
            _tray.OpenEditor += ShowEditor;
            _tray.OpenSettings += ShowSettings;
            _tray.PauseToggled += p => _controller.SetPaused(p);
            _tray.ExitRequested += ExitApp;
            _controller.ElevatedWindowNotice += name => _tray?.ShowNotice("관리자 권한 창",
                "'" + name + "' 창은 관리자 권한으로 실행 중이라 Windows 보안 때문에 복붙링 메뉴가 열리지 않습니다. 평소 Ctrl+C·Ctrl+V는 그대로 됩니다.");

            _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
            _showWait = ThreadPool.RegisterWaitForSingleObject(_showEvent,
                (st, timedOut) => Dispatcher.BeginInvoke(new Action(ShowEditor)), null, -1, false);

            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

            if (firstRun)
            {
                _controller.SaveNow();
                ShowEditor();
                ShowFirstRun();
            }
            else if (!e.Args.Any(a => a == "--tray"))
            {
                ShowEditor();
            }
            if (e.Args.Any(a => a == "--settings")) ShowSettings();
        }

        private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(() => _controller?.RefreshTheme()));
        }

        private void ShowFirstRun()
        {
            var r = MessageBox.Show(_editor,
                "Ctrl+V를 길게 누르면 메뉴가 열립니다. 짧게 누르면 평소처럼 붙습니다.\n\n" +
                "Ctrl+C를 길게 누르면 복사한 글자를 저장할 칸을 고를 수 있습니다.\n\n" +
                "왼쪽 원에서 칸을 골라 자주 쓰는 문구를 등록해 보세요.\n\n" +
                "Windows를 시작할 때 복붙링도 함께 실행할까요?",
                "복붙링 시작하기", MessageBoxButton.YesNo, MessageBoxImage.Information);
            bool on = r == MessageBoxResult.Yes;
            if (StartupRegistration.Set(on))
            {
                _controller.Settings.Options.StartWithWindows = on;
                _controller.NotifySettingsChanged(true);
            }
        }

        public void ShowEditor()
        {
            if (_editor == null)
            {
                _editor = new EditorWindow(_controller);
                _editor.SettingsRequested += ShowSettings;
                _editor.Closed += (s, e) => _editor = null;
            }
            _editor.Show();
            if (_editor.WindowState == WindowState.Minimized) _editor.WindowState = WindowState.Normal;
            _editor.Activate();
        }

        public void ShowSettings()
        {
            if (_settingsWindow == null)
            {
                _settingsWindow = new SettingsWindow(_controller);
                _settingsWindow.Closed += (s, e) => _settingsWindow = null;
                if (_editor != null && _editor.IsVisible) _settingsWindow.Owner = _editor;
            }
            _settingsWindow.Show();
            if (_settingsWindow.WindowState == WindowState.Minimized) _settingsWindow.WindowState = WindowState.Normal;
            _settingsWindow.Activate();
        }

        private void ExitApp()
        {
            if (_editor != null && !_editor.ConfirmLeave()) return;
            Shutdown();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            _showWait?.Unregister(null);
            _controller?.Dispose();
            _tray?.Dispose();
            _showEvent?.Dispose();
            if (_mutex != null)
            {
                try { _mutex.ReleaseMutex(); } catch { }
                _mutex.Dispose();
            }
            base.OnExit(e);
        }
    }
}
