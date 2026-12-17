using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Text;
using System.Windows.Forms;

namespace VideoServer.UserInterface
{
    public partial class AboutForm : Form
    {
        public AboutForm()
        {
            InitializeComponent();
            Interfaces.L.Apply(this);

            // AssemblyFileVersion of VideoServer.exe, without the last number (1.5.0.0 -> 1.5.0)
            var file = System.Diagnostics.FileVersionInfo.GetVersionInfo(typeof(AboutForm).Assembly.Location);
            string version = file.FileMajorPart + "." + file.FileMinorPart + "." + file.FileBuildPart;
            lbAuthors.Text = "VideoServer\n" + Interfaces.L.T("Версія {0}", version) + "\n\n" + lbAuthors.Text;
        }

        private void btOk_Click(object sender, EventArgs e)
        {
            this.Close();
        }
    }
}
