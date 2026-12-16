using NetScope.Core.Models;
using NetScope.Core.Services;

namespace NetScope.Cli;

public sealed class InteractiveShell
{
    private readonly CliRunner _runner;
    private readonly StatePersistenceService _persistence;

    public InteractiveShell(CliRunner runner, string? statePath = null)
    {
        _runner = runner;
        _persistence = new StatePersistenceService(statePath);
    }

    public async Task<int> RunAsync(CancellationToken ct = default)
    {
        string[] mainItems =
        [
            "Network Overview & Wi-Fi",
            "Scan Local Network",
            "Scan Local Network + Common Ports",
            "Browse Discovered Devices (Inspect & Ports)",
            "Ping Host",
            "Port Scanner",
            "Traceroute",
            "DNS Lookup",
            "Wake-on-LAN",
            "Internet Speed Test",
            "Security & Alerts",
            "Export Devices to CSV",
            "Exit"
        ];

        string[] mainDescriptions =
        [
            "View active network adapter, Wi-Fi SSID/signal/channel, gateway, DNS, and public IP/ISP.",
            "Sweep your local subnet using ICMP, ARP, NetBIOS & SSDP, then browse discovered devices.",
            "Sweep your local subnet and probe common TCP ports on every online device (slower).",
            "Open the saved device list to inspect details, view open ports, ping, or Wake-on-LAN.",
            "Send ICMP echo requests to measure round-trip latency (min/avg/max) and packet loss.",
            "Scan a host's top common ports or a custom port range with service & risk assessment.",
            "Trace the hop-by-hop network path, IP addresses, and RTT to a destination host.",
            "Query DNS records (A, AAAA, MX, NS, TXT, CNAME, PTR) against 1.1.1.1 or a custom server.",
            "Send a UDP magic packet to wake a sleeping/powered-off PC on the LAN by MAC address.",
            "Measure real download speed, upload speed, ping, and jitter against Cloudflare Edge.",
            "View security alerts (unknown devices, gateway MAC changes, risky open ports) or clear them.",
            "Export all known devices, MACs, vendors, and open ports to a CSV spreadsheet.",
            "Close NetScope Interactive CLI."
        ];

        var lastIndex = 0;
        while (!ct.IsCancellationRequested)
        {
            var choice = InteractiveMenu.SelectIndex(
                "NetScope Interactive CLI",
                mainItems,
                "Fing-style Local Network Scanner & Diagnostic Suite",
                lastIndex,
                descriptions: mainDescriptions);

            if (choice < 0 || choice == mainItems.Length - 1)
            {
                Console.Clear();
                return 0;
            }

            lastIndex = choice;
            Console.Clear();

            switch (choice)
            {
                case 0:
                    InteractiveMenu.DrawBanner("Network Overview & Wi-Fi");
                    Console.WriteLine();
                    await _runner.RunAsync(["info"], ct);
                    InteractiveMenu.WaitForKey();
                    break;
                case 1:
                    InteractiveMenu.DrawBanner("Scan Local Network");
                    Console.WriteLine();
                    await _runner.RunAsync(["scan"], ct);
                    await BrowseDevicesAsync(ct);
                    break;
                case 2:
                    InteractiveMenu.DrawBanner("Scan Local Network + Common Ports");
                    Console.WriteLine();
                    await _runner.RunAsync(["scan", "--ports"], ct);
                    await BrowseDevicesAsync(ct);
                    break;
                case 3:
                    await BrowseDevicesAsync(ct);
                    break;
                case 4:
                {
                    InteractiveMenu.DrawBanner("Ping Host");
                    Console.WriteLine();
                    var target = InteractiveMenu.Prompt("Target IP or hostname", "1.1.1.1");
                    var count = InteractiveMenu.Prompt("Packet count", "4");
                    Console.WriteLine();
                    await _runner.RunAsync(["ping", target, "-n", count], ct);
                    InteractiveMenu.WaitForKey();
                    break;
                }
                case 5:
                {
                    var target = InteractiveMenu.Prompt("Target IP or hostname", "127.0.0.1");
                    var mode = InteractiveMenu.SelectIndex("Port Scan Mode", ["Top common ports", "Custom port range"]);
                    if (mode == 0)
                    {
                        Console.Clear();
                        InteractiveMenu.DrawBanner($"Port Scan: {target}");
                        Console.WriteLine();
                        await _runner.RunAsync(["ports", target, "--top"], ct);
                        InteractiveMenu.WaitForKey();
                    }
                    else if (mode == 1)
                    {
                        var range = InteractiveMenu.Prompt("Port range", "1-1024");
                        Console.Clear();
                        InteractiveMenu.DrawBanner($"Port Scan: {target} ({range})");
                        Console.WriteLine();
                        await _runner.RunAsync(["ports", target, "--range", range], ct);
                        InteractiveMenu.WaitForKey();
                    }
                    break;
                }
                case 6:
                {
                    InteractiveMenu.DrawBanner("Traceroute");
                    Console.WriteLine();
                    var target = InteractiveMenu.Prompt("Target IP or hostname", "8.8.8.8");
                    Console.WriteLine();
                    await _runner.RunAsync(["trace", target], ct);
                    InteractiveMenu.WaitForKey();
                    break;
                }
                case 7:
                {
                    var query = InteractiveMenu.Prompt("Domain or IP", "github.com");
                    string[] types = ["A", "AAAA", "MX", "NS", "TXT", "CNAME", "PTR"];
                    var tIdx = InteractiveMenu.SelectIndex("DNS Record Type", types);
                    if (tIdx >= 0)
                    {
                        Console.Clear();
                        InteractiveMenu.DrawBanner($"DNS Lookup: {query} ({types[tIdx]})");
                        Console.WriteLine();
                        await _runner.RunAsync(["dns", query, "--type", types[tIdx]], ct);
                        InteractiveMenu.WaitForKey();
                    }
                    break;
                }
                case 8:
                {
                    InteractiveMenu.DrawBanner("Wake-on-LAN");
                    Console.WriteLine();
                    var mac = InteractiveMenu.Prompt("Target MAC address");
                    if (!string.IsNullOrWhiteSpace(mac))
                    {
                        await _runner.RunAsync(["wol", mac], ct);
                        InteractiveMenu.WaitForKey();
                    }
                    break;
                }
                case 9:
                    InteractiveMenu.DrawBanner("Internet Speed Test");
                    Console.WriteLine();
                    await _runner.RunAsync(["speedtest"], ct);
                    InteractiveMenu.WaitForKey();
                    break;
                case 10:
                    await ManageAlertsAsync();
                    break;
                case 11:
                {
                    InteractiveMenu.DrawBanner("Export Devices to CSV");
                    Console.WriteLine();
                    var path = InteractiveMenu.Prompt("Output CSV path", $"netscope_{DateTime.Now:yyyyMMdd_HHmm}.csv");
                    await _runner.RunAsync(["export", path], ct);
                    InteractiveMenu.WaitForKey();
                    break;
                }
            }
        }

        return 0;
    }

