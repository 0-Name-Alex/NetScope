using NetScope.Core.Models;

namespace NetScope.Core.Services;

public static class OuiDatabase
{
    private static readonly Dictionary<string, string> Prefixes = new(StringComparer.OrdinalIgnoreCase)
    {
        // Apple
        ["00:03:93"] = "Apple", ["00:0A:95"] = "Apple", ["00:14:51"] = "Apple", ["00:1B:63"] = "Apple",
        ["00:1E:C2"] = "Apple", ["00:23:DF"] = "Apple", ["00:25:00"] = "Apple", ["00:26:BB"] = "Apple",
        ["04:0C:CE"] = "Apple", ["04:DB:56"] = "Apple", ["14:10:9F"] = "Apple", ["18:E7:F4"] = "Apple",
        ["20:C9:D0"] = "Apple", ["28:CF:E9"] = "Apple", ["34:36:3B"] = "Apple", ["3C:15:C2"] = "Apple",
        ["40:A6:D9"] = "Apple", ["48:D7:05"] = "Apple", ["54:26:96"] = "Apple", ["5C:F9:38"] = "Apple",
        ["60:03:08"] = "Apple", ["68:5B:35"] = "Apple", ["70:56:81"] = "Apple", ["78:31:C1"] = "Apple",
        ["80:E6:50"] = "Apple", ["88:66:5A"] = "Apple", ["8C:85:90"] = "Apple", ["98:01:A7"] = "Apple",
        ["A4:5E:60"] = "Apple", ["AC:BC:32"] = "Apple", ["B8:E8:56"] = "Apple", ["C8:2A:14"] = "Apple",
        ["D0:E1:40"] = "Apple", ["DC:A9:04"] = "Apple", ["E0:AC:CB"] = "Apple", ["F0:18:98"] = "Apple",
        ["F4:5C:89"] = "Apple", ["FC:E9:98"] = "Apple",

        // Samsung
        ["00:07:AB"] = "Samsung", ["00:12:FB"] = "Samsung", ["00:15:99"] = "Samsung", ["00:1A:8A"] = "Samsung",
        ["00:21:19"] = "Samsung", ["00:24:54"] = "Samsung", ["08:D4:2B"] = "Samsung", ["10:1D:C0"] = "Samsung",
        ["18:3A:2D"] = "Samsung", ["24:4B:81"] = "Samsung", ["30:19:66"] = "Samsung", ["38:01:95"] = "Samsung",
        ["40:0E:85"] = "Samsung", ["50:32:75"] = "Samsung", ["5C:0A:5B"] = "Samsung", ["68:EB:AE"] = "Samsung",
        ["78:47:1D"] = "Samsung", ["84:25:DB"] = "Samsung", ["94:35:0A"] = "Samsung", ["A8:06:00"] = "Samsung",
        ["B4:3A:28"] = "Samsung", ["C4:73:1E"] = "Samsung", ["D0:22:BE"] = "Samsung", ["E4:7C:F9"] = "Samsung",
        ["F0:25:B7"] = "Samsung",

        // Google / Nest
        ["00:1A:11"] = "Google", ["3C:5A:B4"] = "Google", ["54:60:09"] = "Google", ["6C:AD:F8"] = "Google",
        ["94:EB:2C"] = "Google", ["A4:77:33"] = "Google", ["D4:F5:47"] = "Google", ["E4:F0:42"] = "Google",
        ["F4:F5:D8"] = "Google", ["F4:F5:E8"] = "Google", ["18:B4:30"] = "Nest Labs", ["64:16:66"] = "Nest Labs",

        // Intel
        ["00:02:B3"] = "Intel", ["00:15:17"] = "Intel", ["00:1B:21"] = "Intel", ["00:1E:67"] = "Intel",
        ["00:21:6A"] = "Intel", ["00:24:D7"] = "Intel", ["18:5E:0F"] = "Intel", ["34:13:E8"] = "Intel",
        ["48:51:B7"] = "Intel", ["5C:87:9C"] = "Intel", ["68:05:CA"] = "Intel", ["7C:B2:7D"] = "Intel",
        ["80:86:F2"] = "Intel", ["8C:8D:28"] = "Intel", ["A4:4C:C8"] = "Intel", ["B4:6B:FC"] = "Intel",
        ["C8:5B:76"] = "Intel", ["D4:3D:7E"] = "Intel", ["E4:B3:18"] = "Intel", ["F8:63:3F"] = "Intel",

        // Realtek
        ["00:E0:4C"] = "Realtek", ["10:7B:44"] = "Realtek", ["2C:4D:54"] = "Realtek", ["4C:ED:FB"] = "Realtek",
        ["52:54:00"] = "QEMU/KVM", ["74:D4:35"] = "Realtek", ["80:FA:5B"] = "Realtek", ["B0:6E:BF"] = "Realtek",
        ["D4:3D:7E"] = "Intel", ["E0:3F:49"] = "ASUSTek",

        // Microsoft / Xbox
        ["00:03:FF"] = "Microsoft", ["00:15:5D"] = "Microsoft Hyper-V", ["00:50:F2"] = "Microsoft",
        ["28:18:78"] = "Microsoft", ["50:1A:C5"] = "Microsoft", ["60:45:BD"] = "Microsoft", ["7C:1E:52"] = "Microsoft",
        ["98:5F:D3"] = "Microsoft", ["C8:3F:26"] = "Microsoft",

        // Espressif (ESP32 / ESP8266)
        ["18:FE:34"] = "Espressif", ["24:0A:C4"] = "Espressif", ["24:62:AB"] = "Espressif", ["24:6F:28"] = "Espressif",
        ["30:AE:A4"] = "Espressif", ["3C:61:05"] = "Espressif", ["3C:71:BF"] = "Espressif", ["40:F5:20"] = "Espressif",
        ["48:3F:DA"] = "Espressif", ["5C:CF:7F"] = "Espressif", ["60:01:94"] = "Espressif", ["7C:9E:BD"] = "Espressif",
        ["84:0D:8E"] = "Espressif", ["84:CC:A8"] = "Espressif", ["94:B9:7E"] = "Espressif", ["A0:20:A6"] = "Espressif",
        ["A4:CF:12"] = "Espressif", ["B4:E6:2D"] = "Espressif", ["BC:DD:C2"] = "Espressif", ["C4:4F:33"] = "Espressif",
        ["CC:50:E3"] = "Espressif", ["D8:A0:1D"] = "Espressif", ["DC:4F:22"] = "Espressif", ["EC:FA:BC"] = "Espressif",
        ["F4:CF:A2"] = "Espressif",

        // Raspberry Pi
        ["B8:27:EB"] = "Raspberry Pi", ["DC:A6:32"] = "Raspberry Pi", ["E4:5F:01"] = "Raspberry Pi",
        ["D8:3A:DD"] = "Raspberry Pi", ["2C:CF:67"] = "Raspberry Pi",

        // Routers & Networking
        ["00:0F:B5"] = "Netgear", ["00:14:6C"] = "Netgear", ["20:4E:7F"] = "Netgear", ["84:1B:5E"] = "Netgear",
        ["A0:63:91"] = "Netgear", ["C0:3F:0E"] = "Netgear",
        ["00:1D:0F"] = "TP-Link", ["14:CC:20"] = "TP-Link", ["18:A6:F7"] = "TP-Link", ["50:C7:BF"] = "TP-Link",
        ["60:E3:27"] = "TP-Link", ["74:DA:88"] = "TP-Link", ["98:DA:C4"] = "TP-Link", ["B0:4E:26"] = "TP-Link",
        ["C0:25:E9"] = "TP-Link", ["D8:07:B6"] = "TP-Link", ["E8:DE:27"] = "TP-Link", ["F4:F2:6D"] = "TP-Link",
        ["00:17:31"] = "ASUSTek", ["04:92:26"] = "ASUSTek", ["10:C3:7B"] = "ASUSTek", ["2C:56:DC"] = "ASUSTek",
        ["38:2C:4A"] = "ASUSTek", ["50:46:5D"] = "ASUSTek", ["AC:22:0B"] = "ASUSTek", ["F8:32:E4"] = "ASUSTek",
        ["00:14:BF"] = "Linksys", ["00:18:F8"] = "Linksys", ["20:AA:4B"] = "Linksys", ["C0:56:27"] = "Linksys",
        ["00:1B:11"] = "D-Link", ["1C:7E:E5"] = "D-Link", ["28:10:7B"] = "D-Link", ["B8:A3:86"] = "D-Link",
        ["00:27:22"] = "Ubiquiti", ["04:18:D6"] = "Ubiquiti", ["18:E8:29"] = "Ubiquiti", ["24:5A:4C"] = "Ubiquiti",
        ["44:D9:E7"] = "Ubiquiti", ["68:D7:9A"] = "Ubiquiti", ["74:83:C2"] = "Ubiquiti", ["80:2A:A8"] = "Ubiquiti",
        ["B4:FB:E4"] = "Ubiquiti", ["DC:9F:DB"] = "Ubiquiti", ["F0:9F:C2"] = "Ubiquiti",
        ["00:0C:42"] = "MikroTik", ["4C:5E:0C"] = "MikroTik", ["64:D1:54"] = "MikroTik", ["D4:CA:6D"] = "MikroTik",
        ["00:00:0C"] = "Cisco", ["00:1A:A1"] = "Cisco", ["00:26:0B"] = "Cisco", ["58:97:1E"] = "Cisco",

        // PC OEMs
        ["00:14:22"] = "Dell", ["14:FE:B5"] = "Dell", ["18:03:73"] = "Dell", ["24:B6:FD"] = "Dell",
        ["54:BF:64"] = "Dell", ["B8:CA:3A"] = "Dell", ["F8:BC:12"] = "Dell",
        ["00:1A:4B"] = "HP", ["00:21:5A"] = "HP", ["3C:D9:2B"] = "HP", ["9C:B6:54"] = "HP", ["D4:85:64"] = "HP",
        ["00:09:6B"] = "Lenovo", ["28:D2:44"] = "Lenovo", ["54:EE:75"] = "Lenovo", ["98:FA:9B"] = "Lenovo",

        // Mobile & Consumer
        ["04:4B:ED"] = "Xiaomi", ["14:F6:5A"] = "Xiaomi", ["28:6C:07"] = "Xiaomi", ["34:CE:00"] = "Xiaomi",
        ["64:09:80"] = "Xiaomi", ["78:11:DC"] = "Xiaomi", ["8C:BE:BE"] = "Xiaomi", ["F8:A4:5F"] = "Xiaomi",
        ["AC:37:43"] = "HTC", ["94:65:2D"] = "OnePlus", ["C0:EE:FB"] = "OnePlus",
        ["00:04:4B"] = "NVIDIA", ["48:B0:2D"] = "NVIDIA",
        ["00:04:1F"] = "Sony", ["00:19:C5"] = "Sony", ["28:0D:FC"] = "Sony", ["70:9E:29"] = "Sony",
        ["00:1E:75"] = "LG", ["10:68:3F"] = "LG", ["34:4D:F7"] = "LG", ["A8:23:FE"] = "LG",
        ["00:09:BF"] = "Nintendo", ["00:17:AB"] = "Nintendo", ["7C:BB:8A"] = "Nintendo", ["98:B6:E9"] = "Nintendo",

        // Smart Home / Media / NAS / Printers
        ["00:FC:8B"] = "Amazon", ["18:74:2E"] = "Amazon", ["34:D2:70"] = "Amazon", ["44:65:0D"] = "Amazon",
        ["68:37:E9"] = "Amazon", ["74:C2:46"] = "Amazon", ["84:D6:D0"] = "Amazon", ["F0:D2:F1"] = "Amazon",
        ["00:0D:4B"] = "Roku", ["B0:A7:37"] = "Roku", ["D8:31:34"] = "Roku",
        ["00:0E:58"] = "Sonos", ["34:7E:5C"] = "Sonos", ["5C:AA:FD"] = "Sonos", ["94:9F:3E"] = "Sonos",
        ["00:17:88"] = "Philips Hue", ["EC:B5:FA"] = "Philips Hue",
        ["00:11:32"] = "Synology", ["00:08:9B"] = "QNAP", ["24:5E:BE"] = "QNAP",
        ["00:1B:A9"] = "Brother", ["00:80:77"] = "Brother", ["00:00:48"] = "Epson", ["00:1E:8F"] = "Canon",

        // Virtualization
        ["00:0C:29"] = "VMware", ["00:50:56"] = "VMware", ["08:00:27"] = "VirtualBox"
    };

