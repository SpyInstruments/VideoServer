using System;
using System.Globalization;
using System.Linq;
using System.Xml;
using Interfaces;

namespace WebCamera
{
    /// <summary>
    /// Camera from an ordinary web link: the page is opened in a hidden WebView2 and captured several times a
    /// second, so the viewer, recording, motion detection and YOLO work as for any other camera
    /// </summary>
    public class WebLinkCamera : ISourceAdaptee, IFrameSourceFactory
    {
        public const string TypeName = "Web camera (link)";

        readonly SetupPage setupPage;

        public WebLinkCamera()
        {
            setupPage = new SetupPage();
            setupPage.StateChanged += (s, e) => setupPage.Update(this);
        }

        #region ISourceAdaptee

        public string CameraType => TypeName;
        public string CameraName { get; set; } = "";
        public string CameraDescription { get; set; } = "";
        public bool SaveToFile { get; set; }
        public bool MoviDetect { get; set; }
        public string FileDirectoryPath { get; set; } = "";
        public string Quality { get; set; } = "";
        /// <summary>page size, "1280x720"</summary>
        public string Resolution { get; set; } = WebSettings.DefaultResolution;
        /// <summary>frames per second</summary>
        public string FrameFrequncy { get; set; } = WebSettings.DefaultFps.ToString(CultureInfo.InvariantCulture);
        /// <summary>page URL</summary>
        public string SourcePath { get; set; } = "";
        public string Login { get; set; } = "";
        public string Password { get; set; } = "";
        public bool YoloEnabled { get; set; }
        public string[] YoloTargets { get; set; }

        public SourceTypes SourceType
        {
            get { return SourceTypes.EXTERNAL; }
            set { }
        }

        public ISetupPage ISetupPage => setupPage;

        public string UpdateSource()
        {
            return SourcePath;
        }

        public void SetConfiguration(XmlNode node)
        {
            CameraName = node.SelectSingleNode("CameraName")?.InnerText ?? "";
            CameraDescription = node.SelectSingleNode("CameraDescription")?.InnerText ?? "";
            SourcePath = node.SelectSingleNode("Url")?.InnerText ?? "";
            Login = node.SelectSingleNode("Login")?.InnerText ?? "";
            Password = node.SelectSingleNode("Password")?.InnerText ?? "";
            Resolution = node.SelectSingleNode("Resolution")?.InnerText ?? WebSettings.DefaultResolution;
            FrameFrequncy = node.SelectSingleNode("FrameFrequncy")?.InnerText ?? "";
            FileDirectoryPath = node.SelectSingleNode("FileDirectoryPath")?.InnerText ?? "";
            SaveToFile = bool.TryParse(node.SelectSingleNode("SaveToFile")?.InnerText, out bool save) && save;
            MoviDetect = bool.TryParse(node.SelectSingleNode("MoviDetect")?.InnerText, out bool motion) && motion;
            YoloEnabled = bool.TryParse(node.SelectSingleNode("UseYOLO")?.InnerText, out bool yolo) && yolo;
            YoloTargets = (node.SelectSingleNode("ObjectsYOLO")?.InnerText ?? "").Split(';').ToArray();
        }

        #endregion

        public IFrameSource CreateFrameSource(CameraAdapter camera)
        {
            // from this camera's own node: this instance is shared by all web cameras
            WebSettings s = WebSettings.Read(camera.Configuration);
            if (String.IsNullOrWhiteSpace(s.Url))
                throw new ArgumentException(Interfaces.L.T("Не вказано посилання на сторінку.\nCamera[") + camera.CameraName + "]");
            return new WebFrameSource(s, camera.CameraName);
        }
    }

    /// <summary>
    /// Web camera part of one camera's XML node
    /// </summary>
    internal class WebSettings
    {
        public const string DefaultResolution = "1280x720";
        public const int DefaultFps = 5;

        public string Url = "";
        public string Login = "";
        public string Password = "";
        public int Width = 1280, Height = 720;
        public int Fps = DefaultFps;
        /// <summary>CSS selector of the element to cut out of the page (e.g. "video"); empty - whole page</summary>
        public string Selector = "";
        /// <summary>reload the page every N minutes, 0 - never</summary>
        public int ReloadMinutes = 0;

        public static bool TryParseResolution(string text, out int width, out int height)
        {
            width = height = 0;
            string[] parts = (text ?? "").ToLowerInvariant().Split('x', '×', '*');
            return parts.Length == 2 &&
                   int.TryParse(parts[0].Trim(), out width) && int.TryParse(parts[1].Trim(), out height) &&
                   width >= 160 && height >= 120 && width <= 3840 && height <= 2160;
        }

        public static WebSettings Read(XmlNode node)
        {
            string Text(string name) => node?.SelectSingleNode(name)?.InnerText ?? "";
            int Int(string name, int def) =>
                int.TryParse(Text(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : def;

            var s = new WebSettings
            {
                Url = Text("Url").Trim(),
                Login = Text("Login"),
                Password = Text("Password"),
                Fps = Math.Min(Math.Max(Int("FrameFrequncy", DefaultFps), 1), 25),
                Selector = Text("Selector").Trim(),
                ReloadMinutes = Math.Max(Int("ReloadMinutes", 0), 0),
            };
            if (TryParseResolution(Text("Resolution"), out int w, out int h))
            {
                s.Width = w;
                s.Height = h;
            }
            return s;
        }
    }
}
