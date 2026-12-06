using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using System.Xml;

namespace Onvif
{
    public class OnvifException : Exception
    {
        public OnvifException(string message, Exception inner = null) : base(message, inner) { }
    }

    /// <summary>
    /// Media profile with the stream / snapshot addresses already resolved
    /// </summary>
    public class OnvifProfile
    {
        public string Token = "";
        public string Name = "";
        public string Encoding = "";
        public int Width, Height;
        public string StreamUri = "";
        public string SnapshotUri = "";

        public override string ToString()
        {
            string size = Width > 0 ? String.Format(" — {0}x{1}", Width, Height) : "";
            string enc = String.IsNullOrEmpty(Encoding) ? "" : " " + Encoding;
            return (String.IsNullOrEmpty(Name) ? Token : Name) + size + enc;
        }
    }

    public class OnvifDeviceInfo
    {
        public string Manufacturer = "", Model = "", Firmware = "", Serial = "";

        public override string ToString()
        {
            return (Manufacturer + " " + Model).Trim() +
                   (String.IsNullOrEmpty(Firmware) ? "" : ", firmware " + Firmware);
        }
    }

    /// <summary>
    /// Minimal ONVIF client (Device + Media ver10, SOAP 1.2): enough to find the RTSP and snapshot addresses.
    /// Authentication: WS-Security UsernameToken (password digest, camera clock) and HTTP Digest / Basic.
    /// </summary>
    public class OnvifClient
    {
        const string NsDevice = "http://www.onvif.org/ver10/device/wsdl";
        const string NsMedia = "http://www.onvif.org/ver10/media/wsdl";
        const string NsSchema = "http://www.onvif.org/ver10/schema";

        readonly Uri deviceUri;
        readonly string login, password;
        TimeSpan clockOffset = TimeSpan.Zero;   // camera UTC - local UTC
        string mediaUri;

        public int TimeoutMs = 7000;

        public OnvifClient(string address, string login, string password)
        {
            deviceUri = DeviceServiceUri(address);
            this.login = login ?? "";
            this.password = password ?? "";
        }

        public Uri DeviceUri => deviceUri;

