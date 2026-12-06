using System;
using System.Linq;
using System.Xml;
using Interfaces;

namespace Dahua
{
    /// <summary>
    /// How the plugin talks to a Dahua camera / recorder
    /// </summary>
    public enum DahuaMode
    {
        /// <summary>rtsp://host:554/cam/realmonitor?channel=N&amp;subtype=S (LibVLC)</summary>
        RTSP,
        /// <summary>http://host/cgi-bin/mjpg/video.cgi (the stream must be set to MJPEG encoding in the camera)</summary>
        MJPEG,
        /// <summary>http://host/cgi-bin/snapshot.cgi, picture by picture</summary>
        Snapshot,
        /// <summary>Dahua private protocol, port 37777, through Dahua NetSDK (Debug build only)</summary>
        NetSDK,
    }

    public class DahuaCamera : ISourceAdaptee, IFrameSourceFactory
    {
        public const string TypeName = "Dahua camera";

        readonly SetupPage setupPage;

        public DahuaCamera()
        {
            setupPage = new SetupPage();
            setupPage.StateChanged += (s, e) => setupPage.Update(this);
        }

        #region Dahua settings

        public DahuaMode Mode { get; set; } = DahuaMode.RTSP;

        /// <summary>1-based channel (a camera has 1, a recorder one per camera)</summary>
        public int Channel { get; set; } = 1;

        /// <summary>0 - main stream, 1 - sub stream</summary>
        public int Subtype { get; set; } = 0;

        /// <summary>0 - default port of the mode</summary>
        public int Port { get; set; } = 0;

        public static int DefaultPort(DahuaMode mode)
        {
            switch (mode)
            {
                case DahuaMode.RTSP: return 554;
                case DahuaMode.NetSDK: return 37777;
                default: return 80;
            }
        }

        public static SourceTypes SourceTypeOf(DahuaMode mode)
        {
            switch (mode)
            {
                case DahuaMode.RTSP: return SourceTypes.RTSP;
                case DahuaMode.MJPEG: return SourceTypes.MJPEG;
                case DahuaMode.Snapshot: return SourceTypes.JPEG;
                default: return SourceTypes.EXTERNAL;
            }
        }

        /// <summary>
        /// Modes offered in this build: NetSDK needs Dahua's DLLs and is in Debug builds only
        /// </summary>
        public static DahuaMode[] AvailableModes
        {
            get
            {
#if DEBUG
                return new[] { DahuaMode.RTSP, DahuaMode.MJPEG, DahuaMode.Snapshot, DahuaMode.NetSDK };
#else
                return new[] { DahuaMode.RTSP, DahuaMode.MJPEG, DahuaMode.Snapshot };
#endif
            }
        }

        public static string BuildUrl(DahuaMode mode, string host, int port, int channel, int subtype)
        {
            host = (host ?? "").Trim();
            if (port <= 0)
                port = DefaultPort(mode);
            if (channel < 1)
                channel = 1;

            switch (mode)
            {
                case DahuaMode.RTSP:
                    return String.Format("rtsp://{0}:{1}/cam/realmonitor?channel={2}&subtype={3}", host, port, channel, subtype);
                case DahuaMode.MJPEG:
                    return String.Format("http://{0}:{1}/cgi-bin/mjpg/video.cgi?channel={2}&subtype={3}", host, port, channel, subtype);
                case DahuaMode.Snapshot:
                    return String.Format("http://{0}:{1}/cgi-bin/snapshot.cgi?channel={2}", host, port, channel);
                default:
                    return String.Format("dahua://{0}:{1}/channel={2}&subtype={3}", host, port, channel, subtype);
            }
        }

        public static DahuaMode ParseMode(string text)
        {
            return Enum.TryParse(text, true, out DahuaMode mode) ? mode : DahuaMode.RTSP;
        }

        #endregion

        #region ISourceAdaptee

        public string CameraType => TypeName;
        public string CameraName { get; set; } = "";
        public string CameraDescription { get; set; } = "";
        public bool SaveToFile { get; set; }
        public bool MoviDetect { get; set; }
        public string FileDirectoryPath { get; set; } = "";
        public string Quality { get; set; } = "";
        public string Resolution { get; set; } = "";
        public string FrameFrequncy { get; set; } = "";

        /// <summary>IP address or host name of the camera</summary>
        public string SourcePath { get; set; } = "";
        public string Login { get; set; } = "admin";
        public string Password { get; set; } = "";
        public bool YoloEnabled { get; set; }
        public string[] YoloTargets { get; set; }

        public SourceTypes SourceType
        {
            get { return SourceTypeOf(Mode); }
            set { }     // follows Mode
        }

        public ISetupPage ISetupPage => setupPage;

        public string UpdateSource()
        {
            return BuildUrl(Mode, SourcePath, Port, Channel, Subtype);
        }

        public void SetConfiguration(XmlNode node)
        {
            CameraName = node.SelectSingleNode("CameraName")?.InnerText ?? "";
            CameraDescription = node.SelectSingleNode("CameraDescription")?.InnerText ?? "";
            SourcePath = node.SelectSingleNode("Url")?.InnerText ?? "";
            Login = node.SelectSingleNode("Login")?.InnerText ?? "";
            Password = node.SelectSingleNode("Password")?.InnerText ?? "";
            FileDirectoryPath = node.SelectSingleNode("FileDirectoryPath")?.InnerText ?? "";
            SaveToFile = bool.TryParse(node.SelectSingleNode("SaveToFile")?.InnerText, out bool save) && save;
            MoviDetect = bool.TryParse(node.SelectSingleNode("MoviDetect")?.InnerText, out bool motion) && motion;
            YoloEnabled = bool.TryParse(node.SelectSingleNode("UseYOLO")?.InnerText, out bool yolo) && yolo;
            YoloTargets = (node.SelectSingleNode("ObjectsYOLO")?.InnerText ?? "").Split(';').ToArray();

            Settings s = Settings.Read(node);
            Mode = s.Mode;
            Channel = s.Channel;
            Subtype = s.Subtype;
            Port = s.Port;
        }

        #endregion

        /// <summary>
        /// Dahua part of one camera's XML node
        /// </summary>
        internal struct Settings
        {
            public DahuaMode Mode;
            public int Channel, Subtype, Port;

            public static Settings Read(XmlNode node)
            {
                int Int(string name, int def) =>
                    int.TryParse(node?.SelectSingleNode(name)?.InnerText, out int v) ? v : def;

                return new Settings
                {
                    Mode = ParseMode(node?.SelectSingleNode("DahuaMode")?.InnerText),
                    Channel = Math.Max(1, Int("Channel", 1)),
                    Subtype = Int("Subtype", 0) == 1 ? 1 : 0,
                    Port = Int("Port", 0),
                };
            }
        }

        #region IFrameSourceFactory

        public IFrameSource CreateFrameSource(CameraAdapter camera)
        {
            // built from this camera's own node: this instance is shared by all Dahua cameras
            Settings s = Settings.Read(camera.Configuration);
            if (s.Mode != DahuaMode.NetSDK)
                return null;
#if DEBUG
            string host = camera.Configuration?.SelectSingleNode("Url")?.InnerText ?? camera.SourcePath;
            return new NetSdkSource(host, s.Port > 0 ? s.Port : DefaultPort(DahuaMode.NetSDK),
                                    camera.Login, camera.Password, s.Channel, s.Subtype, camera.CameraName);
#else
            return null;
#endif
        }

        #endregion
    }
}