    private async Task BrowseDevicesAsync(CancellationToken ct)
    {
        var idx = 0;
        while (!ct.IsCancellationRequested)
        {
            var state = _persistence.Load();
            if (state.Devices.Count == 0)
            {
                InteractiveMenu.DrawBanner("Discovered Devices");
                Console.WriteLine("\n  No devices in saved state yet. Run 'Scan Local Network' first.");
                InteractiveMenu.WaitForKey();
                return;
            }

            var labels = state.Devices.Select(d =>
            {
                var status = d.IsOnline ? "●" : "○";
                var portsBadge = d.OpenPorts.Count > 0 ? $" • {d.OpenPorts.Count} port(s)" : "";
                return $"{status} {d.IpAddress,-15} {d.MacAddress,-17} {d.DisplayName} [{d.Vendor}{portsBadge}]";
            }).ToList();

            var descriptions = state.Devices.Select(d =>
            {
                var status = d.IsOnline ? "Online" : "Offline";
                var trust = d.IsTrusted ? "Trusted" : "Untrusted";
                var ping = d.LatencyMs >= 0 ? $"{d.LatencyMs} ms" : "--";
                var ports = d.OpenPorts.Count > 0
                    ? string.Join(", ", d.OpenPorts.Take(5).Select(p => $"{p.Port}/{p.ServiceName}")) +
                      (d.OpenPorts.Count > 5 ? $" (+{d.OpenPorts.Count - 5})" : "")
                    : "Not scanned yet";
                var hostPart = string.IsNullOrWhiteSpace(d.Hostname) ? "" : $"  |  Host: {d.Hostname}";

                return $"Status: {status} ({trust})  |  Type: {d.DeviceType}  |  Ping: {ping}  |  Seen: {d.LastSeen.ToLocalTime():g}\n" +
                       $"Vendor: {d.Vendor}{hostPart}  |  Open Ports: {ports}";
            }).ToList();

            var chosen = InteractiveMenu.SelectIndex(
                $"Discovered Devices ({state.Devices.Count})",
                labels,
                "Select a device to view details & open ports, or Esc/Q to return",
                idx,
                descriptions: descriptions);

            if (chosen < 0)
                return;

            idx = chosen;
            var dev = state.Devices[chosen];
            await DeviceActionMenuAsync(state, dev, ct);
        }
    }

