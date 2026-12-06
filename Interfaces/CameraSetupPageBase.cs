using System;
using System.Globalization;
using System.Linq;
using System.Security;
using System.Windows.Forms;
using System.Xml;

namespace Interfaces
{
    /// <summary>
    /// Setup page with the settings every camera has (name, description, recording, motion, YOLO, geolocation).
    /// A plugin derives from it, adds its own rows with AddRow() in its constructor, then calls AddCommonRows().
    /// Builds the layout in code and escapes the XML it writes.
    /// </summary>
    [System.ComponentModel.DesignerCategory("Code")]
    public class CameraSetupPageBase : UserControl, ISetupPage
    {
        static readonly string[] YoloObjects = { "car", "bus", "truck", "train", "human", "bicecle" };

        readonly string cameraType;
        protected readonly TableLayoutPanel Grid;

        protected readonly TextBox tbName = new TextBox();
        readonly RichTextBox rtbDescription = new RichTextBox { Height = 44 };
        readonly CheckBox cbxSave = new CheckBox { Text = Interfaces.L.T("Зберігати потік у файл"), AutoSize = true };
        readonly CheckBox cbxSaveMoving = new CheckBox { Text = Interfaces.L.T("Зберігати тільки рух"), AutoSize = true, Enabled = false };
        readonly TextBox tbPath = new TextBox { Enabled = false };
        readonly Button btSelectPath = new Button { Text = "...", Width = 32, Enabled = false };
        readonly CheckBox cbxUseYOLO = new CheckBox { Text = Interfaces.L.T("Розпізнавати об'єкти (YOLO)"), AutoSize = true, Enabled = false };
        readonly CheckedListBox clbxObjectsYOLO = new CheckedListBox { Height = 64, Enabled = false, CheckOnClick = true };
        readonly TextBox tbLatitude = new TextBox { Width = 90 };
        readonly TextBox tbLongitude = new TextBox { Width = 90 };

        /// <summary>
        /// for the designer only
        /// </summary>
        public CameraSetupPageBase() : this("")
        {
        }

        public CameraSetupPageBase(string cameraType)
        {
            this.cameraType = cameraType;
            AutoScroll = true;

            Grid = new TableLayoutPanel
            {
                ColumnCount = 2,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Top,
                Padding = new Padding(8, 8, 8, 4),
            };
            Grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
            Grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Controls.Add(Grid);

            AddRow(Interfaces.L.T("Назва:"), tbName);
        }

        #region Layout helpers

        /// <summary>
        /// Add a "label: control" row. The control stretches to the column width unless it has a fixed Width
        /// set and stretch is false. Changes of TextBox / ComboBox / CheckBox / NumericUpDown raise StateChanged
        /// </summary>
        protected T AddRow<T>(string label, T control, bool stretch = true) where T : Control
        {
            int row = Grid.RowCount++;
            Grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            if (label != null)
                Grid.Controls.Add(new Label
                {
                    Text = label,
                    AutoSize = true,
                    Anchor = AnchorStyles.Left,
                    Margin = new Padding(3, 6, 3, 3),
                }, 0, row);

            if (stretch)
                control.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            Grid.Controls.Add(control, 1, row);

            WatchChanges(control);
            return control;
        }

        /// <summary>
        /// Grey hint text under a row
        /// </summary>
        protected Label AddHint(string text)
        {
            var hint = new Label
            {
                Text = text,
                AutoSize = true,
                UseMnemonic = false,    // URLs contain '&'
                MaximumSize = new System.Drawing.Size(360, 0),
                ForeColor = System.Drawing.Color.FromArgb(48, 48, 48),   // readable on the grey form background
                Font = new System.Drawing.Font(System.Drawing.SystemFonts.DefaultFont, System.Drawing.FontStyle.Italic),
                Margin = new Padding(3, 0, 3, 6),
            };
            return AddRow(null, hint, false);
        }

        void WatchChanges(Control control)
        {
            if (control is TextBoxBase tb) tb.TextChanged += (s, e) => OnStateChanged();
            else if (control is ComboBox cb) cb.TextChanged += (s, e) => OnStateChanged();   // selection and typed text
            else if (control is CheckBox chk) chk.CheckedChanged += (s, e) => OnStateChanged();
            else if (control is NumericUpDown nud) nud.ValueChanged += (s, e) => OnStateChanged();

            foreach (Control child in control.Controls)
                WatchChanges(child);
        }

        /// <summary>
        /// Several controls in one row (e.g. a text box and a button)
        /// </summary>
        protected static Panel Inline(params Control[] controls)
        {
            var panel = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = false,
                Margin = new Padding(0),
            };
            panel.Controls.AddRange(controls);
            return panel;
        }

        /// <summary>
        /// Append the rows every camera has. Call at the end of the derived constructor
        /// </summary>
        protected void AddCommonRows()
        {
            AddRow(Interfaces.L.T("Опис:"), rtbDescription);

            AddRow("", cbxSave, false);
            tbPath.Width = 230;
            AddRow(Interfaces.L.T("Папка:"), Inline(tbPath, btSelectPath), false);
            AddRow("", cbxSaveMoving, false);
            AddRow("", cbxUseYOLO, false);
            clbxObjectsYOLO.Items.AddRange(YoloObjects);
            clbxObjectsYOLO.Width = 140;
            AddRow(Interfaces.L.T("Об'єкти:"), clbxObjectsYOLO, false);
            clbxObjectsYOLO.ItemCheck += (s, e) => BeginInvokeIfCreated(OnStateChanged);

            AddRow(Interfaces.L.T("Широта / довгота:"), Inline(tbLatitude, tbLongitude), false);

            btSelectPath.Click += (s, e) =>
            {
                using (var dialog = new FolderBrowserDialog { SelectedPath = tbPath.Text })
                    if (dialog.ShowDialog(FindForm()) == DialogResult.OK)
                        tbPath.Text = dialog.SelectedPath;
            };

            cbxSave.CheckedChanged += (s, e) =>
            {
                bool on = cbxSave.Checked;
                tbPath.Enabled = btSelectPath.Enabled = cbxSaveMoving.Enabled = cbxUseYOLO.Enabled = on;
                if (!on)
                {
                    cbxSaveMoving.Checked = false;
                    cbxUseYOLO.Checked = false;
                }
            };
            // motion and YOLO are alternatives (see SourceFormater pipelines)
            cbxSaveMoving.CheckedChanged += (s, e) => { if (cbxSaveMoving.Checked) cbxUseYOLO.Checked = false; };
            cbxUseYOLO.CheckedChanged += (s, e) =>
            {
                clbxObjectsYOLO.Enabled = cbxUseYOLO.Checked;
                if (cbxUseYOLO.Checked) cbxSaveMoving.Checked = false;
            };
        }

