using System;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;

namespace BokbutRing.Settings
{
    /// <summary>
    /// settings.json 저장·불러오기. 임시 파일에 쓴 뒤 교체하고 직전본을 .bak으로 남긴다(PLAN.md 4.6).
    /// </summary>
    public sealed class SettingsStore
    {
        public string Folder { get; }
        public string FilePath => Path.Combine(Folder, "settings.json");
        public string BackupPath => FilePath + ".bak";
        private string TempPath => FilePath + ".tmp";

        /// <summary>불러오기 때 설정 파일이 아예 없었으면 true(첫 실행).</summary>
        public bool WasFirstRun { get; private set; }

        public SettingsStore(string folder)
        {
            Folder = folder;
        }

        /// <summary>시험용으로 BOKBUTRING_DATA 환경 변수가 있으면 그 폴더를 쓴다.</summary>
        public static string DefaultFolder
        {
            get
            {
                var overrideDir = Environment.GetEnvironmentVariable("BOKBUTRING_DATA");
                if (!string.IsNullOrWhiteSpace(overrideDir)) return overrideDir;
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BokbutRing");
            }
        }

        public AppSettings Load()
        {
            Directory.CreateDirectory(Folder);
            WasFirstRun = !File.Exists(FilePath) && !File.Exists(BackupPath);
            if (WasFirstRun) return AppSettings.CreateDefault();

            var main = TryRead(FilePath);
            if (main != null) return main;
            QuarantineIfExists(FilePath);

            var bak = TryRead(BackupPath);
            if (bak != null)
            {
                Log.Write("settings.json을 읽지 못해 .bak으로 복구했습니다.");
                return bak;
            }
            QuarantineIfExists(BackupPath);
            Log.Write("설정 파일과 백업을 모두 읽지 못해 빈 설정으로 시작합니다.");
            return AppSettings.CreateDefault();
        }

        public void Save(AppSettings settings)
        {
            settings.Normalize();
            Directory.CreateDirectory(Folder);
            byte[] bytes = Serialize(settings);
            using (var fs = new FileStream(TempPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                fs.Write(bytes, 0, bytes.Length);
                fs.Flush(true);
            }
            if (File.Exists(FilePath))
                File.Replace(TempPath, FilePath, BackupPath, true);
            else
                File.Move(TempPath, FilePath);
        }

        public static byte[] Serialize(AppSettings settings)
        {
            var ser = new DataContractJsonSerializer(typeof(AppSettings));
            using (var ms = new MemoryStream())
            {
                using (var writer = JsonReaderWriterFactory.CreateJsonWriter(ms, Encoding.UTF8, false, true, "  "))
                {
                    ser.WriteObject(writer, settings);
                    writer.Flush();
                }
                return ms.ToArray();
            }
        }

        public static AppSettings Deserialize(byte[] bytes)
        {
            var ser = new DataContractJsonSerializer(typeof(AppSettings));
            using (var ms = new MemoryStream(bytes))
            {
                var s = (AppSettings)ser.ReadObject(ms);
                if (s == null) return null;
                s.Normalize();
                return s;
            }
        }

        private static AppSettings TryRead(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                var bytes = File.ReadAllBytes(path);
                if (bytes.Length == 0) return null;
                return Deserialize(bytes);
            }
            catch (Exception ex)
            {
                Log.Write("설정 읽기 실패: " + Path.GetFileName(path) + " - " + ex.GetType().Name);
                return null;
            }
        }

        private static void QuarantineIfExists(string path)
        {
            try
            {
                if (!File.Exists(path)) return;
                string dest = path + ".corrupt-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                File.Move(path, dest);
            }
            catch (Exception ex)
            {
                Log.Write("손상 파일 보존 실패: " + ex.GetType().Name);
            }
        }
    }
}
