using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.RegularExpressions;
using NetScope.Core.Models;

namespace NetScope.Core.Services;

public sealed partial class NetworkInfoService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(5) };

    public List<NetworkAdapterInfo> GetActiveAdapters()
    {
        var list = new List<NetworkAdapterInfo>();

        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up)
                continue;
            if (nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                continue;

            var props = nic.GetIPProperties();
            var ipv4 = props.UnicastAddresses
                .FirstOrDefault(u => u.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(u.Address));

            if (ipv4 is null)
                continue;

            var mask = ipv4.IPv4Mask ?? IPAddress.Parse("255.255.255.0");
            var prefix = CountBits(mask);
            var networkAddr = GetNetworkAddress(ipv4.Address, mask);

            var gatewayIp = props.GatewayAddresses
                .FirstOrDefault(g => g.Address.AddressFamily == AddressFamily.InterNetwork)?.Address.ToString() ?? string.Empty;

            var gatewayMac = string.Empty;
            if (IPAddress.TryParse(gatewayIp, out var gwIpObj))
                gatewayMac = NativeArp.ResolveMac(gwIpObj, ipv4.Address) ?? string.Empty;

            var dns = props.DnsAddresses
                .Where(d => d.AddressFamily == AddressFamily.InterNetwork)
                .Select(d => d.ToString())
                .Distinct()
                .ToList();

            var info = new NetworkAdapterInfo
            {
                Name = nic.Name,
                Description = nic.Description,
                InterfaceType = nic.NetworkInterfaceType.ToString(),
                LocalIp = ipv4.Address.ToString(),
                SubnetMask = mask.ToString(),
                PrefixLength = prefix,
                Cidr = $"{networkAddr}/{prefix}",
                GatewayIp = gatewayIp,
                GatewayMac = gatewayMac,
                DnsServers = dns,
                MacAddress = OuiDatabase.NormalizeMac(nic.GetPhysicalAddress().ToString()),
                LinkSpeedMbps = nic.Speed > 0 ? nic.Speed / 1_000_000 : 0
            };

            list.Add(info);
        }

        // Prefer adapters with a default gateway first
        return list
            .OrderByDescending(a => !string.IsNullOrEmpty(a.GatewayIp))
            .ThenByDescending(a => a.LinkSpeedMbps)
            .ToList();
    }

    public async Task EnrichWifiDetailsAsync(NetworkAdapterInfo adapter, CancellationToken ct = default)
    {
        if (!adapter.InterfaceType.Contains("Wireless", StringComparison.OrdinalIgnoreCase))
            return;

        try
        {
            var psi = new ProcessStartInfo("netsh", "wlan show interfaces")
            {
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            if (proc is null) return;

            var output = await proc.StandardOutput.ReadToEndAsync(ct);
            await proc.WaitForExitAsync(ct);

            foreach (var line in output.Split('\n'))
            {
                var idx = line.IndexOf(':');
                if (idx < 0) continue;

                var key = line[..idx].Trim();
                var val = line[(idx + 1)..].Trim();

                if (key.Equals("SSID", StringComparison.OrdinalIgnoreCase))
                    adapter.WifiSsid = val;
                else if (key.Equals("BSSID", StringComparison.OrdinalIgnoreCase))
                    adapter.WifiBssid = OuiDatabase.NormalizeMac(val);
                else if (key.Equals("Channel", StringComparison.OrdinalIgnoreCase))
                    adapter.WifiChannel = val;
                else if (key.Equals("Radio type", StringComparison.OrdinalIgnoreCase))
                    adapter.WifiRadio = val;
                else if (key.Equals("Signal", StringComparison.OrdinalIgnoreCase))
                {
                    var match = DigitsRegex().Match(val);
                    if (match.Success && int.TryParse(match.Value, out var pct))
                        adapter.WifiSignalPercent = pct;
                }
            }
        }
        catch
        {
            // Ignore netsh failure
        }
    }

    public async Task<PublicIpInfo> GetPublicIpInfoAsync(CancellationToken ct = default)
    {
        try
        {
            var json = await Http.GetStringAsync("https://ipwho.is/", ct);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.TryGetProperty("success", out var ok) && ok.GetBoolean())
            {
                var isp = string.Empty;
                var org = string.Empty;
                if (root.TryGetProperty("connection", out var conn))
                {
                    isp = conn.TryGetProperty("isp", out var i) ? i.GetString() ?? "" : "";
                    org = conn.TryGetProperty("org", out var o) ? o.GetString() ?? "" : "";
                }

                return new PublicIpInfo
                {
                    Ip = root.TryGetProperty("ip", out var ip) ? ip.GetString() ?? "Unknown" : "Unknown",
                    Isp = string.IsNullOrWhiteSpace(isp) ? "Unknown ISP" : isp,
                    Org = org,
                    City = root.TryGetProperty("city", out var city) ? city.GetString() ?? "" : "",
                    Region = root.TryGetProperty("region", out var reg) ? reg.GetString() ?? "" : "",
                    Country = root.TryGetProperty("country", out var c) ? c.GetString() ?? "" : ""
                };
            }
        }
        catch
        {
            // Fallback to simple ipify
        }

        try
        {
            var ip = (await Http.GetStringAsync("https://api.ipify.org", ct)).Trim();
            return new PublicIpInfo { Ip = ip, Isp = "Public IP detected" };
        }
        catch
        {
            return new PublicIpInfo { Ip = "Offline / Unavailable", Isp = "No Internet" };
        }
    }

    public static List<IPAddress> EnumerateSubnetHosts(string localIpStr, string maskStr, int maxHosts = 1022)
    {
        var result = new List<IPAddress>();
        if (!IPAddress.TryParse(localIpStr, out var localIp) || !IPAddress.TryParse(maskStr, out var mask))
            return result;

        var ipBytes = localIp.GetAddressBytes();
        var maskBytes = mask.GetAddressBytes();
        if (BitConverter.IsLittleEndian)
        {
            Array.Reverse(ipBytes);
            Array.Reverse(maskBytes);
        }

        var ipUint = BitConverter.ToUInt32(ipBytes, 0);
        var maskUint = BitConverter.ToUInt32(maskBytes, 0);
        var network = ipUint & maskUint;
        var broadcast = network | ~maskUint;

        var total = broadcast > network + 1 ? broadcast - network - 1 : 0;
        if (total == 0) return result;

        // If subnet is huge (e.g. /16), scan the /24 around localIp
        if (total > maxHosts)
        {
            var slash24Net = ipUint & 0xFFFFFF00u;
            network = slash24Net;
            broadcast = slash24Net | 0x000000FFu;
        }

        for (var addr = network + 1; addr < broadcast; addr++)
        {
            var bytes = BitConverter.GetBytes(addr);
            if (BitConverter.IsLittleEndian)
                Array.Reverse(bytes);
            result.Add(new IPAddress(bytes));
        }

        return result;
    }

    private static int CountBits(IPAddress mask)
    {
        var count = 0;
        foreach (var b in mask.GetAddressBytes())
            count += System.Numerics.BitOperations.PopCount(b);
        return count;
    }

    private static IPAddress GetNetworkAddress(IPAddress ip, IPAddress mask)
    {
        var ipB = ip.GetAddressBytes();
        var mB = mask.GetAddressBytes();
        var netB = new byte[4];
        for (var i = 0; i < 4; i++)
            netB[i] = (byte)(ipB[i] & mB[i]);
        return new IPAddress(netB);
    }

    [GeneratedRegex(@"\d+")]
    private static partial Regex DigitsRegex();
}
