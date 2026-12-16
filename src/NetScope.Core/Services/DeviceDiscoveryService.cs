using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using NetScope.Core.Models;

namespace NetScope.Core.Services;

public sealed class DeviceDiscoveryService
{
    private static readonly int[] QuickProbePorts = [80, 443, 445, 22, 3389, 8008, 62078, 5353];

    public async Task<List<NetworkDevice>> ScanNetworkAsync(
        NetworkAdapterInfo adapter,
        bool probeCommonPorts,
        IProgress<ScanProgress>? progress = null,
        CancellationToken ct = default)
    {
        var hosts = NetworkInfoService.EnumerateSubnetHosts(adapter.LocalIp, adapter.SubnetMask);
        var localIpObj = IPAddress.Parse(adapter.LocalIp);

        var discovered = new ConcurrentDictionary<string, NetworkDevice>(StringComparer.OrdinalIgnoreCase);
        var completed = 0;

        progress?.Report(new ScanProgress
        {
            Completed = 0,
            Total = hosts.Count,
            FoundDevices = 0,
            Stage = $"Sweeping {adapter.Cidr} ({hosts.Count} hosts)..."
        });

        // Kick off SSDP & mDNS passive/active discovery in parallel
        var ssdpTask = DiscoverSsdpAsync(ct);

        using var semaphore = new SemaphoreSlim(64);
        var tasks = hosts.Select(async ip =>
        {
            await semaphore.WaitAsync(ct);
            try
            {
                var ipStr = ip.ToString();
                var isLocal = ipStr == adapter.LocalIp;
                var isGateway = ipStr == adapter.GatewayIp;

                long latency = -1;
                var reachable = isLocal;

                if (!isLocal)
                {
                    try
                    {
                        using var ping = new Ping();
                        var reply = await ping.SendPingAsync(ip, 350);
                        if (reply.Status == IPStatus.Success)
                        {
                            reachable = true;
                            latency = reply.RoundtripTime;
                        }
                    }
                    catch
                    {
                        // Ignore ping errors
                    }
                }
                else
                {
                    latency = 0;
                }

                // Resolve MAC via SendARP (works even if ICMP is firewalled)
                string? mac = isLocal
                    ? adapter.MacAddress
                    : await Task.Run(() => NativeArp.ResolveMac(ip, localIpObj), ct);

                if (!reachable && string.IsNullOrEmpty(mac))
                {
                    // Quick TCP probe on common ports to wake ARP / detect firewalled hosts
                    if (await QuickTcpProbeAsync(ip, ct))
                    {
                        reachable = true;
                        mac = await Task.Run(() => NativeArp.ResolveMac(ip, localIpObj), ct);
                    }
                }

                if (reachable || !string.IsNullOrEmpty(mac))
                {
                    var normalizedMac = string.IsNullOrEmpty(mac) ? $"NO-MAC-{ipStr}" : OuiDatabase.NormalizeMac(mac);
                    var vendor = string.IsNullOrEmpty(mac) ? "Unknown Vendor" : OuiDatabase.LookupVendor(normalizedMac);
                    var isRand = !string.IsNullOrEmpty(mac) && OuiDatabase.IsLocallyAdministered(normalizedMac);

                    var device = new NetworkDevice
                    {
                        IpAddress = ipStr,
                        MacAddress = normalizedMac,
                        Vendor = vendor,
                        IsRandomizedMac = isRand,
                        IsOnline = true,
                        IsGateway = isGateway,
                        IsLocalHost = isLocal,
                        IsTrusted = isLocal || isGateway,
                        LatencyMs = latency,
                        FirstSeen = DateTime.UtcNow,
                        LastSeen = DateTime.UtcNow
                    };

                    discovered[ipStr] = device;
                }
            }
            finally
            {
                var done = Interlocked.Increment(ref completed);
                if (done % 10 == 0 || done == hosts.Count)
                {
                    progress?.Report(new ScanProgress
                    {
                        Completed = done,
                        Total = hosts.Count,
                        FoundDevices = discovered.Count,
                        Stage = $"Scanning subnet ({done}/{hosts.Count})..."
                    });
                }
                semaphore.Release();
            }
        });

        await Task.WhenAll(tasks);

        // Merge OS ARP table entries just in case
        var osArp = await NativeArp.ReadOsArpTableAsync(ct);
        foreach (var kv in osArp)
        {
            if (!discovered.ContainsKey(kv.Key) && hosts.Any(h => h.ToString() == kv.Key))
            {
                discovered[kv.Key] = new NetworkDevice
                {
                    IpAddress = kv.Key,
                    MacAddress = kv.Value,
                    Vendor = OuiDatabase.LookupVendor(kv.Value),
                    IsRandomizedMac = OuiDatabase.IsLocallyAdministered(kv.Value),
                    IsOnline = true,
                    IsGateway = kv.Key == adapter.GatewayIp,
                    IsLocalHost = kv.Key == adapter.LocalIp,
                    FirstSeen = DateTime.UtcNow,
                    LastSeen = DateTime.UtcNow
                };
            }
        }

        // Merge SSDP services
        var ssdpMap = await ssdpTask;
        foreach (var kv in ssdpMap)
        {
            if (discovered.TryGetValue(kv.Key, out var dev))
                dev.DiscoveredServices.AddRange(kv.Value.Distinct());
        }

        // Resolve hostnames (rDNS + NetBIOS) and infer device types
        progress?.Report(new ScanProgress
        {
            Completed = hosts.Count,
            Total = hosts.Count,
            FoundDevices = discovered.Count,
            Stage = "Resolving hostnames & device types..."
        });

        await Task.WhenAll(discovered.Values.Select(async dev =>
        {
            if (dev.IsLocalHost)
                dev.Hostname = Dns.GetHostName();
            else
                dev.Hostname = await ResolveHostnameAsync(dev.IpAddress, ct);

            if (probeCommonPorts)
            {
                dev.OpenPorts = await NetworkToolsService.ScanPortsInternalAsync(
                    dev.IpAddress,
                    NetworkToolsService.TopCommonPorts,
                    timeoutMs: 250,
                    ct: ct);
            }

            dev.DeviceType = OuiDatabase.InferDeviceType(
                dev.Vendor,
                dev.Hostname,
                dev.DiscoveredServices,
                dev.IsGateway,
                dev.IsLocalHost);
        }));

        return discovered.Values
            .OrderByDescending(d => d.IsGateway)
            .ThenByDescending(d => d.IsLocalHost)
            .ThenBy(d => IPAddress.TryParse(d.IpAddress, out var ip) ? BitConverter.ToUInt32(ip.GetAddressBytes().Reverse().ToArray(), 0) : uint.MaxValue)
            .ToList();
    }

