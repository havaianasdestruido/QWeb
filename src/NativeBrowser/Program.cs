using System;
using System.Windows.Forms;
using NativeBrowser.Browsing;

namespace NativeBrowser
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            BrowserLog.Write("startup", "NativeBrowser starting; args=" + args.Length + "; log=" + BrowserLog.FilePath);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try { Application.Run(new MainForm(args)); }
            catch (Exception ex) { BrowserLog.Write("fatal", "Unhandled application exception", ex); throw; }
            finally { BrowserLog.Write("shutdown", "NativeBrowser stopped"); }
        }
    }
}
