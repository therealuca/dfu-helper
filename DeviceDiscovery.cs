using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace DfuGuide
{
    internal sealed class DeviceReading
    {
        internal readonly UsbMode Mode;
        internal readonly string Product;
        internal readonly bool Multiple;
        internal DeviceReading(UsbMode mode, string product = null, bool multiple = false)
        {
            Mode = mode;
            Product = product;
            Multiple = multiple;
        }
    }

    internal sealed class DeviceProfile
    {
        internal readonly int Family, Group;
        internal readonly string Name;

        private DeviceProfile(int family, int group, string name)
        {
            Family = family;
            Group = group;
            Name = name;
        }

        // ProductType is a hardware identifier, independent of a user-editable device name.
        private static readonly string[][] PhoneNames = {
            null, new[] { "", "iPhone", "iPhone 3G" }, new[] { "", "iPhone 3GS" },
            new[] { "", "iPhone 4", "iPhone 4", "iPhone 4" },
            new[] { "", "iPhone 4s", "iPhone 4s", "iPhone 4s" },
            new[] { "", "iPhone 5", "iPhone 5", "iPhone 5c", "iPhone 5c" },
            new[] { "", "iPhone 5s", "iPhone 5s" }, new[] { "", "iPhone 6 Plus", "iPhone 6" },
            new[] { "", "iPhone 6s", "iPhone 6s Plus", "", "iPhone SE (1st gen)" },
            new[] { "", "iPhone 7", "iPhone 7 Plus", "iPhone 7", "iPhone 7 Plus" },
            new[] { "", "iPhone 8", "iPhone 8 Plus", "iPhone X", "iPhone 8", "iPhone 8 Plus", "iPhone X" },
            new[] { "", "", "iPhone XS", "", "iPhone XS Max", "", "iPhone XS Max", "", "iPhone XR" },
            new[] { "", "iPhone 11", "", "iPhone 11 Pro", "", "iPhone 11 Pro Max", "", "", "iPhone SE (2nd gen)" },
            new[] { "", "iPhone 12 mini", "iPhone 12", "iPhone 12 Pro", "iPhone 12 Pro Max" },
            new[] { "", "", "iPhone 13 Pro", "iPhone 13 Pro Max", "iPhone 13 mini", "iPhone 13", "iPhone SE (3rd gen)", "iPhone 14", "iPhone 14 Plus" },
            new[] { "", "", "iPhone 14 Pro", "iPhone 14 Pro Max", "iPhone 15", "iPhone 15 Plus" },
            new[] { "", "iPhone 15 Pro", "iPhone 15 Pro Max" },
            new[] { "", "iPhone 16 Pro", "iPhone 16 Pro Max", "iPhone 16", "iPhone 16 Plus", "iPhone 16e" },
            new[] { "", "iPhone 17 Pro", "iPhone 17 Pro Max", "iPhone 17", "iPhone Air", "iPhone 17e" }
        };
        private static readonly Regex ProductId = new Regex(@"\A(iPhone|iPad|iPod)([1-9][0-9]?),([1-9][0-9]?)\z", RegexOptions.CultureInvariant);

        internal static DeviceProfile Resolve(string product)
        {
            Match match = ProductId.Match(product ?? "");
            if (!match.Success) return null;
            int major = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
            int minor = int.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture);
            switch (match.Groups[1].Value)
            {
                case "iPhone":
                    string name = major < PhoneNames.Length && minor < PhoneNames[major].Length
                        ? PhoneNames[major][minor] : null;
                    return new DeviceProfile(0, major < 9 ? 2 : (major == 9 ? 1 : 0),
                        string.IsNullOrEmpty(name) ? product : name);
                case "iPad":
                    // All iPads in groups 1–7, 11 and 12 have Home buttons.
                    // Group 8 and groups 13 onward use the Top and volume keys.
                    int group = major <= 7 || major == 11 || major == 12 ? 1 :
                        (major == 8 || major >= 13 ? 0 : -1);
                    return new DeviceProfile(1, group, group < 0 ? "iPad (" + product + ")" :
                        (group == 1 ? "iPad with Home button" : "iPad without Home button"));
                case "iPod":
                    bool seventh = major == 9 && minor == 1;
                    bool older = minor == 1 && (major <= 5 || major == 7);
                    return new DeviceProfile(2, seventh ? 0 : (older ? 1 : -1),
                        seventh ? "iPod touch (7th gen)" : (older ? "iPod touch (6th gen or earlier)" : product));
                default:
                    return null;
            }
        }
    }

    internal static class AppleDeviceService
    {
        private const int MuxPort = 27015;
        private const short LockdownPort = 62078 - 65536;
        private const int MaxMessage = 1024 * 1024;

        internal static DeviceReading Read(UsbMode usbMode)
        {
            return Read(usbMode, Connect);
        }

        internal static DeviceReading Read(UsbMode usbMode, Func<Stream> openStream)
        {
            try
            {
                List<int> devices = ListUsbDevices(openStream);

                if (devices.Count > 1)
                    return new DeviceReading(usbMode == UsbMode.Dfu || usbMode == UsbMode.Recovery ? usbMode : UsbMode.Connected,
                        multiple: true);
                if (devices.Count == 0 || usbMode == UsbMode.Dfu || usbMode == UsbMode.Recovery)
                    return new DeviceReading(usbMode);

                using (var stream = OpenLockdown(devices[0], openStream))
                    return new DeviceReading(UsbMode.Connected, ReadProduct(stream));
            }
            catch (IOException) { return new DeviceReading(usbMode); }
            catch (SocketException) { return new DeviceReading(usbMode); }
            catch (XmlException) { return new DeviceReading(usbMode); }
        }

        private static Stream Connect()
        {
            var client = new TcpClient(AddressFamily.InterNetwork) { SendTimeout = 700, ReceiveTimeout = 700, NoDelay = true };
            try
            {
                var connection = client.BeginConnect(IPAddress.Loopback, MuxPort, null, null);
                using (var wait = connection.AsyncWaitHandle)
                {
                    if (!wait.WaitOne(500)) throw new IOException("Apple Mobile Device Service did not respond.");
                    client.EndConnect(connection);
                }
                return client.GetStream();
            }
            catch
            {
                client.Close();
                throw;
            }
        }

        internal static string RequestRecovery(int family, int group)
        {
            return RequestRecovery(family, group, Connect);
        }

        // A null result means the request may have been sent. USB confirms the mode.
        internal static string RequestRecovery(int family, int group, Func<Stream> openStream)
        {
            const string connectionHelp = "Connect one device with a USB data cable. Unlock it and check that it appears in Apple Devices or iTunes.";
            bool sending = false;
            try
            {
                List<int> devices = ListUsbDevices(openStream);
                if (devices.Count == 0) return connectionHelp;
                if (devices.Count != 1) return "Disconnect the other Apple devices, then try again.";
                using (var stream = OpenLockdown(devices[0], openStream))
                {
                    DeviceProfile profile = DeviceProfile.Resolve(ReadProduct(stream));
                    if (profile == null || profile.Group < 0)
                        return "Windows could not identify the model. Unlock the device and check Apple Devices or iTunes.";
                    if (profile.Family != family || profile.Group != group)
                        return "The connected device is " + profile.Name + ". Select its guide and try again.";

                    sending = true;
                    XElement response = LockdownRequest(stream, "EnterRecovery");
                    if (Get(response, "Error") != null || (string)Get(response, "Result") == "Failure")
                        return "The device declined Recovery Mode. Unlock it, accept Trust if prompted, and try again.";
                    return null;
                }
            }
            catch (IOException) { return sending ? null : connectionHelp; }
            catch (SocketException) { return sending ? null : connectionHelp; }
            catch (XmlException) { return sending ? null : connectionHelp; }
        }

        private static List<int> ListUsbDevices(Func<Stream> openStream)
        {
            using (var stream = openStream())
            {
                SendMux(stream, 1, "ListDevices");
                return ReadUsbDevices(ReadMux(stream, 1));
            }
        }

        private static Stream OpenLockdown(int id, Func<Stream> openStream)
        {
            var stream = openStream();
            try
            {
                int port = unchecked((ushort)IPAddress.HostToNetworkOrder(LockdownPort));
                SendMux(stream, 2, "Connect", Field("DeviceID", "integer", id), Field("PortNumber", "integer", port));
                if ((string)Get(ReadMux(stream, 2), "Number") != "0")
                    throw new IOException("Apple Mobile Device Service could not connect to the device.");
                return stream;
            }
            catch
            {
                stream.Dispose();
                throw;
            }
        }

        private static string ReadProduct(Stream stream)
        {
            var value = Get(LockdownRequest(stream, "GetValue", Field("Key", "string", "ProductType")), "Value");
            return value != null && value.Name == "string" && value.Value.Length <= 32 ? value.Value : null;
        }

        private static XElement LockdownRequest(Stream stream, string request, params object[] fields)
        {
            byte[] payload = Plist(Field("Label", "string", "DFU Guide"), Field("Request", "string", request), fields);
            byte[] length = BitConverter.GetBytes(IPAddress.HostToNetworkOrder(payload.Length));
            stream.Write(length, 0, length.Length);
            stream.Write(payload, 0, payload.Length);
            int count = IPAddress.NetworkToHostOrder(BitConverter.ToInt32(ReadBytes(stream, 4), 0));
            return ReadPlist(ReadBytes(stream, count));
        }

        private static void SendMux(Stream stream, int tag, string message, params object[] values)
        {
            byte[] payload = Plist(Field("MessageType", "string", message),
                Field("ClientVersionString", "string", "DFU Guide 2"),
                Field("ProgName", "string", "DFU Guide"),
                Field("kLibUSBMuxVersion", "integer", 3), values);
            var writer = new BinaryWriter(stream, Encoding.UTF8, true);
            writer.Write(payload.Length + 16);
            writer.Write(1);
            writer.Write(8);
            writer.Write(tag);
            writer.Write(payload);
            writer.Flush();
        }

        private static XElement ReadMux(Stream stream, int tag)
        {
            byte[] header = ReadBytes(stream, 16);
            int length = BitConverter.ToInt32(header, 0);
            if (length < 16 || BitConverter.ToInt32(header, 4) != 1 ||
                BitConverter.ToInt32(header, 8) != 8 || BitConverter.ToInt32(header, 12) != tag)
                throw new IOException("Unexpected Apple device service response.");
            return ReadPlist(ReadBytes(stream, length - 16));
        }

        internal static List<int> ReadUsbDevices(XElement reply)
        {
            var list = Get(reply, "DeviceList");
            var devices = new HashSet<int>();
            if (list != null && list.Name == "array")
            {
                foreach (XElement device in list.Elements("dict"))
                {
                    var props = Get(device, "Properties");
                    if ((string)Get(props, "ConnectionType") != "USB") continue;
                    int id;
                    if (int.TryParse((string)(Get(device, "DeviceID") ?? Get(props, "DeviceID")),
                        NumberStyles.None, CultureInfo.InvariantCulture, out id) && id > 0) devices.Add(id);
                }
            }
            return devices.ToList();
        }

        private static XElement[] Field(string key, string type, object value)
        {
            return new[] { new XElement("key", key), new XElement(type, value) };
        }

        private static byte[] Plist(params object[] values)
        {
            var doc = new XElement("plist", new XAttribute("version", "1.0"), new XElement("dict", values));
            return Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" + doc.ToString(SaveOptions.DisableFormatting));
        }

        private static XElement ReadPlist(byte[] data)
        {
            using (var memory = new MemoryStream(data, false))
            using (var xml = XmlReader.Create(memory, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null }))
            {
                return XElement.Load(xml).Element("dict");
            }
        }

        private static XElement Get(XElement dictionary, string key)
        {
            if (dictionary == null || dictionary.Name != "dict") return null;
            foreach (var element in dictionary.Elements("key"))
                if (element.Value == key) return element.ElementsAfterSelf().FirstOrDefault();
            return null;
        }

        private static byte[] ReadBytes(Stream stream, int length)
        {
            if (length < 1 || length > MaxMessage) throw new IOException("Invalid Apple device message length.");
            byte[] bytes = new byte[length];
            int offset = 0;
            while (offset < length)
            {
                int n = stream.Read(bytes, offset, length - offset);
                if (n == 0) throw new EndOfStreamException();
                offset += n;
            }
            return bytes;
        }
    }
}
