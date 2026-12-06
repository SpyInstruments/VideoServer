using System;
using System.Globalization;
using System.Windows.Forms;
using System.Xml;
using Interfaces;

namespace WebCamera
{
    // built in code (AddRow / AddHint in the constructor): open as code, not in the designer
    [System.ComponentModel.DesignerCategory("Code")]
    public class SetupPage : CameraSetupPageBase
    {
        readonly TextBox tbUrl = new TextBox();
        readonly TextBox tbLogin = new TextBox();
        readonly TextBox tbPassword = new TextBox { UseSystemPasswordChar = true };
        readonly ComboBox cbResolution = new ComboBox { Width = 120 };
        readonly NumericUpDown nudFps = new NumericUpDown { Minimum = 1, Maximum = 25, Value = WebSettings.DefaultFps, Width = 80 };
        readonly TextBox tbSelector = new TextBox();
        readonly NumericUpDown nudReload = new NumericUpDown { Minimum = 0, Maximum = 1440, Width = 80 };

        public SetupPage() : base(WebLinkCamera.TypeName)
        {
            AddRow(Interfaces.L.T("Посилання:"), tbUrl);
            AddHint(Interfaces.L.T("Адреса сторінки з відео, як у браузері (http://... або https://...)."));
            AddRow(Interfaces.L.T("Логін (HTTP):"), tbLogin);
            AddRow(Interfaces.L.T("Пароль (HTTP):"), tbPassword);
            cbResolution.Items.AddRange(new object[] { "640x480", "1024x768", "1280x720", "1920x1080" });
            cbResolution.Text = WebSettings.DefaultResolution;
            AddRow(Interfaces.L.T("Розмір сторінки:"), cbResolution, false);
            AddRow(Interfaces.L.T("Кадрів за секунду:"), nudFps, false);
            AddRow(Interfaces.L.T("Елемент (CSS):"), tbSelector);
            AddHint(Interfaces.L.T("Необов'язково. Наприклад video або #player: у кадр потрапить лише цей елемент сторінки."));
            AddRow(Interfaces.L.T("Оновлювати, хв:"), nudReload, false);
            AddHint(Interfaces.L.T("Перезавантажувати сторінку кожні N хвилин (0 - ні), якщо плеєр на сайті зависає."));
            AddCommonRows();
        }

        public override void Display()
        {
            tbUrl.Focus();
            tbUrl.SelectionStart = tbUrl.TextLength;
        }

        string Resolution()
        {
            return WebSettings.TryParseResolution(cbResolution.Text, out int w, out int h)
                ? w + "x" + h
                : WebSettings.DefaultResolution;
        }

        protected override string SourceXml()
        {
            return Tag("Url", tbUrl.Text.Trim()) +
                   Tag("Login", tbLogin.Text) +
                   Tag("Password", tbPassword.Text) +
                   Tag("SourceType", SourceTypes.EXTERNAL) +
                   Tag("Resolution", Resolution()) +
                   Tag("FrameFrequncy", (int)nudFps.Value) +
                   Tag("Selector", tbSelector.Text.Trim()) +
                   Tag("ReloadMinutes", (int)nudReload.Value);
        }

        protected override void LoadSource(XmlNode node)
        {
            WebSettings s = WebSettings.Read(node);
            tbUrl.Text = s.Url;
            tbLogin.Text = s.Login;
            tbPassword.Text = s.Password;
            cbResolution.Text = s.Width + "x" + s.Height;
            nudFps.Value = Math.Min(Math.Max(s.Fps, 1), 25);
            tbSelector.Text = s.Selector;
            nudReload.Value = Math.Min(s.ReloadMinutes, 1440);
        }

        protected override void ApplySource(ISourceAdaptee camera)
        {
            camera.SourcePath = tbUrl.Text.Trim();
            camera.Login = tbLogin.Text;
            camera.Password = tbPassword.Text;
            camera.Resolution = Resolution();
            camera.FrameFrequncy = ((int)nudFps.Value).ToString(CultureInfo.InvariantCulture);
        }
    }
}
