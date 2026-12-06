using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

namespace VideoServer.UserInterface
{
    public partial class SettingForm : Form
    {
        public delegate void SettingUpdate(object sender, string path);

        public event SettingUpdate OnSaveSettingFile;

        public event SettingUpdate OnLoadSettingFile;

        /// <summary>
        /// Add cameras from file to current settings (merge, not replace)
        /// </summary>
        public event SettingUpdate OnAddSettingFile;

        public SettingForm()
        {
            InitializeComponent();
            AddLanguageGroup();
            Interfaces.L.Apply(this);
            Interfaces.Settings.LoadFromRegistry();
            GetDisks();

            dtbDetectionLevel.Value = Interfaces.Settings.AlarmLevel;

            tbPath.Text = Interfaces.Settings.GlobalPath;
            cbxGlobalPath.Checked = Interfaces.Settings.GlobalPathEnabled;
            try
            {
                cbDisk.SelectedItem = Interfaces.Settings.GlobalDisk;
            }
            catch (Exception ex)
            {
                Interfaces.Settings.GlobalPathEnabled = false;
                cbxGlobalPath.Checked = Interfaces.Settings.GlobalPathEnabled;
            }
        }

        /// <summary>
        /// Interface language (applied at the next start)
        /// </summary>
        void AddLanguageGroup()
        {
            var group = new GroupBox
            {
                Text = "Мова інтерфейсу",
                Location = new System.Drawing.Point(gbCamers.Left, gbCamers.Bottom + 10),
                Size = new System.Drawing.Size(gbCamers.Width, gbCamers.Height),
            };
            var label = new Label { Text = "Мова:", AutoSize = true, Location = new System.Drawing.Point(lbDetectionLevel.Left, lbDetectionLevel.Top) };
            var combo = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Location = new System.Drawing.Point(cbDisk.Left, btSetDetectionLevel.Top),
                Width = 200,
            };
            var note = new Label
            {
                AutoSize = true,
                ForeColor = System.Drawing.SystemColors.GrayText,
                Location = new System.Drawing.Point(combo.Right + 15, lbDetectionLevel.Top),
            };

            string current = Interfaces.L.Language;
            foreach (var language in Interfaces.L.Languages)
            {
                int i = combo.Items.Add(language.Value);
                if (language.Key == current)
                    combo.SelectedIndex = i;
            }
            combo.SelectedIndexChanged += (s, e) =>
            {
                string code = Interfaces.L.Languages[combo.SelectedIndex].Key;
                Interfaces.Settings.SaveLanguage(code);
                // the note in the chosen language, the rest of the form changes after restart
                note.Text = code == current ? "" : code == Interfaces.L.English
                    ? "The language will change after the program restarts."
                    : "Мова зміниться після перезапуску програми.";
            };

            group.Controls.Add(label);
            group.Controls.Add(combo);
            group.Controls.Add(note);
            Controls.Add(group);
            ClientSize = new System.Drawing.Size(ClientSize.Width, group.Bottom + (ClientSize.Height - gbCamers.Bottom));
        }

        void GetDisks()
        {
            DriveInfo[] drives = DriveInfo.GetDrives();
            cbDisk.Items.Clear();
            foreach (DriveInfo drive in drives)
            {
                LogAdd(Interfaces.L.T("Диск: {0}", drive.Name) + "\n");
                LogAdd(Interfaces.L.T("Тип: {0}", drive.DriveType) + "\n");
                cbDisk.Items.Add( drive.Name );

                if (drive.IsReady)
                {
                    LogAdd(Interfaces.L.T("Мітка: {0}", drive.VolumeLabel) + "\n");
                    LogAdd(Interfaces.L.T("Файлова система: {0}", drive.DriveFormat) + "\n");
                    LogAdd(Interfaces.L.T("Вільно: {0} ГБ", drive.AvailableFreeSpace / (1024 * 1024 * 1024)) + "\n");
                    LogAdd(Interfaces.L.T("Загальний розмір: {0} ГБ", drive.TotalSize / (1024 * 1024 * 1024)) + "\n");
                }
                LogAdd("\n");
            }
            cbDisk.SelectedIndex = 0;
        }

        private void SettingForm_Load(object sender, EventArgs e)
        {
            try
            {

            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }

        private void btSetDetectionLevel_Click(object sender, EventArgs e)
        {
            try
            {
                Interfaces.Settings.AlarmLevel = (double)(dtbDetectionLevel.Value);
                Interfaces.Settings.SaveToRegistry(true);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }

        private void cbxGlobalPath_CheckedChanged(object sender, EventArgs e)
        {
            try
            {
                cbDisk.Enabled = cbxGlobalPath.Checked;
                tbPath.Enabled = cbxGlobalPath.Checked;
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }

        private void btSetDiskPath_Click(object sender, EventArgs e)
        {
            try
            {
                Interfaces.Settings.GlobalPathEnabled = true;
                Interfaces.Settings.GlobalDisk = cbDisk.SelectedItem.ToString();
                Interfaces.Settings.GlobalPath = tbPath.Text;
                Interfaces.Settings.SaveToRegistry(false);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }

        #region Debug log
        private const int log_size = 10000;
        StringBuilder _strLog = new StringBuilder();
        private void LogAdd(String log)
        {
            if (this.InvokeRequired)
            {
                this.Invoke(new Action(() => LogAdd(log)));
            }
            else
            {
                //_strLog.Append(String.Format("[{0}] {1} \n", DateTime.Now.ToString("mm-ss:fff") , log.Replace('\n',' ')));
                log = log.Replace('\0', ' ');
                _strLog.Append(log);
                if (_strLog.Length > log_size)
                {
                    _strLog.Clear();
                }
                rtbDiskInfo.Text = _strLog.ToString();
                rtbDiskInfo.ScrollToCaret();
            }
        }

        private void LogClear()
        {
            _strLog.Clear();
            rtbDiskInfo.Text = _strLog.ToString();
        }
        #endregion

        #region Settting file
        private void btLoad_Click(object sender, EventArgs e)
        {
            try
            {
                OpenFileDialog ofd = new OpenFileDialog();
                ofd.Filter = "XML files (*.xml)|*.xml";
                if (ofd.ShowDialog() == DialogResult.OK)
                {
                    this?.OnLoadSettingFile(this, ofd.FileName);
                    tbSettingFile.Text = ofd.FileName;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }
        private void btAddXmlCameras_Click(object sender, EventArgs e)
        {
            try
            {
                OpenFileDialog ofd = new OpenFileDialog();
                ofd.Filter = "XML files (*.xml)|*.xml";
                ofd.Title = Interfaces.L.T("Додати камери з файлу");
                if (ofd.ShowDialog() == DialogResult.OK)
                {
                    OnAddSettingFile?.Invoke(this, ofd.FileName);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }
        private void btSave_Click(object sender, EventArgs e)
        {
            try
            {
                SaveFileDialog sfd = new SaveFileDialog();
                sfd.Filter = "XML files (*.xml)|*.xml";
                if (sfd.ShowDialog() == DialogResult.OK)
                {
                    this?.OnSaveSettingFile(this, sfd.FileName);
                    tbSettingFile.Text = sfd.FileName;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }
        #endregion


    }
}
