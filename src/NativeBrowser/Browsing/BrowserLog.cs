using System;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace NativeBrowser.Browsing
{
    /// <summary>Small, bounded diagnostic log for browser networking, layout and script issues.</summary>
    static class BrowserLog
    {
        static readonly object Gate = new object();
        static readonly string DirectoryPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NativeBrowser");
        public static readonly string FilePath = Path.Combine(DirectoryPath, "browser.log");
        const long MaxLogBytes = 4 * 1024 * 1024;

        public static void Write(string area, string message, Exception error = null)
        {
            string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " [" + area + "] " +
                (message ?? "") + (error == null ? "" : " | " + error.GetType().FullName + ": " + error.Message +
                Environment.NewLine + error.StackTrace) + Environment.NewLine;
            Trace.Write(line);
            try
            {
                lock (Gate)
                {
                    Directory.CreateDirectory(DirectoryPath);
                    if (File.Exists(FilePath) && new FileInfo(FilePath).Length + Encoding.UTF8.GetByteCount(line) > MaxLogBytes)
                    {
                        string previous = FilePath + ".1";
                        if (File.Exists(previous)) File.Delete(previous);
                        File.Move(FilePath, previous);
                    }
                    File.AppendAllText(FilePath, line, Encoding.UTF8);
                }
            }
            catch (Exception ex) { Trace.WriteLine("[BrowserLog] Could not write log: " + ex.Message); }
        }
    }
}