        /// <summary>
        /// "192.168.1.10", "192.168.1.10:8080" or a full device service URL
        /// </summary>
        public static Uri DeviceServiceUri(string address)
        {
            address = (address ?? "").Trim();
            if (address.Length == 0)
                throw new OnvifException(Interfaces.L.T("Не вказано адресу камери"));
            if (!address.Contains("://"))
                address = "http://" + address.TrimEnd('/') + "/onvif/device_service";
            if (!Uri.TryCreate(address, UriKind.Absolute, out Uri uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                throw new OnvifException(Interfaces.L.T("Невірна адреса: ") + address);
            return uri;
        }

        #region Calls

        /// <summary>
        /// Camera clock (no authentication needed); WS-Security digests are made with it,
        /// so a camera with a wrong clock still accepts the password
        /// </summary>
        public void SyncClock()
        {
            try
            {
                XmlDocument doc = Call(deviceUri.ToString(), "<GetSystemDateAndTime xmlns=\"" + NsDevice + "\"/>", false);
                XmlNode utc = doc.SelectSingleNode("//*[local-name()='UTCDateTime']");
                if (utc == null)
                    return;
                int I(string name) => int.Parse(utc.SelectSingleNode(".//*[local-name()='" + name + "']").InnerText, CultureInfo.InvariantCulture);
                var camera = new DateTime(I("Year"), I("Month"), I("Day"), I("Hour"), I("Minute"), I("Second"), DateTimeKind.Utc);
                clockOffset = camera - DateTime.UtcNow;
            }
            catch (Exception ex)
            {
                // not fatal: the local clock is used
                Console.WriteLine("ONVIF GetSystemDateAndTime: " + ex.Message);
            }
        }

        public OnvifDeviceInfo GetDeviceInformation()
        {
            XmlDocument doc = Call(deviceUri.ToString(), "<GetDeviceInformation xmlns=\"" + NsDevice + "\"/>", true);
            return new OnvifDeviceInfo
            {
                Manufacturer = Value(doc, "Manufacturer"),
                Model = Value(doc, "Model"),
                Firmware = Value(doc, "FirmwareVersion"),
                Serial = Value(doc, "SerialNumber"),
            };
        }

        /// <summary>
        /// Address of the Media service: GetCapabilities, then GetServices, then the device address itself
        /// </summary>
        public string GetMediaServiceUri()
        {
            if (mediaUri != null)
                return mediaUri;

            try
            {
                XmlDocument doc = Call(deviceUri.ToString(),
                    "<GetCapabilities xmlns=\"" + NsDevice + "\"><Category>Media</Category></GetCapabilities>", true);
                string xaddr = doc.SelectSingleNode("//*[local-name()='Media']/*[local-name()='XAddr']")?.InnerText;
                if (!String.IsNullOrWhiteSpace(xaddr))
                    return mediaUri = FixServiceHost(xaddr.Trim());
            }
            catch (OnvifException ex) when (!ex.Message.StartsWith(AuthError))
            {
                Console.WriteLine("ONVIF GetCapabilities: " + ex.Message);
            }

            try
            {
                XmlDocument doc = Call(deviceUri.ToString(),
                    "<GetServices xmlns=\"" + NsDevice + "\"><IncludeCapability>false</IncludeCapability></GetServices>", true);
                foreach (XmlNode service in doc.SelectNodes("//*[local-name()='Service']"))
                {
                    if (Value(service, "Namespace") == NsMedia)
                    {
                        string xaddr = Value(service, "XAddr");
                        if (!String.IsNullOrWhiteSpace(xaddr))
                            return mediaUri = FixServiceHost(xaddr.Trim());
                    }
                }
            }
            catch (OnvifException ex) when (!ex.Message.StartsWith(AuthError))
            {
                Console.WriteLine("ONVIF GetServices: " + ex.Message);
            }

            return mediaUri = deviceUri.ToString();
        }

        /// <summary>
        /// Profiles with their RTSP and snapshot addresses
        /// </summary>
        public List<OnvifProfile> GetProfiles()
        {
            string media = GetMediaServiceUri();
            XmlDocument doc = Call(media, "<GetProfiles xmlns=\"" + NsMedia + "\"/>", true);

            var result = new List<OnvifProfile>();
            foreach (XmlNode node in doc.SelectNodes("//*[local-name()='Profiles']"))
            {
                var p = new OnvifProfile
                {
                    Token = node.Attributes?["token"]?.Value ?? "",
                    Name = node.SelectSingleNode("*[local-name()='Name']")?.InnerText ?? "",
                };
                XmlNode encoder = node.SelectSingleNode("*[local-name()='VideoEncoderConfiguration']");
                if (encoder != null)
                {
                    p.Encoding = Value(encoder, "Encoding");
                    int.TryParse(encoder.SelectSingleNode(".//*[local-name()='Resolution']/*[local-name()='Width']")?.InnerText, out p.Width);
                    int.TryParse(encoder.SelectSingleNode(".//*[local-name()='Resolution']/*[local-name()='Height']")?.InnerText, out p.Height);
                }
                if (p.Token.Length == 0)
                    continue;

                try
                {
                    p.StreamUri = GetStreamUri(media, p.Token);
                }
                catch (OnvifException ex)
                {
                    Console.WriteLine("ONVIF GetStreamUri: " + ex.Message);
                }
                try
                {
                    p.SnapshotUri = GetSnapshotUri(media, p.Token);
                }
                catch (OnvifException ex)
                {
                    Console.WriteLine("ONVIF GetSnapshotUri: " + ex.Message);
                }
                result.Add(p);
            }

            if (result.Count == 0)
                throw new OnvifException(Interfaces.L.T("Камера не повернула жодного медіапрофілю"));
            return result;
        }

        string GetStreamUri(string media, string token)
        {
            XmlDocument doc = Call(media,
                "<GetStreamUri xmlns=\"" + NsMedia + "\">" +
                "<StreamSetup><Stream xmlns=\"" + NsSchema + "\">RTP-Unicast</Stream>" +
                "<Transport xmlns=\"" + NsSchema + "\"><Protocol>RTSP</Protocol></Transport></StreamSetup>" +
                "<ProfileToken>" + SecurityElement.Escape(token) + "</ProfileToken></GetStreamUri>", true);
            return Value(doc, "Uri");
        }

        string GetSnapshotUri(string media, string token)
        {
            XmlDocument doc = Call(media,
                "<GetSnapshotUri xmlns=\"" + NsMedia + "\"><ProfileToken>" + SecurityElement.Escape(token) +
                "</ProfileToken></GetSnapshotUri>", true);
            return Value(doc, "Uri");
        }

        #endregion

        #region SOAP

        static string AuthError => Interfaces.L.T("Невірний логін або пароль");

        XmlDocument Call(string url, string body, bool authenticate)
        {
            string envelope =
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>" +
                "<s:Envelope xmlns:s=\"http://www.w3.org/2003/05/soap-envelope\">" +
                "<s:Header>" + (authenticate ? SecurityHeader() : "") + "</s:Header>" +
                "<s:Body xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\">" +
                body + "</s:Body></s:Envelope>";
            byte[] data = Encoding.UTF8.GetBytes(envelope);

            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "POST";
            req.ContentType = "application/soap+xml; charset=utf-8";
            req.Timeout = req.ReadWriteTimeout = TimeoutMs;
            req.KeepAlive = false;
            req.Proxy = null;
            if (authenticate && login.Length > 0)
                req.Credentials = new NetworkCredential(login, password);   // HTTP Digest / Basic, if the camera asks

            try
            {
                using (Stream s = req.GetRequestStream())
                    s.Write(data, 0, data.Length);
                using (var resp = (HttpWebResponse)req.GetResponse())
                    return Load(resp);
            }
            catch (WebException ex) when (ex.Response is HttpWebResponse resp)
            {
                using (resp)
                {
                    string fault = null;
                    try
                    {
                        XmlDocument doc = Load(resp);
                        fault = doc.SelectSingleNode("//*[local-name()='Reason']/*[local-name()='Text']")?.InnerText
                             ?? doc.SelectSingleNode("//*[local-name()='faultstring']")?.InnerText;
                        string subcode = doc.SelectSingleNode("//*[local-name()='Subcode']//*[local-name()='Value']")?.InnerText ?? "";
                        if (subcode.EndsWith("NotAuthorized") || subcode.EndsWith("FailedAuthentication"))
                            throw new OnvifException(AuthError + (fault != null ? " (" + fault + ")" : ""));
                    }
                    catch (XmlException)
                    {
                    }
                    if (resp.StatusCode == HttpStatusCode.Unauthorized)
                        throw new OnvifException(AuthError);
                    throw new OnvifException(String.Format("{0}: HTTP {1} {2}", url, (int)resp.StatusCode, fault ?? resp.StatusDescription), ex);
                }
            }
            catch (WebException ex)
            {
                throw new OnvifException(String.Format(Interfaces.L.T("Немає відповіді від {0}: {1}"), url, ex.Message), ex);
            }
            catch (XmlException ex)
            {
                throw new OnvifException(Interfaces.L.T("Незрозуміла відповідь від ") + url + ": " + ex.Message, ex);
            }
        }

        static XmlDocument Load(HttpWebResponse resp)
        {
            var doc = new XmlDocument { XmlResolver = null };
            using (Stream s = resp.GetResponseStream())
            using (var reader = XmlReader.Create(s, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }))
                doc.Load(reader);
            return doc;
        }

        /// <summary>
        /// WS-Security UsernameToken, PasswordDigest = Base64(SHA1(nonce + created + password))
        /// </summary>
        string SecurityHeader()
        {
            if (login.Length == 0)
                return "";

            byte[] nonce = new byte[16];
            using (var rng = RandomNumberGenerator.Create())
                rng.GetBytes(nonce);
            string created = (DateTime.UtcNow + clockOffset).ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);
            string digest = PasswordDigest(nonce, created, password);

            return "<Security s:mustUnderstand=\"1\" xmlns=\"http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-wssecurity-secext-1.0.xsd\">" +
                   "<UsernameToken>" +
                   "<Username>" + SecurityElement.Escape(login) + "</Username>" +
                   "<Password Type=\"http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-username-token-profile-1.0#PasswordDigest\">" + digest + "</Password>" +
                   "<Nonce EncodingType=\"http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-soap-message-security-1.0#Base64Binary\">" + Convert.ToBase64String(nonce) + "</Nonce>" +
                   "<Created xmlns=\"http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-wssecurity-utility-1.0.xsd\">" + created + "</Created>" +
                   "</UsernameToken></Security>";
        }

