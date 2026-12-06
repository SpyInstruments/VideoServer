using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml;
using Interfaces;

namespace Onvif
{
    // built in code (AddRow / AddHint in the constructor): open as code, not in the designer
    [System.ComponentModel.DesignerCategory("Code")]
    public class SetupPage : CameraSetupPageBase
    {
        readonly Button btFind = new Button { Text = Interfaces.L.T("Знайти камери"), AutoSize = true };
        readonly ComboBox cbFound = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 250 };
        readonly TextBox tbAddress = new TextBox();
        readonly TextBox tbLogin = new TextBox { Text = "admin" };
        readonly TextBox tbPassword = new TextBox { UseSystemPasswordChar = true };
        readonly Button btConnect = new Button { Text = Interfaces.L.T("Підключитися"), AutoSize = true };
        readonly ComboBox cbProfile = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        readonly ComboBox cbMode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
        readonly CheckBox cbxReplaceHost = new CheckBox { Text = Interfaces.L.T("Підставляти IP з адреси (камера за NAT)"), AutoSize = true };
        readonly Label lbStatus;
        readonly Label lbUrl;

        public SetupPage() : base(OnvifCamera.TypeName)
        {
            AddRow(Interfaces.L.T("Пошук у мережі:"), Inline(btFind, cbFound), false);
            AddRow(Interfaces.L.T("Адреса камери:"), tbAddress);
            AddHint(Interfaces.L.T("IP, IP:порт або адреса сервісу (http://IP/onvif/device_service)."));
            AddRow(Interfaces.L.T("Логін:"), tbLogin);
            AddRow(Interfaces.L.T("Пароль:"), tbPassword);
            AddRow("", btConnect, false);
            lbStatus = AddHint(Interfaces.L.T("Натисніть «Підключитися», щоб отримати профілі камери."));
            AddRow(Interfaces.L.T("Профіль:"), cbProfile);
            cbMode.Items.AddRange(new object[] { OnvifMode.RTSP, OnvifMode.Snapshot });
            cbMode.SelectedIndex = 0;
            AddRow(Interfaces.L.T("Підключення:"), cbMode, false);
            AddRow("", cbxReplaceHost, false);
            lbUrl = AddHint("");
            AddCommonRows();

            btFind.Click += async (s, e) => await FindAsync();
            btConnect.Click += async (s, e) => await ConnectAsync();
            cbFound.SelectedIndexChanged += (s, e) =>
            {
                if (cbFound.SelectedItem is DiscoveredDevice d)
                    tbAddress.Text = d.Address;
            };
            StateChanged += (s, e) => UpdateUrl();
        }

        OnvifMode Mode => cbMode.SelectedItem is OnvifMode m ? m : OnvifMode.RTSP;
        OnvifProfile Profile => cbProfile.SelectedItem as OnvifProfile;

        string CurrentUrl()
        {
            OnvifProfile p = Profile;
            return p == null ? "" : OnvifCamera.SourceUrl(Mode, p.StreamUri, p.SnapshotUri, cbxReplaceHost.Checked, tbAddress.Text);
        }

        void UpdateUrl()
        {
            string url = CurrentUrl();
            if (Profile == null)
                lbUrl.Text = "";
            else if (url.Length == 0)
                lbUrl.Text = Mode == OnvifMode.Snapshot
                    ? Interfaces.L.T("Камера не дала адресу знімка для цього профілю.")
                    : Interfaces.L.T("Камера не дала RTSP-адресу для цього профілю.");
            else if (!cbxReplaceHost.Checked && HostDiffers(url))
                lbUrl.Text = url + Interfaces.L.T("\nIP у цій адресі інший, ніж у камери. Якщо відео не з'явиться, увімкніть «Підставляти IP».");
            else
                lbUrl.Text = url;
        }

        bool HostDiffers(string url)
        {
            try
            {
                return Uri.TryCreate(url, UriKind.Absolute, out Uri u) &&
                       !String.Equals(u.Host, OnvifClient.DeviceServiceUri(tbAddress.Text).Host, StringComparison.OrdinalIgnoreCase);
            }
            catch (OnvifException)
            {
                return false;
            }
        }

        async Task FindAsync()
        {
            btFind.Enabled = false;
            lbStatus.Text = Interfaces.L.T("Пошук камер у локальній мережі...");
            try
            {
                List<DiscoveredDevice> devices = await Task.Run(() => OnvifDiscovery.Probe());
                cbFound.Items.Clear();
                cbFound.Items.AddRange(devices.Cast<object>().ToArray());
                lbStatus.Text = devices.Count == 0
                    ? Interfaces.L.T("Камер не знайдено. Перевірте, що ONVIF увімкнено в камері, або введіть адресу вручну.")
                    : String.Format(Interfaces.L.T("Знайдено: {0}. Виберіть камеру у списку."), devices.Count);
                if (devices.Count > 0)
                {
                    cbFound.DroppedDown = devices.Count > 1;
                    if (devices.Count == 1)
                        cbFound.SelectedIndex = 0;
                }
            }
            catch (Exception ex)
            {
                lbStatus.Text = Interfaces.L.T("Помилка пошуку: ") + ex.Message;
            }
            finally
            {
                btFind.Enabled = true;
            }
        }

