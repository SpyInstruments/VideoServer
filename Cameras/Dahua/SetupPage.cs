using System;
using System.Linq;
using System.Windows.Forms;
using System.Xml;
using Interfaces;

namespace Dahua
{
    // built in code (AddRow / AddHint in the constructor): open as code, not in the designer
    [System.ComponentModel.DesignerCategory("Code")]
    public class SetupPage : CameraSetupPageBase
    {
        readonly TextBox tbHost = new TextBox();
        readonly TextBox tbLogin = new TextBox { Text = "admin" };
        readonly TextBox tbPassword = new TextBox { UseSystemPasswordChar = true };
        readonly ComboBox cbMode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
        readonly NumericUpDown nudPort = new NumericUpDown { Minimum = 0, Maximum = 65535, Width = 80 };
        readonly NumericUpDown nudChannel = new NumericUpDown { Minimum = 1, Maximum = 256, Value = 1, Width = 80 };
        readonly ComboBox cbStream = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
        readonly Label lbUrl;
        readonly Label lbHint;

        public SetupPage() : base(DahuaCamera.TypeName)
        {
            AddRow(Interfaces.L.T("IP-адреса:"), tbHost);
            AddRow(Interfaces.L.T("Логін:"), tbLogin);
            AddRow(Interfaces.L.T("Пароль:"), tbPassword);
            cbMode.Items.AddRange(DahuaCamera.AvailableModes.Cast<object>().ToArray());
            AddRow(Interfaces.L.T("Підключення:"), cbMode, false);
            AddRow(Interfaces.L.T("Порт (0 - типовий):"), nudPort, false);
            AddRow(Interfaces.L.T("Канал:"), nudChannel, false);
            cbStream.Items.AddRange(new object[] { Interfaces.L.T("Основний (main)"), Interfaces.L.T("Додатковий (sub)") });
            AddRow(Interfaces.L.T("Потік:"), cbStream, false);
            lbUrl = AddHint("");
            lbHint = AddHint("");
            AddCommonRows();

            cbMode.SelectedIndex = 0;
            cbStream.SelectedIndex = 0;
            StateChanged += (s, e) => UpdateHints();
            UpdateHints();
        }

        DahuaMode Mode => cbMode.SelectedItem is DahuaMode m ? m : DahuaMode.RTSP;

        void UpdateHints()
        {
            int port = (int)nudPort.Value;
            lbUrl.Text = DahuaCamera.BuildUrl(Mode, tbHost.Text, port, (int)nudChannel.Value, cbStream.SelectedIndex == 1 ? 1 : 0);

            switch (Mode)
            {
                case DahuaMode.RTSP:
                    lbHint.Text = Interfaces.L.T("RTSP через VLC (TCP). Підходить для більшості камер і реєстраторів Dahua.");
                    break;
                case DahuaMode.MJPEG:
                    lbHint.Text = Interfaces.L.T("У камері для вибраного потоку має бути кодування MJPEG (зазвичай додатковий потік).");
                    break;
                case DahuaMode.Snapshot:
                    lbHint.Text = Interfaces.L.T("Кадр за кадром через snapshot.cgi: працює майже завжди, але повільно.");
                    break;
                case DahuaMode.NetSDK:
                    lbHint.Text = Interfaces.L.T("Протокол Dahua (порт 37777), як у веб-плагіні. Лише Debug-збірка. ") +
                                  Interfaces.L.T("Потрібні DLL з Dahua NetSDK (dhnetsdk.dll, dhplay.dll тощо) у папці програми, ") +
                                  Interfaces.L.T("у підпапці DahuaSDK або в папці зі змінної DAHUA_NETSDK_DIR.");
                    break;
            }
        }

        public override void Display()
        {
            tbHost.Focus();
            tbHost.SelectionStart = tbHost.TextLength;
        }

        protected override string SourceXml()
        {
            DahuaMode mode = Mode;
            return Tag("Url", tbHost.Text.Trim()) +
                   Tag("Login", tbLogin.Text) +
                   Tag("Password", tbPassword.Text) +
                   Tag("SourceType", DahuaCamera.SourceTypeOf(mode)) +
                   Tag("DahuaMode", mode) +
                   Tag("Port", (int)nudPort.Value) +
                   Tag("Channel", (int)nudChannel.Value) +
                   Tag("Subtype", cbStream.SelectedIndex == 1 ? 1 : 0);
        }

        protected override void LoadSource(XmlNode node)
        {
            tbHost.Text = ReadText(node, "Url");
            tbLogin.Text = ReadText(node, "Login");
            tbPassword.Text = ReadText(node, "Password");

            DahuaCamera.Settings s = DahuaCamera.Settings.Read(node);
            // a NetSDK camera opened in a Release build: show the first mode, the user picks another
            int index = cbMode.Items.IndexOf(s.Mode);
            cbMode.SelectedIndex = index >= 0 ? index : 0;
            nudPort.Value = Math.Min(Math.Max(s.Port, 0), 65535);
            nudChannel.Value = Math.Min(Math.Max(s.Channel, 1), 256);
            cbStream.SelectedIndex = s.Subtype == 1 ? 1 : 0;
        }

        protected override void ApplySource(ISourceAdaptee camera)
        {
            camera.SourcePath = tbHost.Text.Trim();
            camera.Login = tbLogin.Text;
            camera.Password = tbPassword.Text;

            if (camera is DahuaCamera dahua)
            {
                dahua.Mode = Mode;
                dahua.Port = (int)nudPort.Value;
                dahua.Channel = (int)nudChannel.Value;
                dahua.Subtype = cbStream.SelectedIndex == 1 ? 1 : 0;
            }
        }
    }
}
