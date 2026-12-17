using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace VideoServer
{
    static class Program
    {
        /// <summary>
        /// The main entry point for the application.
        /// </summary>
        [STAThread]
        static void Main()
        {
            // The program may be hidden in the tray: a second start shows that window
            // instead of running the cameras twice. Copies in other folders are independent.
            string name = "Local\\VideoServer:" + Application.ExecutablePath.ToLowerInvariant().Replace('\\', '/');
            using (var showWindow = new EventWaitHandle(false, EventResetMode.AutoReset, name, out bool first))
            {
                if (first)
                {
                    Run(showWindow);
                }
                else
                {
                    AllowSetForegroundWindow(ASFW_ANY);
                    showWindow.Set();
                }
            }
        }

        const int ASFW_ANY = -1;

        [DllImport("user32.dll")]
        static extern bool AllowSetForegroundWindow(int processId);

        static void Run(EventWaitHandle showWindow)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                Interfaces.L.SetLanguage(Interfaces.Settings.LoadLanguage());
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex.Message);   // stay in Ukrainian
            }

            var form = new VideoServer.MainForm();
            RegisteredWaitHandle wait = null;
            form.Shown += (s, e) => wait = ThreadPool.RegisterWaitForSingleObject(showWindow,
                (state, timeout) => form.BeginInvoke(new Action(form.ShowFromTray)), null, Timeout.Infinite, false);
            form.FormClosed += (s, e) => wait?.Unregister(null);
            Application.Run(form);
        }
    }

}
