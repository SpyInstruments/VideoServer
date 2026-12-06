using System;
using System.Xml;

namespace Interfaces
{
    public class CameraAdapter
    {
        public CameraAdapter()
        {

        }

        SourceFormater sourceFormater = null;
        internal SourceFormater SourceFormat
        {
            get
            {
                return sourceFormater;
            }
        }

        public event CameraEventHandler NewFrame;

        #region Camera configuration

        string cameraType;
        public string CameraType
        {
            get
            {
                return cameraType;
            }
        }

        string name = "";
        public string CameraName
        {
            get
            {
                return name;
            }

        }

        string description = "";
        public string CameraDescription
        {
            get
            {
                return description;
            }
        }

        bool moviDetect = false;
        public bool MoviDetect
        {
            get
            {
                return moviDetect;
            }

        }

        bool saveToFile = false;
        public bool SaveToFile
        {
            get
            {
                return saveToFile;
            }

        }

        bool useYOLO = false;
        public bool UseYOLO
        {
            get
            {
                return useYOLO;
            }

        }

        string fileDirectoryPath = "D:\\";
        public string FileDirectoryPath
        {
            get
            {
                return fileDirectoryPath;
            }
        }

        string sourcePath = "";
        public string SourcePath
        {
            get
            {
                return sourcePath;
            }
        }

        string login = "";
        public string Login
        {
            get
            {
                return login;// iSourceAdaptee.Login;
            }

        }

        string password = "";
        public string Password
        {
            get
            {
                return password;// iSourceAdaptee.Password;
            }

        }

        string resolution = "";
        public string Resolution
        {
            get
            {
                return resolution;// iSourceAdaptee.Resolution;
            }
        }

        string quality = "";
        public string Quality
        {
            get
            {
                return quality;// iSourceAdaptee.Quality;
            }

        }

        string frameFrequncy = "";
        public string FrameFrequncy
        {
            get
            {
                return frameFrequncy;
            }
        }

        string connection = "";
        public string Connection
        {
            get
            {
                return connection;
            }

        }

        SourceTypes sourceType = SourceTypes.MJPEG;
        public SourceTypes SourceType
        {
            get
            {
                return sourceType;
            }
        }

        double? latitude = null;
        /// <summary>
        /// Latitude (WGS84, degrees). null if not set
        /// </summary>
        public double? Latitude
        {
            get
            {
                return latitude;
            }
        }

        double? longitude = null;
        /// <summary>
        /// Longitude (WGS84, degrees). null if not set
        /// </summary>
        public double? Longitude
        {
            get
            {
                return longitude;
            }
        }

        /// <summary>
        /// Parse coordinate from XML text (accepts '.' or ',' as decimal separator)
        /// </summary>
        public static double? ParseCoordinate(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return null;

            double value;
            if (double.TryParse(text.Trim().Replace(',', '.'),
                                System.Globalization.NumberStyles.Float,
                                System.Globalization.CultureInfo.InvariantCulture,
                                out value))
                return value;

            return null;
        }
        #endregion

        ISourceAdaptee iSourceAdaptee = null;
        public ISourceAdaptee ISourceAdaptee
        {
            set
            {
                iSourceAdaptee = value;
            }
            get
            {
                return iSourceAdaptee;
            }
        }

        XmlNode configuration = null;
        /// <summary>
        /// This camera's own settings node (as saved by its setup page). For preview it is built from the setup page
        /// </summary>
        public XmlNode Configuration
        {
            get
            {
                return configuration;
            }
        }

