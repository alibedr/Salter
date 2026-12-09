using System;
using System.IO;
using System.Text;

namespace Salter.Services
{
    /// <summary>
    /// Dönen dosya günlüğü: %APPDATA%\Salter\logs\salter.log, 1 MB'ı geçince salter.1.log … salter.4.log olarak kaydırılır.
    /// Günlük yazılamazsa uygulama etkilenmez.
    /// </summary>
    public static class Log
    {
        internal static long MaxBytes = 1024 * 1024;
        internal static int KeepFiles = 5;

        private static readonly object Gate = new object();
        private static string _folder;

        /// <summary>Günlük klasörü. Testler geçici bir klasöre yönlendirir.</summary>
        public static string Folder
        {
            get
            {
                lock (Gate)
                {
                    if (_folder == null) _folder = Path.Combine(AppPaths.DataFolder, "logs");
                    return _folder;
                }
            }
            set { lock (Gate) { _folder = value; } }
        }

        public static string CurrentFile { get { return Path.Combine(Folder, "salter.log"); } }

        public static void Info(string message) { Write("BİLGİ", message, null); }
        public static void Warn(string message) { Write("UYARI", message, null); }
        public static void Warn(string message, Exception ex) { Write("UYARI", message, ex); }
        public static void Error(string message, Exception ex) { Write("HATA", message, ex); }

        private static void Write(string level, string message, Exception ex)
        {
            var line = new StringBuilder();
            line.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"));
            line.Append(" [").Append(level).Append("] ").Append(message);
            if (ex != null) line.AppendLine().Append("    ").Append(ex.ToString().Replace(Environment.NewLine, Environment.NewLine + "    "));
            line.AppendLine();
            try
            {
                lock (Gate)
                {
                    Directory.CreateDirectory(Folder);
                    RotateIfNeeded();
                    File.AppendAllText(CurrentFile, line.ToString(), Encoding.UTF8);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private static void RotateIfNeeded()
        {
            var info = new FileInfo(CurrentFile);
            if (!info.Exists || info.Length < MaxBytes) return;
            string oldest = Path.Combine(Folder, "salter." + (KeepFiles - 1) + ".log");
            if (File.Exists(oldest)) File.Delete(oldest);
            for (int i = KeepFiles - 2; i >= 1; i--)
            {
                string from = Path.Combine(Folder, "salter." + i + ".log");
                if (File.Exists(from)) File.Move(from, Path.Combine(Folder, "salter." + (i + 1) + ".log"));
            }
            File.Move(CurrentFile, Path.Combine(Folder, "salter.1.log"));
        }
    }

    /// <summary>Uygulama klasörleri.</summary>
    public static class AppPaths
    {
        /// <summary>%APPDATA%\Salter (klasör adı ASCII: kodlama sorunları olmasın).</summary>
        public static string DataFolder
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Salter"); }
        }
    }
}