        async Task ConnectAsync()
        {
            string address = tbAddress.Text, login = tbLogin.Text, password = tbPassword.Text;
            btConnect.Enabled = false;
            lbStatus.Text = Interfaces.L.T("Підключення...");
            try
            {
                var result = await Task.Run(() =>
                {
                    var client = new OnvifClient(address, login, password);
                    client.SyncClock();
                    OnvifDeviceInfo info = client.GetDeviceInformation();
                    List<OnvifProfile> profiles = client.GetProfiles();
                    return Tuple.Create(info, profiles);
                });

                string selectedToken = Profile?.Token;
                cbProfile.Items.Clear();
                cbProfile.Items.AddRange(result.Item2.Cast<object>().ToArray());
                int index = result.Item2.FindIndex(p => p.Token == selectedToken);
                cbProfile.SelectedIndex = index >= 0 ? index : 0;

                lbStatus.Text = String.Format(Interfaces.L.T("{0}. Профілів: {1}."), result.Item1, result.Item2.Count);
                if (String.IsNullOrWhiteSpace(tbName.Text))
                    tbName.Text = String.IsNullOrEmpty(result.Item1.Model) ? OnvifClient.DeviceServiceUri(address).Host : result.Item1.Model;
            }
            catch (OnvifException ex)
            {
                lbStatus.Text = ex.Message;
            }
            catch (Exception ex)
            {
                lbStatus.Text = Interfaces.L.T("Помилка: ") + ex.Message;
            }
            finally
            {
                btConnect.Enabled = true;
                UpdateUrl();
            }
        }

        public override void Display()
        {
            tbAddress.Focus();
            tbAddress.SelectionStart = tbAddress.TextLength;
        }

        protected override string SourceXml()
        {
            OnvifProfile p = Profile ?? new OnvifProfile();
            OnvifMode mode = Mode;
            return Tag("Url", tbAddress.Text.Trim()) +
                   Tag("Login", tbLogin.Text) +
                   Tag("Password", tbPassword.Text) +
                   Tag("SourceType", mode == OnvifMode.Snapshot ? SourceTypes.JPEG : SourceTypes.RTSP) +
                   Tag("OnvifMode", mode) +
                   Tag("ProfileToken", p.Token) +
                   Tag("ProfileName", p.ToString()) +
                   Tag("StreamUri", p.StreamUri) +
                   Tag("SnapshotUri", p.SnapshotUri) +
                   Tag("ReplaceHost", cbxReplaceHost.Checked);
        }

        protected override void LoadSource(XmlNode node)
        {
            tbAddress.Text = ReadText(node, "Url");
            tbLogin.Text = ReadText(node, "Login");
            tbPassword.Text = ReadText(node, "Password");
            cbMode.SelectedItem = OnvifCamera.ParseMode(ReadText(node, "OnvifMode"));
            cbxReplaceHost.Checked = bool.TryParse(ReadText(node, "ReplaceHost"), out bool replace) && replace;

            // the saved profile, without asking the camera; "Підключитися" refreshes the list
            cbProfile.Items.Clear();
            string token = ReadText(node, "ProfileToken");
            if (token.Length > 0 || ReadText(node, "StreamUri").Length > 0)
            {
                cbProfile.Items.Add(new SavedProfile(ReadText(node, "ProfileName"))
                {
                    Token = token,
                    StreamUri = ReadText(node, "StreamUri"),
                    SnapshotUri = ReadText(node, "SnapshotUri"),
                });
                cbProfile.SelectedIndex = 0;
            }
            lbStatus.Text = Interfaces.L.T("Натисніть «Підключитися», щоб оновити профілі камери.");
            UpdateUrl();
        }

        protected override void ApplySource(ISourceAdaptee camera)
        {
            camera.SourcePath = tbAddress.Text.Trim();
            camera.Login = tbLogin.Text;
            camera.Password = tbPassword.Text;

            if (camera is OnvifCamera onvif)
            {
                OnvifProfile p = Profile;
                onvif.Mode = Mode;
                onvif.StreamUri = p?.StreamUri ?? "";
                onvif.SnapshotUri = p?.SnapshotUri ?? "";
                onvif.ReplaceHost = cbxReplaceHost.Checked;
            }
        }

        /// <summary>
        /// Profile restored from the camera's XML: shows the saved caption
        /// </summary>
        sealed class SavedProfile : OnvifProfile
        {
            readonly string caption;
            public SavedProfile(string caption) { this.caption = caption; }
            public override string ToString() => String.IsNullOrEmpty(caption) ? Token : caption;
        }
    }
}