    private static async Task<bool> QuickTcpProbeAsync(IPAddress ip, CancellationToken ct)
    {
        foreach (var port in QuickProbePorts.Take(3))
        {
            try
            {
                using var tcp = new TcpClient();
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(120);
                await tcp.ConnectAsync(ip, port, cts.Token);
                return true;
            }
            catch
            {
                // Connection refused still proves host is alive in ARP; timeout doesn't
            }
        }
        return false;
    }

    private static async Task<string> ResolveHostnameAsync(string ipAddress, CancellationToken ct)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(700);
            var entry = await Dns.GetHostEntryAsync(ipAddress).WaitAsync(cts.Token);
            if (!string.IsNullOrWhiteSpace(entry.HostName) && entry.HostName != ipAddress)
                return entry.HostName;
        }
        catch
        {
            // Fallback to NetBIOS
        }

        return await QueryNetBiosNameAsync(ipAddress, ct) ?? string.Empty;
    }

    private static async Task<string?> QueryNetBiosNameAsync(string ipAddress, CancellationToken ct)
    {
        try
        {
            // NetBIOS Node Status (NBSTAT) request on UDP 137
            byte[] packet =
            [
                0xA2, 0x48, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
                0x20, 0x43, 0x4B, 0x41, 0x41, 0x41, 0x41, 0x41, 0x41, 0x41, 0x41, 0x41,
                0x41, 0x41, 0x41, 0x41, 0x41, 0x41, 0x41, 0x41, 0x41, 0x41, 0x41, 0x41,
                0x41, 0x41, 0x41, 0x41, 0x41, 0x41, 0x41, 0x41, 0x41, 0x00, 0x00, 0x21,
                0x00, 0x01
            ];

            using var udp = new UdpClient();
            udp.Client.ReceiveTimeout = 350;
            await udp.SendAsync(packet, packet.Length, ipAddress, 137);

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(350);
            var res = await udp.ReceiveAsync(cts.Token);
            var buf = res.Buffer;
            if (buf.Length > 57)
            {
                var numNames = buf[56];
                if (numNames > 0 && buf.Length >= 57 + 18)
                {
                    var name = Encoding.ASCII.GetString(buf, 57, 15).Trim();
                    if (!string.IsNullOrWhiteSpace(name))
                        return name;
                }
            }
        }
        catch
        {
            // Ignore NetBIOS timeout
        }

        return null;
    }

    private static async Task<Dictionary<string, List<string>>> DiscoverSsdpAsync(CancellationToken ct)
    {
        var results = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var udp = new UdpClient();
            udp.EnableBroadcast = true;
            var msg = Encoding.ASCII.GetBytes(
                "M-SEARCH * HTTP/1.1\r\n" +
                "HOST: 239.255.255.250:1900\r\n" +
                "MAN: \"ssdp:discover\"\r\n" +
                "MX: 1\r\n" +
                "ST: ssdp:all\r\n\r\n");

            await udp.SendAsync(msg, msg.Length, new IPEndPoint(IPAddress.Parse("239.255.255.250"), 1900));

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(1200);

            while (!cts.IsCancellationRequested)
            {
                var res = await udp.ReceiveAsync(cts.Token);
                var ip = res.RemoteEndPoint.Address.ToString();
                var text = Encoding.UTF8.GetString(res.Buffer);

                var serverLine = text.Split('\n')
                    .FirstOrDefault(l => l.StartsWith("SERVER:", StringComparison.OrdinalIgnoreCase) ||
                                         l.StartsWith("ST:", StringComparison.OrdinalIgnoreCase));

                if (!results.TryGetValue(ip, out var list))
                {
                    list = [];
                    results[ip] = list;
                }

                if (!string.IsNullOrWhiteSpace(serverLine))
                    list.Add(serverLine.Trim());
            }
        }
        catch
        {
            // Expected when timeout expires
        }

        return results;
    }
}
