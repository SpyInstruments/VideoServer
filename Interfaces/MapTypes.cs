using System.Text;

namespace Interfaces
{
    /// <summary>
    /// Map types for the Leaflet pages: scheme (OpenStreetMap), satellite and hybrid (Esri)
    /// </summary>
    public static class MapTypes
    {
        /// <summary>
        /// JavaScript that adds the layers and the type selector to the Leaflet map in the variable "map"
        /// </summary>
        public static string Script
        {
            get
            {
                return @"
  function esri(service, z) {
    // above zoom 18 satellite photos are missing in many places: enlarge the last level
    return L.tileLayer('https://server.arcgisonline.com/ArcGIS/rest/services/' + service + '/MapServer/tile/{z}/{y}/{x}', {
      maxZoom: 19, maxNativeZoom: 18, zIndex: z,
      attribution: 'Tiles &copy; Esri &mdash; Esri, Maxar, Earthstar Geographics, and the GIS User Community'
    });
  }
  var mapTypes = {
    scheme: L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png', {
      maxZoom: 19,
      attribution: '&copy; OpenStreetMap contributors'
    }),
    satellite: esri('World_Imagery', 1),
    hybrid: L.layerGroup([
      esri('World_Imagery', 1),
      esri('Reference/World_Transportation', 2),
      esri('Reference/World_Boundaries_and_Places', 3)
    ])
  };

  // the chosen map type is remembered in the browser profile
  var savedType = localStorage.getItem('mapType');
  (mapTypes.hasOwnProperty(savedType) ? mapTypes[savedType] : mapTypes.scheme).addTo(map);

  var typeNames = {};
  typeNames[" + JsString(L.T("Схема")) + @"] = mapTypes.scheme;
  typeNames[" + JsString(L.T("Супутник")) + @"] = mapTypes.satellite;
  typeNames[" + JsString(L.T("Гібрид")) + @"] = mapTypes.hybrid;
  L.control.layers(typeNames, null, { position: 'bottomleft', collapsed: false }).addTo(map);
  map.on('baselayerchange', function (e) {
    for (var type in mapTypes)
      if (mapTypes[type] === e.layer) localStorage.setItem('mapType', type);
  });";
            }
        }

        /// <summary>
        /// JavaScript string literal, safe inside a script element
        /// </summary>
        public static string JsString(string s)
        {
            var sb = new StringBuilder("\"");
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        // escape <, >, & and non-ASCII so the value can't break out of <script>
                        if (c < 0x20 || c > 0x7e || c == '<' || c == '>' || c == '&')
                            sb.AppendFormat("\\u{0:x4}", (int)c);
                        else
                            sb.Append(c);
                        break;
                }
            }
            return sb.Append('"').ToString();
        }
    }
}