        public static string PasswordDigest(byte[] nonce, string created, string password)
        {
            byte[] c = Encoding.UTF8.GetBytes(created);
            byte[] p = Encoding.UTF8.GetBytes(password ?? "");
            byte[] all = new byte[nonce.Length + c.Length + p.Length];
            Buffer.BlockCopy(nonce, 0, all, 0, nonce.Length);
            Buffer.BlockCopy(c, 0, all, nonce.Length, c.Length);
            Buffer.BlockCopy(p, 0, all, nonce.Length + c.Length, p.Length);
            using (var sha1 = SHA1.Create())
                return Convert.ToBase64String(sha1.ComputeHash(all));
        }

        static string Value(XmlNode node, string localName)
        {
            return node.SelectSingleNode(".//*[local-name()='" + localName + "']")?.InnerText?.Trim() ?? "";
        }

        /// <summary>
        /// Some cameras report service addresses with an internal / wrong IP: keep the host the user reached
        /// </summary>
        string FixServiceHost(string xaddr)
        {
            if (!Uri.TryCreate(xaddr, UriKind.Absolute, out Uri uri))
                return deviceUri.ToString();
            if (uri.Host == deviceUri.Host)
                return xaddr;
            var b = new UriBuilder(uri) { Host = deviceUri.Host };
            if (uri.Port == (uri.Scheme == Uri.UriSchemeHttps ? 443 : 80))
                b.Port = deviceUri.Port;
            return b.Uri.ToString();
        }

        /// <summary>
        /// Stream address with the host of the device address (camera behind NAT / port forwarding)
        /// </summary>
        public static string ReplaceHost(string uri, string deviceAddress)
        {
            if (String.IsNullOrEmpty(uri))
                return uri;
            try
            {
                Uri device = DeviceServiceUri(deviceAddress);
                var b = new UriBuilder(uri) { Host = device.Host };
                return b.Uri.ToString();
            }
            catch (Exception)
            {
                return uri;
            }
        }

        #endregion
    }
}
