using System;
using System.Reflection;
using Microsoft.Win32;

namespace BokbutRing
{
    /// <summary>Windows 시작 시 실행(HKCU Run). 관리자 권한이 필요 없다.</summary>
    public static class StartupRegistration
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "BokbutRing";

        public static bool IsEnabled()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
                    return k?.GetValue(ValueName) is string;
            }
            catch { return false; }
        }

        /// <summary>
        /// 시작 실행이 켜져 있는데 등록된 경로가 지금 exe와 다르면(exe를 옮긴 경우) 지금 경로로 고친다.
        /// </summary>
        public static void FixPathIfMoved()
        {
            try
            {
                string want = "\"" + Assembly.GetEntryAssembly().Location + "\" --tray";
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (k?.GetValue(ValueName) is string now && !string.Equals(now, want, StringComparison.OrdinalIgnoreCase))
                    {
                        k.SetValue(ValueName, want);
                        Log.Write("시작 프로그램 경로를 지금 위치로 고쳤습니다.");
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Write("시작 프로그램 경로 확인 실패: " + ex.GetType().Name);
            }
        }

        public static bool Set(bool enable)
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (enable)
                        k.SetValue(ValueName, "\"" + Assembly.GetEntryAssembly().Location + "\" --tray");
                    else if (k.GetValue(ValueName) != null)
                        k.DeleteValue(ValueName);
                }
                return true;
            }
            catch (Exception ex)
            {
                Log.Write("시작 프로그램 등록 변경 실패: " + ex.GetType().Name);
                return false;
            }
        }
    }
}
