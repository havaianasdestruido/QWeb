using System;
using System.Windows.Forms;
using QWeb.Browsing;

namespace QWeb
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            BrowserLog.Write("startup", "QWeb starting; args=" + args.Length + "; log=" + BrowserLog.FilePath);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try { Application.Run(new MainForm(args)); }
            catch (Exception ex) { BrowserLog.Write("fatal", "Unhandled application exception", ex); throw; }
            finally { BrowserLog.Write("shutdown", "QWeb stopped"); }
        }
    }
}
