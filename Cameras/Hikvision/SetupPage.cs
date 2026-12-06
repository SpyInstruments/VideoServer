using System;
using System.Linq;
using System.Windows.Forms;
using System.Xml;
using Interfaces;

namespace Hikvision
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

        public SetupPage() : base(HikvisionCamera.TypeName)
        {
            AddRow(Interfaces.L.T("IP-адреса:"), tbHost);
            AddRow(Interfaces.L.T("Логін:"), tbLogin);
            AddRow(Interfaces.L.T("Пароль:"), tbPassword);
            cbMode.Items.AddRange(new object[] { HikvisionMode.RTSP, HikvisionMode.MJPEG, HikvisionMode.Snapshot });
            AddRow(Interfaces.L.T("Підключення:"), cbMode, false);
            AddRow(Interfaces.L.T("Порт (0 - типовий):"), nudPort, false);
            AddRow(Interfaces.L.T("Канал:"), nudChannel, false);
            cbStream.Items.AddRange(new object[] { Interfaces.L.T("Основний (main)"), Interfaces.L.T("Додатковий (sub)"), Interfaces.L.T("Третій") });
            AddRow(Interfaces.L.T("Потік:"), cbStream, false);
            lbUrl = AddHint("");
            lbHint = AddHint("");
            AddCommonRows();

            cbMode.SelectedIndex = 0;
            cbStream.SelectedIndex = 0;
            StateChanged += (s, e) => UpdateHints();
            UpdateHints();
        }

        HikvisionMode Mode => cbMode.SelectedItem is HikvisionMode m ? m : HikvisionMode.RTSP;
        int Stream => cbStream.SelectedIndex + 1;

        void UpdateHints()
        {
            lbUrl.Text = HikvisionCamera.BuildUrl(Mode, tbHost.Text, (int)nudPort.Value, (int)nudChannel.Value, Stream);

            switch (Mode)
            {
                case HikvisionMode.RTSP:
                    lbHint.Text = Interfaces.L.T("RTSP через VLC (TCP). Підходить для камер і реєстраторів Hikvision (на реєстраторі канал - це номер камери).");
                    break;
                case HikvisionMode.MJPEG:
                    lbHint.Text = Interfaces.L.T("MJPEG через ISAPI. Для вибраного потоку в камері має бути кодування MJPEG (зазвичай додатковий потік).");
                    break;
                case HikvisionMode.Snapshot:
                    lbHint.Text = Interfaces.L.T("Кадр за кадром через ISAPI: працює майже завжди, але повільно.");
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
            HikvisionMode mode = Mode;
            return Tag("Url", tbHost.Text.Trim()) +
                   Tag("Login", tbLogin.Text) +
                   Tag("Password", tbPassword.Text) +
                   Tag("SourceType", HikvisionCamera.SourceTypeOf(mode)) +
                   Tag("HikvisionMode", mode) +
                   Tag("Port", (int)nudPort.Value) +
                   Tag("Channel", (int)nudChannel.Value) +
                   Tag("Stream", Stream);
        }

        protected override void LoadSource(XmlNode node)
        {
            tbHost.Text = ReadText(node, "Url");
            tbLogin.Text = ReadText(node, "Login");
            tbPassword.Text = ReadText(node, "Password");

            HikvisionCamera.Settings s = HikvisionCamera.Settings.Read(node);
            cbMode.SelectedItem = s.Mode;
            nudPort.Value = Math.Min(Math.Max(s.Port, 0), 65535);
            nudChannel.Value = Math.Min(Math.Max(s.Channel, 1), 256);
            cbStream.SelectedIndex = s.Stream - 1;
        }

        protected override void ApplySource(ISourceAdaptee camera)
        {
            camera.SourcePath = tbHost.Text.Trim();
            camera.Login = tbLogin.Text;
            camera.Password = tbPassword.Text;

            if (camera is HikvisionCamera hik)
            {
                hik.Mode = Mode;
                hik.Port = (int)nudPort.Value;
                hik.Channel = (int)nudChannel.Value;
                hik.Stream = Stream;
            }
        }
    }
}