        void BeginInvokeIfCreated(Action action)
        {
            // ItemCheck fires before the item state changes
            if (IsHandleCreated) BeginInvoke(action);
            else action();
        }

        #endregion

        #region For the derived page

        /// <summary>
        /// Plugin-specific XML (use Tag() to escape values)
        /// </summary>
        protected virtual string SourceXml()
        {
            return "";
        }

        /// <summary>
        /// Fill plugin-specific controls from a saved camera node
        /// </summary>
        protected virtual void LoadSource(XmlNode node)
        {
        }

        /// <summary>
        /// Copy plugin-specific controls to the camera (used by preview)
        /// </summary>
        protected virtual void ApplySource(ISourceAdaptee camera)
        {
        }

        protected void OnStateChanged()
        {
            StateChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// &lt;name&gt;escaped value&lt;/name&gt;
        /// </summary>
        protected static string Tag(string name, object value)
        {
            string text = value is bool b ? b.ToString()
                        : Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
            return "<" + name + ">" + SecurityElement.Escape(text) + "</" + name + ">";
        }

        protected static string ReadText(XmlNode node, string name, string defaultValue = "")
        {
            return node.SelectSingleNode(name)?.InnerText ?? defaultValue;
        }

        protected static int ReadInt(XmlNode node, string name, int defaultValue)
        {
            return int.TryParse(ReadText(node, name), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v)
                ? v : defaultValue;
        }

        static bool ReadBool(XmlNode node, string name)
        {
            return bool.TryParse(ReadText(node, name), out bool v) && v;
        }

        #endregion

        #region ISetupPage

        public event EventHandler StateChanged;

        public virtual void Display()
        {
            tbName.Focus();
        }

        public void GetConfiguration(ref XmlNode node)
        {
            string[] yolo = clbxObjectsYOLO.CheckedItems.Cast<object>().Select(o => o.ToString()).ToArray();

            node.InnerXml =
                Tag("CameraName", tbName.Text) +
                Tag("CameraType", cameraType) +
                Tag("CameraDescription", rtbDescription.Text) +
                Tag("SaveToFile", cbxSave.Checked) +
                Tag("MoviDetect", cbxSaveMoving.Checked) +
                Tag("FileDirectoryPath", tbPath.Text) +
                Tag("UseYOLO", cbxUseYOLO.Checked) +
                Tag("ObjectsYOLO", String.Join(";", yolo)) +
                SourceXml() +
                GeolocationXml();
        }

        string GeolocationXml()
        {
            double? lat = CameraAdapter.ParseCoordinate(tbLatitude.Text);
            double? lon = CameraAdapter.ParseCoordinate(tbLongitude.Text);
            if (lat == null || lon == null || lat < -90 || lat > 90 || lon < -180 || lon > 180)
                return "";

            var ci = CultureInfo.InvariantCulture;
            return "<Geolocation>" +
                   Tag("Latitude", lat.Value.ToString("0.######", ci)) +
                   Tag("Longitude", lon.Value.ToString("0.######", ci)) +
                   "</Geolocation>";
        }

        public void SetConfiguration(XmlNode node)
        {
            tbName.Text = ReadText(node, "CameraName");
            rtbDescription.Text = ReadText(node, "CameraDescription");
            cbxSave.Checked = ReadBool(node, "SaveToFile");
            tbPath.Text = ReadText(node, "FileDirectoryPath");
            cbxSaveMoving.Checked = ReadBool(node, "MoviDetect");
            cbxUseYOLO.Checked = ReadBool(node, "UseYOLO");

            string[] yolo = ReadText(node, "ObjectsYOLO").Split(';');
            for (int i = 0; i < clbxObjectsYOLO.Items.Count; i++)
                clbxObjectsYOLO.SetItemChecked(i, yolo.Contains(clbxObjectsYOLO.Items[i].ToString()));

            tbLatitude.Text = ReadText(node, "Geolocation/Latitude");
            tbLongitude.Text = ReadText(node, "Geolocation/Longitude");

            LoadSource(node);
        }

        #endregion

        /// <summary>
        /// Copy the page to the camera (the plugin calls it on StateChanged; preview reads the camera)
        /// </summary>
        public void Update(ISourceAdaptee camera)
        {
            camera.CameraName = tbName.Text;
            camera.CameraDescription = rtbDescription.Text;
            camera.SaveToFile = cbxSave.Checked;
            camera.MoviDetect = cbxSaveMoving.Checked;
            camera.FileDirectoryPath = tbPath.Text;
            camera.YoloEnabled = cbxUseYOLO.Checked;
            camera.YoloTargets = clbxObjectsYOLO.CheckedItems.Cast<object>().Select(o => o.ToString()).ToArray();
            ApplySource(camera);
        }
    }
}