    public static string LookupVendor(string macAddress)
    {
        if (string.IsNullOrWhiteSpace(macAddress))
            return "Unknown Vendor";

        var normalized = NormalizeMac(macAddress);
        if (normalized.Length >= 8 && Prefixes.TryGetValue(normalized[..8], out var vendor))
            return vendor;

        if (IsLocallyAdministered(normalized))
            return "Private / Randomized MAC";

        return "Unknown Vendor";
    }

    public static bool IsLocallyAdministered(string macAddress)
    {
        var normalized = NormalizeMac(macAddress);
        if (normalized.Length < 2)
            return false;

        if (byte.TryParse(normalized[..2], System.Globalization.NumberStyles.HexNumber, null, out var firstByte))
            return (firstByte & 0x02) != 0;

        return false;
    }

    public static string NormalizeMac(string macAddress)
    {
        var hex = new string(macAddress.Where(Uri.IsHexDigit).ToArray()).ToUpperInvariant();
        if (hex.Length != 12)
            return macAddress.Trim().ToUpperInvariant();

        return string.Join(":", Enumerable.Range(0, 6).Select(i => hex.Substring(i * 2, 2)));
    }

    public static DeviceType InferDeviceType(
        string vendor,
        string hostname,
        IEnumerable<string> services,
        bool isGateway,
        bool isLocalHost)
    {
        if (isGateway)
            return DeviceType.Router;

        var host = hostname.ToLowerInvariant();
        var vend = vendor.ToLowerInvariant();
        var svc = string.Join(" ", services).ToLowerInvariant();

        if (host.Contains("router") || host.Contains("gateway") || vend is "ubiquiti" or "mikrotik" or "cisco")
            return DeviceType.Router;

        if (vend is "tp-link" or "netgear" or "linksys" or "d-link")
            return DeviceType.NetworkSwitch;

        if (vend is "synology" or "qnap" || host.Contains("nas"))
            return DeviceType.NasServer;

        if (vend is "brother" or "epson" or "canon" || svc.Contains("ipp") || svc.Contains("printer") || host.Contains("print"))
            return DeviceType.Printer;

        if (vend is "roku" || svc.Contains("googlecast") || svc.Contains("chromecast") || host.Contains("tv") || host.Contains("bravia"))
            return DeviceType.SmartTv;

        if (vend is "sonos" || host.Contains("echo") || host.Contains("homepod") || svc.Contains("airplay"))
            return DeviceType.Speaker;

        if (vend is "nintendo" || host.Contains("xbox") || host.Contains("playstation") || host.Contains("ps5"))
            return DeviceType.Console;

        if (vend is "espressif" or "raspberry pi" or "philips hue" or "nest labs" || host.Contains("esp") || host.Contains("tasmota"))
            return DeviceType.IoT;

        if (host.Contains("iphone") || host.Contains("android") || host.Contains("galaxy") || host.Contains("pixel") || host.Contains("oneplus"))
            return DeviceType.Phone;

        if (host.Contains("ipad") || host.Contains("tab"))
            return DeviceType.Tablet;

        if (host.Contains("macbook") || host.Contains("laptop") || host.Contains("thinkpad"))
            return DeviceType.Laptop;

        if (isLocalHost || vend is "dell" or "hp" or "lenovo" or "intel" or "realtek" or "microsoft" or "vmware" or "virtualbox")
            return DeviceType.Desktop;

        if (vend is "apple" or "samsung" or "xiaomi" or "oneplus")
            return DeviceType.Phone;

        return DeviceType.Unknown;
    }
}
