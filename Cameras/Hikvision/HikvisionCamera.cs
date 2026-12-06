using System;
using System.Linq;
using System.Xml;
using Interfaces;

namespace Hikvision
{
    /// <summary>
    /// How the plugin talks to a Hikvision camera / recorder
    /// </summary>
    public enum HikvisionMode
    {
        /// <summary>rtsp://host:554/Streaming/Channels/101 (LibVLC)</summary>
        RTSP,
        /// <summary>http://host/ISAPI/Streaming/channels/101/httpPreview (MJPEG over HTTP)</summary>
        MJPEG,
        /// <summary>http://host/ISAPI/Streaming/channels/101/picture, picture by picture</summary>
        Snapshot,
    }

    public class HikvisionCamera : ISourceAdaptee
    {
        public const string TypeName = "Hikvision camera";

        readonly SetupPage setupPage;

        public HikvisionCamera()
        {
            setupPage = new SetupPage();
            setupPage.StateChanged += (s, e) => setupPage.Update(this);
        }

        #region Hikvision settings

        public HikvisionMode Mode { get; set; } = HikvisionMode.RTSP;

        /// <summary>1-based channel (a camera has 1, a recorder one per camera)</summary>
        public int Channel { get; set; } = 1;

        /// <summary>1 - main stream, 2 - sub stream, 3 - third stream</summary>
        public int Stream { get; set; } = 1;

        /// <summary>0 - default port of the mode</summary>
        public int Port { get; set; } = 0;

        public static int DefaultPort(HikvisionMode mode)
        {
            return mode == HikvisionMode.RTSP ? 554 : 80;
        }

        public static SourceTypes SourceTypeOf(HikvisionMode mode)
        {
            switch (mode)
            {
                case HikvisionMode.MJPEG: return SourceTypes.MJPEG;
                case HikvisionMode.Snapshot: return SourceTypes.JPEG;
                default: return SourceTypes.RTSP;
            }
        }

        /// <summary>
        /// Hikvision stream id: channel * 100 + stream (101 - channel 1 main, 102 - channel 1 sub, 201 ...)
        /// </summary>
        public static int StreamId(int channel, int stream)
        {
            return Math.Max(1, channel) * 100 + Math.Min(Math.Max(1, stream), 3);
        }

        public static string BuildUrl(HikvisionMode mode, string host, int port, int channel, int stream)
        {
            host = (host ?? "").Trim();
            if (port <= 0)
                port = DefaultPort(mode);

            switch (mode)
            {
                case HikvisionMode.MJPEG:
                    return String.Format("http://{0}:{1}/ISAPI/Streaming/channels/{2}/httpPreview", host, port, StreamId(channel, stream));
                case HikvisionMode.Snapshot:
                    return String.Format("http://{0}:{1}/ISAPI/Streaming/channels/{2}/picture", host, port, StreamId(channel, stream));
                default:
                    return String.Format("rtsp://{0}:{1}/Streaming/Channels/{2}", host, port, StreamId(channel, stream));
            }
        }

        public static HikvisionMode ParseMode(string text)
        {
            return Enum.TryParse(text, true, out HikvisionMode mode) ? mode : HikvisionMode.RTSP;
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
            return BuildUrl(Mode, SourcePath, Port, Channel, Stream);
        }

        public void SetConfiguration(XmlNode node)
        {
            string Text(string name) => node.SelectSingleNode(name)?.InnerText ?? "";
            bool Bool(string name) => bool.TryParse(Text(name), out bool v) && v;

            CameraName = Text("CameraName");
            CameraDescription = Text("CameraDescription");
            SourcePath = Text("Url");
            Login = Text("Login");
            Password = Text("Password");
            FileDirectoryPath = Text("FileDirectoryPath");
            SaveToFile = Bool("SaveToFile");
            MoviDetect = Bool("MoviDetect");
            YoloEnabled = Bool("UseYOLO");
            YoloTargets = Text("ObjectsYOLO").Split(';').ToArray();

            Settings s = Settings.Read(node);
            Mode = s.Mode;
            Channel = s.Channel;
            Stream = s.Stream;
            Port = s.Port;
        }

        #endregion

        /// <summary>
        /// Hikvision part of one camera's XML node
        /// </summary>
        internal struct Settings
        {
            public HikvisionMode Mode;
            public int Channel, Stream, Port;

            public static Settings Read(XmlNode node)
            {
                int Int(string name, int def) =>
                    int.TryParse(node?.SelectSingleNode(name)?.InnerText, out int v) ? v : def;

                return new Settings
                {
                    Mode = ParseMode(node?.SelectSingleNode("HikvisionMode")?.InnerText),
                    Channel = Math.Max(1, Int("Channel", 1)),
                    Stream = Math.Min(Math.Max(1, Int("Stream", 1)), 3),
                    Port = Int("Port", 0),
                };
            }
        }
    }
}
