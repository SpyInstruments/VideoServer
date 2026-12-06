using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using System.Xml;

namespace Onvif
{
    public class DiscoveredDevice
    {
        public string Address = "";     // device service URL
        public string Name = "";
        public string Hardware = "";
        public string Endpoint = "";    // urn:uuid:..., to drop duplicates

        public string Host => Uri.TryCreate(Address, UriKind.Absolute, out Uri u) ? u.Host : Address;

        public override string ToString()
        {
            string info = String.Join(" ", new[] { Hardware, Name }.Where(s => !String.IsNullOrEmpty(s)).Distinct());
            return info.Length > 0 ? Host + "  —  " + info : Host;
        }
    }

    /// <summary>
    /// WS-Discovery: multicast Probe to 239.255.255.250:3702 from every IPv4 interface, collect ProbeMatches
    /// </summary>
    public static class OnvifDiscovery
    {
        static readonly IPEndPoint Multicast = new IPEndPoint(IPAddress.Parse("239.255.255.250"), 3702);

        public static List<DiscoveredDevice> Probe(int timeoutMs = 3000)
        {
            var found = new Dictionary<string, DiscoveredDevice>();
            var tasks = LocalAddresses().Select(a => Task.Run(() => ProbeFrom(a, timeoutMs))).ToArray();
            Task.WaitAll(tasks);

            foreach (var device in tasks.SelectMany(t => t.Result))
            {
                string key = String.IsNullOrEmpty(device.Endpoint) ? device.Address : device.Endpoint;
                if (!found.ContainsKey(key))
                    found[key] = device;
            }
            return found.Values.OrderBy(d => d.Host, StringComparer.OrdinalIgnoreCase).ToList();
        }

        static IEnumerable<IPAddress> LocalAddresses()
        {
            var list = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up &&
                            n.NetworkInterfaceType != NetworkInterfaceType.Loopback &&
                            n.SupportsMulticast)
                .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                .Select(u => u.Address)
                .Where(a => a.AddressFamily == AddressFamily.InterNetwork)
                .ToList();
            return list.Count > 0 ? list : new List<IPAddress> { IPAddress.Any };
        }

        static List<DiscoveredDevice> ProbeFrom(IPAddress local, int timeoutMs)
        {
            var result = new List<DiscoveredDevice>();
            try
            {
                using (var udp = new UdpClient(new IPEndPoint(local, 0)))
                {
                    udp.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastTimeToLive, 2);
                    // some devices answer only one of the types
                    foreach (string type in new[] { "dn:NetworkVideoTransmitter", "tds:Device" })
                    {
                        byte[] probe = Encoding.UTF8.GetBytes(ProbeMessage(type));
                        udp.Send(probe, probe.Length, Multicast);
                    }

                    DateTime end = DateTime.UtcNow.AddMilliseconds(timeoutMs);
                    while (true)
                    {
                        int left = (int)(end - DateTime.UtcNow).TotalMilliseconds;
                        if (left <= 0)
                            break;
                        udp.Client.ReceiveTimeout = left;
                        IPEndPoint from = null;
                        byte[] data;
                        try
                        {
                            data = udp.Receive(ref from);
                        }
                        catch (SocketException)
                        {
                            break;  // timeout
                        }
                        result.AddRange(Parse(data, from));
                    }
                }
            }
            catch (SocketException ex)
            {
                Console.WriteLine("WS-Discovery from " + local + ": " + ex.Message);
            }
            return result;
        }

        static string ProbeMessage(string type)
        {
            return "<?xml version=\"1.0\" encoding=\"utf-8\"?>" +
                   "<s:Envelope xmlns:s=\"http://www.w3.org/2003/05/soap-envelope\" " +
                   "xmlns:a=\"http://schemas.xmlsoap.org/ws/2004/08/addressing\" " +
                   "xmlns:d=\"http://schemas.xmlsoap.org/ws/2005/04/discovery\" " +
                   "xmlns:dn=\"http://www.onvif.org/ver10/network/wsdl\" " +
                   "xmlns:tds=\"http://www.onvif.org/ver10/device/wsdl\">" +
                   "<s:Header>" +
                   "<a:Action s:mustUnderstand=\"1\">http://schemas.xmlsoap.org/ws/2005/04/discovery/Probe</a:Action>" +
                   "<a:MessageID>uuid:" + Guid.NewGuid() + "</a:MessageID>" +
                   "<a:ReplyTo><a:Address>http://schemas.xmlsoap.org/ws/2004/08/addressing/role/anonymous</a:Address></a:ReplyTo>" +
                   "<a:To s:mustUnderstand=\"1\">urn:schemas-xmlsoap-org:ws:2005:04:discovery</a:To>" +
                   "</s:Header>" +
                   "<s:Body><d:Probe><d:Types>" + type + "</d:Types></d:Probe></s:Body>" +
                   "</s:Envelope>";
        }

        static IEnumerable<DiscoveredDevice> Parse(byte[] data, IPEndPoint from)
        {
            var doc = new XmlDocument { XmlResolver = null };
            try
            {
                doc.LoadXml(Encoding.UTF8.GetString(data));
            }
            catch (XmlException)
            {
                yield break;
            }

            foreach (XmlNode match in doc.SelectNodes("//*[local-name()='ProbeMatch']"))
            {
                string xaddrs = match.SelectSingleNode("*[local-name()='XAddrs']")?.InnerText ?? "";
                // several addresses (IPv6, other interfaces): prefer the one of the sender
                string[] list = xaddrs.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                string address = list.FirstOrDefault(x => x.Contains("//" + from.Address + ":") || x.Contains("//" + from.Address + "/"))
                              ?? list.FirstOrDefault(x => !x.Contains("["))
                              ?? list.FirstOrDefault();
                if (String.IsNullOrEmpty(address))
                    address = "http://" + from.Address + "/onvif/device_service";

                var device = new DiscoveredDevice
                {
                    Address = address,
                    Endpoint = match.SelectSingleNode(".//*[local-name()='EndpointReference']/*[local-name()='Address']")?.InnerText?.Trim() ?? "",
                };

                string scopes = match.SelectSingleNode("*[local-name()='Scopes']")?.InnerText ?? "";
                foreach (string scope in scopes.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string s = Uri.UnescapeDataString(scope);
                    if (s.StartsWith("onvif://www.onvif.org/name/", StringComparison.OrdinalIgnoreCase))
                        device.Name = s.Substring("onvif://www.onvif.org/name/".Length).Replace('_', ' ');
                    else if (s.StartsWith("onvif://www.onvif.org/hardware/", StringComparison.OrdinalIgnoreCase))
                        device.Hardware = s.Substring("onvif://www.onvif.org/hardware/".Length).Replace('_', ' ');
                }
                yield return device;
            }
        }
    }
}
