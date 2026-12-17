using System;
using System.IO;

namespace BokbutRing
{
    /// <summary>
    /// 오류 기록. 클립보드·입력 내용은 절대 쓰지 않는다. 256KB를 넘으면 처음부터 다시 쓴다.
    /// </summary>
    public static class Log
    {
        private const long MaxBytes = 256 * 1024;
        private static readonly object Gate = new object();
        public static string FolderOverride;

        private static string PathName =>
            System.IO.Path.Combine(FolderOverride ?? Settings.SettingsStore.DefaultFolder, "error.log");

        /// <summary>BOKBUTRING_TRACE=1일 때만 동작 흐름을 기록한다(키·클립보드 내용은 쓰지 않음).</summary>
        public static readonly bool TraceOn = Environment.GetEnvironmentVariable("BOKBUTRING_TRACE") == "1";

        public static void Trace(string message)
        {
            if (TraceOn) Write("[trace] " + message);
        }

        public static void Write(string message)
        {
            try
            {
                lock (Gate)
                {
                    var p = PathName;
                    Directory.CreateDirectory(System.IO.Path.GetDirectoryName(p));
                    if (File.Exists(p) && new FileInfo(p).Length > MaxBytes) File.Delete(p);
                    File.AppendAllText(p, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "  " + message + Environment.NewLine);
                }
            }
            catch
            {
                // 기록 실패는 무시한다(앱 동작에 영향 없음).
            }
        }
    }
}
