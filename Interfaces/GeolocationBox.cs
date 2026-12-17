using System;
using System.Globalization;
using System.Windows.Forms;
using System.Xml;

namespace Interfaces
{
    /// <summary>
    /// Camera location for a setup page: latitude, longitude and a button that opens the map
    /// </summary>
    [System.ComponentModel.DesignerCategory("Code")]
    public class GeolocationBox : FlowLayoutPanel
    {
        readonly TextBox tbLatitude = new TextBox { Width = 76 };
        readonly TextBox tbLongitude = new TextBox { Width = 76 };
        readonly Button btMap = new Button { Text = L.T("Мапа"), Width = 72, Height = 26, Margin = new Padding(3, 1, 0, 3) };
        readonly Func<string> cameraName;

        public event EventHandler CoordinatesChanged;

        /// <param name="cameraName">camera name for the title of the map window</param>
        public GeolocationBox(Func<string> cameraName)
        {
            this.cameraName = cameraName;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            WrapContents = false;
            Margin = new Padding(0);
            Controls.AddRange(new Control[] { tbLatitude, tbLongitude, btMap });

            tbLatitude.TextChanged += (s, e) => CoordinatesChanged?.Invoke(this, EventArgs.Empty);
            tbLongitude.TextChanged += (s, e) => CoordinatesChanged?.Invoke(this, EventArgs.Empty);
            btMap.Click += btMap_Click;
        }

        /// <summary>
        /// Show the location of a saved camera node
        /// </summary>
        public void LoadFrom(XmlNode node)
        {
            tbLatitude.Text = node.SelectSingleNode("Geolocation/Latitude")?.InnerText ?? "";
            tbLongitude.Text = node.SelectSingleNode("Geolocation/Longitude")?.InnerText ?? "";
        }

        /// <summary>
        /// &lt;Geolocation&gt; tag, empty string if the coordinates are not set or invalid
        /// </summary>
        public string ToXml()
        {
            double? lat = CameraAdapter.ParseCoordinate(tbLatitude.Text);
            double? lon = CameraAdapter.ParseCoordinate(tbLongitude.Text);
            if (lat == null || lon == null || lat < -90 || lat > 90 || lon < -180 || lon > 180)
                return "";

            return "<Geolocation>" +
                   "<Latitude>" + Format(lat.Value) + "</Latitude>" +
                   "<Longitude>" + Format(lon.Value) + "</Longitude>" +
                   "</Geolocation>";
        }

        static string Format(double coordinate)
        {
            return coordinate.ToString("0.######", CultureInfo.InvariantCulture);
        }

        void btMap_Click(object sender, EventArgs e)
        {
            double? lat = CameraAdapter.ParseCoordinate(tbLatitude.Text);
            double? lon = CameraAdapter.ParseCoordinate(tbLongitude.Text);

            using (var map = new MapForm(cameraName(), lat, lon))
            {
                if (map.ShowDialog(FindForm()) == DialogResult.OK && map.Latitude.HasValue && map.Longitude.HasValue)
                {
                    tbLatitude.Text = Format(map.Latitude.Value);
                    tbLongitude.Text = Format(map.Longitude.Value);
                }
            }
        }
    }
}
