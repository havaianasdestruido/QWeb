using System;
using System.Diagnostics;
using System.IO;
using NLog;
using NLog.Config;
using NLog.Targets;

namespace QWeb.Browsing
{
    /// <summary>Small, bounded diagnostic log for browser networking, layout and script issues.</summary>
    static class BrowserLog
    {
        static readonly string DirectoryPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QWeb");
        public static readonly string FilePath = Path.Combine(DirectoryPath, "browser.log");
        const long MaxLogBytes = 4 * 1024 * 1024;
        static readonly Logger Logger;

        static BrowserLog()
        {
            try
            {
                Directory.CreateDirectory(DirectoryPath);
                var config = new LoggingConfiguration();
                var layout = "${longdate} [${level:uppercase=true}] [${logger}] ${message}${onexception:${newline}${exception:format=ToString}}";
                var file = new FileTarget("browser-file")
                {
                    FileName = FilePath,
                    Layout = layout,
                    KeepFileOpen = false,
                    ArchiveAboveSize = MaxLogBytes,
                    ArchiveSuffixFormat = ".{0:00}",
                    MaxArchiveFiles = 1
                };
                var debugger = new DebuggerTarget("debugger") { Layout = layout };
                config.AddRule(LogLevel.Trace, LogLevel.Fatal, file);
                config.AddRule(LogLevel.Trace, LogLevel.Fatal, debugger);
                LogManager.Configuration = config;
            }
            catch (Exception ex) { Trace.WriteLine("[BrowserLog] NLog setup failed: " + ex); }
            Logger = LogManager.GetLogger("QWeb");
        }

        public static void Write(string area, string message, Exception error = null)
        {
            string line = "[" + (area ?? "general") + "] " + (message ?? "");
            if (error == null) Logger.Info(line);
            else Logger.Error(error, line);
            Trace.WriteLine(line + (error == null ? "" : Environment.NewLine + error));
        }
    }
}
