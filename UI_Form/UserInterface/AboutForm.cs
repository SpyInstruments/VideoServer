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
        }

        private void btOk_Click(object sender, EventArgs e)
        {
            this.Close();
        }
    }
}
