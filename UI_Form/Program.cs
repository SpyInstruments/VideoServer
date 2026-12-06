using System;
using System.Collections.Generic;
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
            Application.Run(new VideoServer.MainForm());
        }
    }

}
