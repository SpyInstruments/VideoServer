using System;
using System.Linq;
using System.Xml;
using Interfaces;

namespace Onvif
{
    public enum OnvifMode
    {
        /// <summary>RTSP address from GetStreamUri, played by LibVLC</summary>
        RTSP,
        /// <summary>JPEG pictures from GetSnapshotUri</summary>
        Snapshot,
    }

    /// <summary>
    /// Any camera / recorder with ONVIF (Profile S). The stream and snapshot addresses are asked from the camera
    /// in the setup page and saved with the camera, so starting does not depend on ONVIF calls
    /// </summary>
    public class OnvifCamera : ISourceAdaptee
    {
        public const string TypeName = "ONVIF camera";

        readonly SetupPage setupPage;

        public OnvifCamera()
        {
            setupPage = new SetupPage();
            setupPage.StateChanged += (s, e) => setupPage.Update(this);
        }

        #region ONVIF settings

        public OnvifMode Mode { get; set; } = OnvifMode.RTSP;
        public string StreamUri { get; set; } = "";
        public string SnapshotUri { get; set; } = "";
        /// <summary>use the host of the device address in stream URLs (camera behind NAT)</summary>
        public bool ReplaceHost { get; set; }

        public static OnvifMode ParseMode(string text)
        {
            return Enum.TryParse(text, true, out OnvifMode mode) ? mode : OnvifMode.RTSP;
        }

        public static string SourceUrl(OnvifMode mode, string streamUri, string snapshotUri, bool replaceHost, string deviceAddress)
        {
            string uri = mode == OnvifMode.Snapshot ? snapshotUri : streamUri;
            return replaceHost ? OnvifClient.ReplaceHost(uri, deviceAddress) : (uri ?? "");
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

        /// <summary>device address: IP, IP:port or device service URL</summary>
        public string SourcePath { get; set; } = "";
        public string Login { get; set; } = "admin";
        public string Password { get; set; } = "";
        public bool YoloEnabled { get; set; }
        public string[] YoloTargets { get; set; }

        public SourceTypes SourceType
        {
            get { return Mode == OnvifMode.Snapshot ? SourceTypes.JPEG : SourceTypes.RTSP; }
            set { }
        }

        public ISetupPage ISetupPage => setupPage;

        public string UpdateSource()
        {
            return SourceUrl(Mode, StreamUri, SnapshotUri, ReplaceHost, SourcePath);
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

            Mode = ParseMode(Text("OnvifMode"));
            StreamUri = Text("StreamUri");
            SnapshotUri = Text("SnapshotUri");
            ReplaceHost = Bool("ReplaceHost");
        }

        #endregion
    }
}
