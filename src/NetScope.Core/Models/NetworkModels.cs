namespace NetScope.Core.Models;

public enum DeviceType
{
    Unknown,
    Router,
    Desktop,
    Laptop,
    Phone,
    Tablet,
    SmartTv,
    IoT,
    Printer,
    NasServer,
    Console,
    Speaker,
    NetworkSwitch
}

public enum RiskLevel
{
    Info,
    Low,
    Medium,
    High
}

public enum EventSeverity
{
    Info,
    Warning,
    Alert
}

public sealed class PortResult
{
    public int Port { get; set; }
    public string ServiceName { get; set; } = string.Empty;
    public RiskLevel Risk { get; set; } = RiskLevel.Info;
    public string RiskReason { get; set; } = string.Empty;
    public string Banner { get; set; } = string.Empty;
}

public sealed class NetworkDevice
{
    public string MacAddress { get; set; } = string.Empty;
    public string IpAddress { get; set; } = string.Empty;
    public string Hostname { get; set; } = string.Empty;
    public string CustomName { get; set; } = string.Empty;
    public string Vendor { get; set; } = "Unknown Vendor";
    public DeviceType DeviceType { get; set; } = DeviceType.Unknown;
    public bool IsOnline { get; set; }
    public bool IsTrusted { get; set; }
    public bool IsGateway { get; set; }
    public bool IsLocalHost { get; set; }
    public bool IsRandomizedMac { get; set; }
    public string Notes { get; set; } = string.Empty;
    public long LatencyMs { get; set; } = -1;
    public DateTime FirstSeen { get; set; } = DateTime.UtcNow;
    public DateTime LastSeen { get; set; } = DateTime.UtcNow;
    public List<PortResult> OpenPorts { get; set; } = [];
    public List<string> DiscoveredServices { get; set; } = [];

    public string DisplayName =>
        !string.IsNullOrWhiteSpace(CustomName) ? CustomName :
        !string.IsNullOrWhiteSpace(Hostname) ? Hostname :
        !string.IsNullOrWhiteSpace(Vendor) && Vendor != "Unknown Vendor" ? $"{Vendor} ({IpAddress})" :
        IpAddress;
}

public sealed class NetworkAdapterInfo
{
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string InterfaceType { get; set; } = string.Empty;
    public string LocalIp { get; set; } = string.Empty;
    public string SubnetMask { get; set; } = string.Empty;
    public int PrefixLength { get; set; }
    public string Cidr { get; set; } = string.Empty;
    public string GatewayIp { get; set; } = string.Empty;
    public string GatewayMac { get; set; } = string.Empty;
    public List<string> DnsServers { get; set; } = [];
    public string MacAddress { get; set; } = string.Empty;
    public long LinkSpeedMbps { get; set; }
    public string WifiSsid { get; set; } = string.Empty;
    public string WifiBssid { get; set; } = string.Empty;
    public int? WifiSignalPercent { get; set; }
    public string WifiChannel { get; set; } = string.Empty;
    public string WifiRadio { get; set; } = string.Empty;
}

public sealed class PublicIpInfo
{
    public string Ip { get; set; } = "Unavailable";
    public string Isp { get; set; } = "Unknown";
    public string Org { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public string Region { get; set; } = string.Empty;
    public string Country { get; set; } = string.Empty;
    public string LocationDisplay =>
        string.Join(", ", new[] { City, Region, Country }.Where(s => !string.IsNullOrWhiteSpace(s)));
}

public sealed class NetworkEvent
{
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public string EventType { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Details { get; set; } = string.Empty;
    public string MacAddress { get; set; } = string.Empty;
    public string IpAddress { get; set; } = string.Empty;
    public EventSeverity Severity { get; set; } = EventSeverity.Info;
}

public sealed class SecurityAlert
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public RiskLevel Severity { get; set; } = RiskLevel.Medium;
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string TargetIp { get; set; } = string.Empty;
    public string TargetMac { get; set; } = string.Empty;
}

public sealed class ScanProgress
{
    public int Completed { get; set; }
    public int Total { get; set; }
    public int FoundDevices { get; set; }
    public string Stage { get; set; } = string.Empty;
    public double Percent => Total > 0 ? Math.Clamp((double)Completed / Total * 100.0, 0, 100) : 0;
}

public sealed class PingSample
{
    public int Sequence { get; set; }
    public bool Success { get; set; }
    public long RoundtripMs { get; set; }
    public int Ttl { get; set; }
    public string Status { get; set; } = string.Empty;
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}

public sealed class TracerouteHop
{
    public int HopNumber { get; set; }
    public string IpAddress { get; set; } = "*";
    public string Hostname { get; set; } = string.Empty;
    public long? RoundtripMs { get; set; }
    public string Status { get; set; } = string.Empty;
}

public sealed class DnsRecordResult
{
    public string RecordType { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public uint Ttl { get; set; }
}

public sealed class SpeedTestProgress
{
    public string Stage { get; set; } = string.Empty;
    public double CurrentMbps { get; set; }
    public double ProgressPercent { get; set; }
}

public sealed class SpeedTestResult
{
    public double PingMs { get; set; }
    public double JitterMs { get; set; }
    public double DownloadMbps { get; set; }
    public double UploadMbps { get; set; }
    public string Server { get; set; } = "Cloudflare Edge";
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}

public sealed class AppSettings
{
    public bool AutoScanEnabled { get; set; } = true;
    public int AutoScanIntervalMinutes { get; set; } = 5;
    public bool NotifyOnNewDevice { get; set; } = true;
    public bool NotifyOnOutage { get; set; } = true;
    public bool MinimizeToTray { get; set; } = true;
    public bool ProbeCommonPortsDuringScan { get; set; } = false;
    public string CustomDnsServer { get; set; } = "1.1.1.1";
}

public sealed class PersistedState
{
    public AppSettings Settings { get; set; } = new();
    public List<NetworkDevice> Devices { get; set; } = [];
    public List<NetworkEvent> Events { get; set; } = [];
    public List<SecurityAlert> Alerts { get; set; } = [];
    public string LastKnownGatewayIp { get; set; } = string.Empty;
    public string LastKnownGatewayMac { get; set; } = string.Empty;
    public SpeedTestResult? LastSpeedTest { get; set; }
}