    private async Task DeviceActionMenuAsync(PersistedState state, NetworkDevice dev, CancellationToken ct)
    {
        var actIdx = 0;
        while (!ct.IsCancellationRequested)
        {
            string[] actions =
            [
                "Scan Top Open Ports (and save)",
                "Scan Custom Port Range (and save)",
                "Ping This Device",
                "Send Wake-on-LAN",
                dev.IsTrusted ? "Mark as Untrusted" : "Mark as Trusted",
                "Set Custom Name",
                "Back to Device List"
            ];

            string[] actionDescriptions =
            [
                "Probe common TCP ports (HTTP, SSH, SMB, RDP, etc.) on this device and save results.",
                "Scan a custom port range (e.g. 1-1024) on this device and save open ports.",
                "Send 4 ICMP pings to check responsiveness and round-trip latency.",
                "Broadcast a Wake-on-LAN magic packet to this device's MAC address.",
                dev.IsTrusted ? "Remove trusted status so future alerts flag this device." : "Mark this device as known/trusted to suppress unknown-device alerts.",
                "Assign a friendly nickname to this device (saved locally).",
                "Return to the discovered devices list."
            ];

            var act = InteractiveMenu.SelectIndex(
                $"Device: {dev.DisplayName}",
                actions,
                $"{dev.IpAddress}  •  {dev.MacAddress}  •  {dev.Vendor}",
                actIdx,
                headerContent: () => RenderDeviceDetails(dev),
                descriptions: actionDescriptions);

            if (act < 0 || act == actions.Length - 1)
                return;

            actIdx = act;
            Console.Clear();

            switch (act)
            {
                case 0:
                    InteractiveMenu.DrawBanner($"Port Scan: {dev.DisplayName} ({dev.IpAddress})");
                    Console.WriteLine();
                    dev.OpenPorts = await ScanDevicePortsWithProgressAsync(
                        dev.IpAddress,
                        NetworkToolsService.TopCommonPorts,
                        ct);
                    _persistence.Save(state);
                    InteractiveMenu.WaitForKey();
                    break;
                case 1:
                {
                    var range = InteractiveMenu.Prompt("Port range", "1-1024");
                    var parts = range.Split('-', 2);
                    if (parts.Length == 2 && int.TryParse(parts[0], out var start) && int.TryParse(parts[1], out var end))
                    {
                        start = Math.Clamp(start, 1, 65535);
                        end = Math.Clamp(end, start, 65535);
                        Console.Clear();
                        InteractiveMenu.DrawBanner($"Port Scan: {dev.DisplayName} ({start}-{end})");
                        Console.WriteLine();
                        dev.OpenPorts = await ScanDevicePortsWithProgressAsync(
                            dev.IpAddress,
                            Enumerable.Range(start, end - start + 1),
                            ct);
                        _persistence.Save(state);
                    }
                    else
                    {
                        Console.WriteLine("  Invalid range. Expected format: 1-1024");
                    }
                    InteractiveMenu.WaitForKey();
                    break;
                }
                case 2:
                    InteractiveMenu.DrawBanner($"Ping: {dev.DisplayName} ({dev.IpAddress})");
                    Console.WriteLine();
                    await _runner.RunAsync(["ping", dev.IpAddress, "-n", "4"], ct);
                    InteractiveMenu.WaitForKey();
                    break;
                case 3:
                    InteractiveMenu.DrawBanner($"Wake-on-LAN: {dev.DisplayName}");
                    Console.WriteLine();
                    await _runner.RunAsync(["wol", dev.MacAddress], ct);
                    InteractiveMenu.WaitForKey();
                    break;
                case 4:
                    dev.IsTrusted = !dev.IsTrusted;
                    _persistence.Save(state);
                    break;
                case 5:
                    dev.CustomName = InteractiveMenu.Prompt("Custom name", dev.CustomName);
                    _persistence.Save(state);
                    break;
            }
        }
    }