        public void SetConfiguration(XmlNode node)
        {
            if (iSourceAdaptee == null)
                throw new Exception(Interfaces.L.T("Тип камери не встановлено"));

            if (node.SelectSingleNode("CameraName") != null)
                name = node.SelectSingleNode("CameraName").InnerText;

            if (node.SelectSingleNode("CameraDescription") != null)
                description = node.SelectSingleNode("CameraDescription").InnerText;

            if (node.SelectSingleNode("Url") != null)
                sourcePath = node.SelectSingleNode("Url").InnerText;

            if (node.SelectSingleNode("Login") != null)
                login = node.SelectSingleNode("Login").InnerText;

            if (node.SelectSingleNode("Password") != null)
                password = node.SelectSingleNode("Password").InnerText;

            if (node.SelectSingleNode("Resolution") != null)
                resolution = node.SelectSingleNode("Resolution").InnerText;

            if (node.SelectSingleNode("Quality") != null)
                quality = node.SelectSingleNode("Quality").InnerText;

            if (node.SelectSingleNode("FrameFrequncy") != null)
                frameFrequncy = node.SelectSingleNode("FrameFrequncy").InnerText;

            if (node.SelectSingleNode("SaveToFile") != null)
                saveToFile = bool.Parse(node.SelectSingleNode("SaveToFile").InnerText);

            if (node.SelectSingleNode("MoviDetect") != null)
                moviDetect = bool.Parse(node.SelectSingleNode("MoviDetect").InnerText);

            if (node.SelectSingleNode("FileDirectoryPath") != null)
                fileDirectoryPath = node.SelectSingleNode("FileDirectoryPath").InnerText;

            if (node.SelectSingleNode("UseYOLO") != null)
                useYOLO = bool.Parse(node.SelectSingleNode("UseYOLO").InnerText);

            if (node.SelectSingleNode("Geolocation") != null)
            {
                latitude = ParseCoordinate(node.SelectSingleNode("Geolocation/Latitude")?.InnerText);
                longitude = ParseCoordinate(node.SelectSingleNode("Geolocation/Longitude")?.InnerText);
            }

            if (node.SelectSingleNode("SourceType") != null)
            {
                string str = node.SelectSingleNode("SourceType").InnerText.Trim();

                // unknown values (e.g. a type from a newer version) keep the previous value
                if (Enum.TryParse(str, true, out SourceTypes parsed) &&
                    Enum.IsDefined(typeof(SourceTypes), parsed))
                    sourceType = parsed;
            }

            // own copy: the plugin instance is shared by all cameras of its type,
            // IFrameSourceFactory reads this camera's settings from here
            configuration = node.CloneNode(true);

            iSourceAdaptee.SetConfiguration(node);

            connection = iSourceAdaptee.UpdateSource();

        }

        public void Start()
        {

            StartFormater();

        }

        public void StartPreview()
        {
            connection = iSourceAdaptee.UpdateSource();
            login = iSourceAdaptee.Login;
            password = iSourceAdaptee.Password;
            quality = iSourceAdaptee.Quality;
            resolution = iSourceAdaptee.Resolution;
            saveToFile = iSourceAdaptee.SaveToFile;
            moviDetect = iSourceAdaptee.MoviDetect;
            fileDirectoryPath = iSourceAdaptee.FileDirectoryPath;
            frameFrequncy = iSourceAdaptee.FileDirectoryPath;
            cameraType = iSourceAdaptee.CameraType;
            name = iSourceAdaptee.CameraName;
            description = iSourceAdaptee.CameraDescription;
            sourceType = iSourceAdaptee.SourceType;
            sourcePath = iSourceAdaptee.SourcePath;

            // settings typed in the setup page, not saved yet
            if (iSourceAdaptee.ISetupPage != null)
            {
                try
                {
                    XmlNode node = new XmlDocument().CreateElement("Camera");
                    iSourceAdaptee.ISetupPage.GetConfiguration(ref node);
                    configuration = node;
                }
                catch (Exception ex)
                {
                    // older setup pages build XML by string concatenation ('&' in a URL breaks it);
                    // only EXTERNAL sources need this node, the others keep working without it
                    Console.WriteLine(ex.Message);
                    configuration = null;
                }
            }

            StartFormater();

        }

        void StartFormater()
        {
            switch (sourceType)
            {
                case SourceTypes.JPEG:
                    {
                        sourceFormater = new Jpeg();
                    }
                    break;
                case SourceTypes.MJPEG:
                    {
                        sourceFormater = new Mjpeg();
                    }
                    break;
                case SourceTypes.LOCAL:
                    {
                        sourceFormater = new LocalCaptureDevice();
                    }
                    break;
                case SourceTypes.M3U8:
                case SourceTypes.RTSP:
                    {
                        sourceFormater = new CameraM3U8();
                    }
                    break;
                case SourceTypes.EXTERNAL:
                    {
                        sourceFormater = new ExternalSource();
                    }
                    break;
                default:
                    {
                        sourceFormater = null;
                    }
                    break;
            }

            if (sourceFormater != null)
            {
                sourceFormater.CameraAdapter = this;
                sourceFormater.NewFrame += new CameraEventHandler(sourceFormat_NewFrame);
                sourceFormater.Start();
            }
        }

        public void Stop()
        {

            if (sourceFormater != null)
            {
                sourceFormater.NewFrame -= new CameraEventHandler(sourceFormat_NewFrame);
                sourceFormater.Stop();
            }

        }

        void sourceFormat_NewFrame(object sender, CameraEventArgs e)
        {
            if (NewFrame != null)
            {
                NewFrame(sender, e);
            }
        }

    }
}
