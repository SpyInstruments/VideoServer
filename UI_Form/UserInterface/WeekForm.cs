using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Text;
using System.Windows.Forms;

namespace VideoServer.UserInterface
{
    public partial class WeekForm : Form
    {
        public WeekForm()
        {
            InitializeComponent();
            Interfaces.L.Apply(this);
        }
    }
}