    private static void RenderDeviceDetails(NetworkDevice dev)
    {
        var status = dev.IsOnline ? "\x1b[32m● Online\x1b[0m" : "\x1b[90m○ Offline\x1b[0m";
        var trust = dev.IsTrusted ? "\x1b[32mTrusted\x1b[0m" : "\x1b[33mUntrusted\x1b[0m";
        var ping = dev.LatencyMs >= 0 ? $"{dev.LatencyMs} ms" : "--";

        Console.WriteLine();
        Console.WriteLine($"  Status      : {status}   ({trust})");
        Console.WriteLine($"  IP / MAC    : {dev.IpAddress}  /  {dev.MacAddress}");
        Console.WriteLine($"  Vendor/Type : {dev.Vendor}  •  {dev.DeviceType}");
        Console.WriteLine($"  Ping / Seen : {ping}  •  Last seen {dev.LastSeen.ToLocalTime():g}");
        if (!string.IsNullOrWhiteSpace(dev.Hostname))
            Console.WriteLine($"  Hostname    : {dev.Hostname}");
        if (!string.IsNullOrWhiteSpace(dev.Notes))
            Console.WriteLine($"  Notes       : {dev.Notes}");

        Console.WriteLine();
        Console.WriteLine("  \x1b[36;1mOPEN PORTS\x1b[0m");
        if (dev.OpenPorts.Count == 0)
        {
            Console.WriteLine("  \x1b[90m  No open ports recorded yet — select 'Scan Top Open Ports' below.\x1b[0m");
        }
        else
        {
            Console.WriteLine($"    {"PORT",-8} {"SERVICE",-14} {"RISK",-8} ASSESSMENT");
            Console.WriteLine($"    {new string('─', 60)}");
            foreach (var p in dev.OpenPorts.Take(10))
                Console.WriteLine($"    {p.Port,-8} {p.ServiceName,-14} {p.Risk,-8} {p.RiskReason}");
            if (dev.OpenPorts.Count > 10)
                Console.WriteLine($"    \x1b[90m... and {dev.OpenPorts.Count - 10} more\x1b[0m");
        }
        Console.WriteLine();
    }

    private static async Task<List<PortResult>> ScanDevicePortsWithProgressAsync(
        string ip,
        IEnumerable<int> ports,
        CancellationToken ct)
    {
        var portList = ports.ToList();
        InteractiveMenu.RenderProgressBar($"Scanning {ip} ports", 0, $"0/{portList.Count}");
        var prog = new Progress<(int Done, int Total)>(p =>
        {
            var pct = p.Total > 0 ? (double)p.Done / p.Total * 100.0 : 0;
            InteractiveMenu.RenderProgressBar($"Scanning {ip} ports", pct, $"{p.Done}/{p.Total}");
        });

        var results = await NetworkToolsService.ScanPortsInternalAsync(ip, portList, progress: prog, ct: ct);
        InteractiveMenu.CompleteProgressBar($"Found {results.Count} open port(s) on {ip}");
        Console.WriteLine();

        if (results.Count == 0)
        {
            Console.WriteLine("  No open ports detected.");
        }
        else
        {
            Console.WriteLine($"  {"PORT",-8} {"SERVICE",-14} {"RISK",-8} ASSESSMENT");
            Console.WriteLine($"  {new string('─', 64)}");
            foreach (var p in results)
                Console.WriteLine($"  {p.Port,-8} {p.ServiceName,-14} {p.Risk,-8} {p.RiskReason}");
        }

        return results;
    }

    private async Task ManageAlertsAsync()
    {
        InteractiveMenu.DrawBanner("Security & Alerts");
        Console.WriteLine();
        await _runner.RunAsync(["alerts"]);
        Console.WriteLine();
        var choice = InteractiveMenu.SelectIndex("Alert Actions", ["Back to Main Menu", "Clear All Alerts"]);
        if (choice == 1)
        {
            Console.Clear();
            await _runner.RunAsync(["alerts", "--clear"]);
            InteractiveMenu.WaitForKey();
        }
    }
}
