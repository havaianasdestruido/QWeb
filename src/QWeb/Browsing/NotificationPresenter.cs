using DesktopToast;
using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace QWeb.Browsing
{
    public sealed class BrowserNotificationEventArgs : EventArgs
    {
        public string Origin { get; private set; }
        public string Title { get; private set; }
        public string Body { get; private set; }
        public string Tag { get; private set; }
        public BrowserNotificationEventArgs(string origin, string title, string body, string tag)
        { Origin = origin ?? ""; Title = title ?? ""; Body = body ?? ""; Tag = tag ?? ""; }
    }

    internal static class NotificationPresenter
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct OsVersionInfo
        {
            public uint Size, Major, Minor, Build, Platform;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string ServicePack;
            public ushort ServicePackMajor, ServicePackMinor;
            public ushort SuiteMask;
            public byte ProductType, Reserved;
        }

        [DllImport("ntdll.dll", CharSet = CharSet.Unicode)] static extern int RtlGetVersion(ref OsVersionInfo version);

        internal static bool UseLegacyBalloon
        {
            get
            {
                var version = new OsVersionInfo { Size = (uint)Marshal.SizeOf(typeof(OsVersionInfo)) };
                if (RtlGetVersion(ref version) != 0) return Environment.OSVersion.Version.Major < 6 || (Environment.OSVersion.Version.Major == 6 && Environment.OSVersion.Version.Minor <= 1);
                return version.Major < 6 || (version.Major == 6 && version.Minor <= 1);
            }
        }

        public static void Show(NotifyIcon tray, BrowserNotificationEventArgs notification)
        {
            if (UseLegacyBalloon)
            {
                if (tray == null) return;
                tray.Visible = true;
                tray.ShowBalloonTip(5000, Limit(notification.Title, 63), Limit(notification.Body, 255), ToolTipIcon.Info);
                return;
            }
            ShowDesktopToast(notification);
        }

        static void ShowDesktopToast(BrowserNotificationEventArgs notification)
        {
            try
            {
                var request = new ToastRequest
                {
                    ToastTitle = Limit(notification.Title, 128),
                    ToastBody = Limit(notification.Body, 512),
                    ShortcutFileName = "QWeb.lnk",
                    ShortcutTargetFilePath = Application.ExecutablePath,
                    ShortcutIconFilePath = Application.ExecutablePath,
                    ShortcutWorkingFolder = AppDomain.CurrentDomain.BaseDirectory,
                    AppId = "QWeb.QuackWeb"
                };
                var manager = new ToastManager(new NoOpLoggerFactory());
                Task<ToastResult> task = manager.ShowAsync(request);
                task.ContinueWith(completed =>
                {
                    if (completed.IsFaulted)
                        foreach (Exception failure in completed.Exception.Flatten().InnerExceptions)
                            BrowserLog.Write("notification", "Desktop toast failed", failure);
                    else if (completed.IsCanceled)
                        BrowserLog.Write("notification", "Desktop toast was canceled");
                    else
                        BrowserLog.Write("notification", "Desktop toast completed; result=" + completed.Result);
                }, TaskScheduler.Default);
            }
            catch (Exception ex) { BrowserLog.Write("notification", "Desktop toast failed", ex); }
        }

        static string Limit(string value, int length)
        { return string.IsNullOrEmpty(value) ? "QWeb" : value.Length <= length ? value : value.Substring(0, length); }

        sealed class NoOpLoggerFactory : Chimp.Logging.ILoggerFactory
        {
            public Chimp.Logging.ILogger CreateLogger(string name) { return NoOpLogger.Instance; }
            public Chimp.Logging.ILogger CreateLogger(Type type) { return NoOpLogger.Instance; }
            public Chimp.Logging.ILogger CreateLogger<T>() { return NoOpLogger.Instance; }
        }

        sealed class NoOpLogger : Chimp.Logging.ILogger
        {
            public static readonly NoOpLogger Instance = new NoOpLogger();
            public void Log(Chimp.Logging.LogLevel level, object obj) { }
            public void Log(Chimp.Logging.LogLevel level, string message) { }
            public void Log(Chimp.Logging.LogLevel level, string format, params object[] args) { }
        }
    }
}
