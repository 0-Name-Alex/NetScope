using System.Text.Json;
using NetScope.Core.Models;
using NetScope.Core.Services;

namespace NetScope.Cli;

public sealed class CliRunner
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly TextWriter _out;
    private readonly TextWriter _err;
    private readonly NetworkInfoService _netInfo = new();
    private readonly DeviceDiscoveryService _discovery = new();
    private readonly NetworkToolsService _tools = new();
    private readonly SecurityMonitorService _security = new();
    private readonly StatePersistenceService _persistence;
    private readonly string? _statePath;

    public CliRunner(TextWriter? stdout = null, TextWriter? stderr = null, string? statePath = null)
    {
        _out = stdout ?? Console.Out;
        _err = stderr ?? Console.Error;
        _statePath = statePath;
        _persistence = new StatePersistenceService(statePath);
    }

    public async Task<int> RunAsync(string[] args, CancellationToken ct = default)
    {
        if (args.Length == 0)
        {
            if (!Console.IsInputRedirected && !Console.IsOutputRedirected)
            {
                var shell = new InteractiveShell(this, _statePath);
                return await shell.RunAsync(ct);
            }

            PrintHelp();
            return 0;
        }

        if (args[0] is "-h" or "--help" or "help")
        {
            PrintHelp();
            return 0;
        }

        if (args[0] is "tui" or "interactive")
        {
            var shell = new InteractiveShell(this, _statePath);
            return await shell.RunAsync(ct);
        }

        var cmd = args[0].ToLowerInvariant();
        var rest = args[1..];

        try
        {
            return cmd switch
            {
                "info" => await HandleInfoAsync(rest, ct),
                "scan" => await HandleScanAsync(rest, ct),
                "devices" => HandleDevices(rest),
                "ping" => await HandlePingAsync(rest, ct),
                "ports" => await HandlePortsAsync(rest, ct),
                "trace" or "traceroute" => await HandleTraceAsync(rest, ct),
                "dns" => await HandleDnsAsync(rest, ct),
                "wol" => await HandleWolAsync(rest),
                "speedtest" => await HandleSpeedTestAsync(rest, ct),
                "alerts" => HandleAlerts(rest),
                "export" => HandleExport(rest),
                _ => UnknownCommand(cmd)
            };
        }
        catch (Exception ex)
        {
            _err.WriteLine($"Error: {ex.Message}");
            return 1;
        }
    }

    private async Task<int> HandleInfoAsync(string[] args, CancellationToken ct)
    {
        var asJson = HasFlag(args, "--json");
        var adapters = _netInfo.GetActiveAdapters();
        var active = adapters.FirstOrDefault();
        if (active is null)
        {
            _err.WriteLine("No active network adapter found.");
            return 1;
        }

        if (!asJson)
            InteractiveMenu.RenderProgressBar($"Detecting {active.Name}...", 15);

        await _netInfo.EnrichWifiDetailsAsync(active, ct);

        if (!asJson)
            InteractiveMenu.RenderProgressBar("Fetching public IP & ISP...", 65);

        var pub = await _netInfo.GetPublicIpInfoAsync(ct);

        if (asJson)
        {
            _out.WriteLine(JsonSerializer.Serialize(new { Adapter = active, PublicIp = pub }, JsonOptions));
            return 0;
        }

        InteractiveMenu.CompleteProgressBar("Network info ready");
        _out.WriteLine();
        _out.WriteLine($"  Adapter     : {active.Name} ({active.Description})");
        _out.WriteLine($"  Local IP    : {active.Cidr}");
        _out.WriteLine($"  Gateway     : {active.GatewayIp} [{active.GatewayMac}]");
        _out.WriteLine($"  DNS         : {string.Join(", ", active.DnsServers)}");
        _out.WriteLine($"  MAC         : {active.MacAddress}");
        _out.WriteLine($"  Link Speed  : {(active.LinkSpeedMbps > 0 ? $"{active.LinkSpeedMbps} Mbps" : "--")}");
        if (!string.IsNullOrWhiteSpace(active.WifiSsid))
            _out.WriteLine($"  Wi-Fi       : {active.WifiSsid} (BSSID {active.WifiBssid}, Signal {active.WifiSignalPercent}%, Ch {active.WifiChannel})");
        _out.WriteLine($"  Public IP   : {pub.Ip} ({pub.Isp})");
        if (!string.IsNullOrWhiteSpace(pub.LocationDisplay))
            _out.WriteLine($"  Location    : {pub.LocationDisplay}");

        return 0;
    }

    private async Task<int> HandleScanAsync(string[] args, CancellationToken ct)
    {
        var probePorts = HasFlag(args, "--ports");
        var asJson = HasFlag(args, "--json");
        var noSave = HasFlag(args, "--no-save");

        var active = _netInfo.GetActiveAdapters().FirstOrDefault();
        if (active is null)
        {
            _err.WriteLine("No active network adapter found.");
            return 1;
        }

        if (!asJson)
            InteractiveMenu.RenderProgressBar($"Preparing scan on {active.Cidr} ({active.Name})...", 0);

        var progress = asJson
            ? null
            : new Progress<ScanProgress>(p =>
            {
                InteractiveMenu.RenderProgressBar(p.Stage, p.Percent, $"{p.FoundDevices} found");
            });

        var devices = await _discovery.ScanNetworkAsync(active, probePorts, progress, ct);

        if (!noSave)
        {
            var state = _persistence.Load();
            _security.ReconcileScan(state, devices, active);
            _persistence.Save(state);
        }

        if (asJson)
        {
            _out.WriteLine(JsonSerializer.Serialize(devices, JsonOptions));
            return 0;
        }

        InteractiveMenu.CompleteProgressBar($"Scan complete • {devices.Count} online device(s) on {active.Cidr}");
        _out.WriteLine();
        PrintDeviceTable(devices);
        return 0;
    }

    private int HandleDevices(string[] args)
    {
        var onlyOnline = HasFlag(args, "--online");
        var onlyOffline = HasFlag(args, "--offline");
        var onlyUntrusted = HasFlag(args, "--untrusted");
        var asJson = HasFlag(args, "--json");

        var state = _persistence.Load();
        var devices = state.Devices.Where(d =>
        {
            if (onlyOnline && !d.IsOnline) return false;
            if (onlyOffline && d.IsOnline) return false;
            if (onlyUntrusted && d.IsTrusted) return false;
            return true;
        }).ToList();

        if (asJson)
        {
            _out.WriteLine(JsonSerializer.Serialize(devices, JsonOptions));
            return 0;
        }

        if (devices.Count == 0)
        {
            _out.WriteLine("No matching devices in saved state. Run 'netscope scan' first.");
            return 0;
        }

        PrintDeviceTable(devices);
        return 0;
    }

    private async Task<int> HandlePingAsync(string[] args, CancellationToken ct)
    {
        var target = GetPositional(args);
        if (string.IsNullOrWhiteSpace(target))
        {
            _err.WriteLine("Usage: netscope ping <target> [-n <count>]");
            return 1;
        }

        var count = int.TryParse(GetOption(args, "-n") ?? GetOption(args, "--count"), out var c)
            ? Math.Clamp(c, 1, 100)
            : 4;

        var rtts = new List<long>();
        for (var i = 1; i <= count; i++)
        {
            var sample = await _tools.PingOnceAsync(target, i, ct: ct);
            if (sample.Success)
            {
                rtts.Add(sample.RoundtripMs);
                _out.WriteLine($"Reply #{sample.Sequence} from {target}: time={sample.RoundtripMs}ms TTL={sample.Ttl}");
            }
            else
            {
                _out.WriteLine($"Request #{sample.Sequence} failed: {sample.Status}");
            }

            if (i < count)
                await Task.Delay(300, ct);
        }

        var loss = ((double)(count - rtts.Count) / count) * 100.0;
        _out.WriteLine(rtts.Count > 0
            ? $"Stats: min={rtts.Min()}ms avg={rtts.Average():F1}ms max={rtts.Max()}ms loss={loss:F0}%"
            : "Stats: 100% packet loss");
        return 0;
    }

    private async Task<int> HandlePortsAsync(string[] args, CancellationToken ct)
    {
        var target = GetPositional(args);
        if (string.IsNullOrWhiteSpace(target))
        {
            _err.WriteLine("Usage: netscope ports <target> [--range <start-end>] [--top]");
            return 1;
        }

        var rangeStr = GetOption(args, "--range");
        List<PortResult> results;
        var prog = new Progress<(int Done, int Total)>(p =>
        {
            var pct = p.Total > 0 ? (double)p.Done / p.Total * 100.0 : 0;
            InteractiveMenu.RenderProgressBar($"Scanning {target} ports", pct, $"{p.Done}/{p.Total}");
        });

        if (!string.IsNullOrWhiteSpace(rangeStr) && !HasFlag(args, "--top"))
        {
            var parts = rangeStr.Split('-', 2);
            if (parts.Length != 2 || !int.TryParse(parts[0], out var start) || !int.TryParse(parts[1], out var end))
            {
                _err.WriteLine("Invalid range. Expected format: --range 1-1024");
                return 1;
            }
            InteractiveMenu.RenderProgressBar($"Scanning {target} ports {start}-{end}", 0);
            results = await _tools.ScanPortsAsync(target, start, end, prog, ct);
        }
        else
        {
            InteractiveMenu.RenderProgressBar($"Scanning {target} top ports", 0);
            results = await NetworkToolsService.ScanPortsInternalAsync(target, NetworkToolsService.TopCommonPorts, progress: prog, ct: ct);
        }

        InteractiveMenu.CompleteProgressBar($"Port scan complete • {results.Count} open port(s) on {target}");
        _out.WriteLine();

        if (results.Count == 0)
        {
            _out.WriteLine("  No open ports found.");
            return 0;
        }

        _out.WriteLine($"  {"PORT",-8} {"SERVICE",-14} {"RISK",-8} ASSESSMENT");
        _out.WriteLine($"  {new string('─', 64)}");
        foreach (var p in results)
            _out.WriteLine($"  {p.Port,-8} {p.ServiceName,-14} {p.Risk,-8} {p.RiskReason}");

        return 0;
    }

    private async Task<int> HandleTraceAsync(string[] args, CancellationToken ct)
    {
        var target = GetPositional(args);
        if (string.IsNullOrWhiteSpace(target))
        {
            _err.WriteLine("Usage: netscope trace <target> [--max-hops <n>]");
            return 1;
        }

        var maxHops = int.TryParse(GetOption(args, "--max-hops"), out var h) ? Math.Clamp(h, 1, 64) : 30;
        _out.WriteLine($"Tracing route to {target} (max {maxHops} hops):");
        _out.WriteLine($"{"HOP",-5} {"IP",-17} {"RTT",-9} HOSTNAME");

        await foreach (var hop in _tools.TracerouteAsync(target, maxHops, ct))
        {
            var rtt = hop.RoundtripMs.HasValue ? $"{hop.RoundtripMs} ms" : "*";
            _out.WriteLine($"{hop.HopNumber,-5} {hop.IpAddress,-17} {rtt,-9} {hop.Hostname}");
        }

        return 0;
    }

    private async Task<int> HandleDnsAsync(string[] args, CancellationToken ct)
    {
        var query = GetPositional(args);
        if (string.IsNullOrWhiteSpace(query))
        {
            _err.WriteLine("Usage: netscope dns <query> [--type <A|AAAA|MX|NS|TXT|CNAME|PTR>] [--server <ip>]");
            return 1;
        }

        var type = GetOption(args, "--type") ?? "A";
        var server = GetOption(args, "--server") ?? "1.1.1.1";

        var records = await _tools.DnsLookupAsync(query, type, server, ct);
        if (records.Count == 0)
        {
            _out.WriteLine("No DNS records returned.");
            return 0;
        }

        _out.WriteLine($"{"TYPE",-7} {"TTL",-8} {"NAME",-28} VALUE");
        foreach (var r in records)
            _out.WriteLine($"{r.RecordType,-7} {r.Ttl,-8} {r.Name,-28} {r.Value}");

        return 0;
    }

    private async Task<int> HandleWolAsync(string[] args)
    {
        var mac = GetPositional(args);
        if (string.IsNullOrWhiteSpace(mac))
        {
            _err.WriteLine("Usage: netscope wol <mac> [--broadcast <ip>] [--port <n>]");
            return 1;
        }

        var broadcast = GetOption(args, "--broadcast") ?? "255.255.255.255";
        var port = int.TryParse(GetOption(args, "--port"), out var p) ? p : 9;

        await _tools.SendWakeOnLanAsync(mac, broadcast, port);
        _out.WriteLine($"Wake-on-LAN magic packet sent to {OuiDatabase.NormalizeMac(mac)} via {broadcast}:{port}.");
        return 0;
    }

    private async Task<int> HandleSpeedTestAsync(string[] args, CancellationToken ct)
    {
        var asJson = HasFlag(args, "--json");
        if (!asJson)
            InteractiveMenu.RenderProgressBar("Connecting to Cloudflare Edge...", 0);

        var prog = asJson
            ? null
            : new Progress<SpeedTestProgress>(p =>
            {
                var extra = p.CurrentMbps > 0 ? $"{p.CurrentMbps:F1} Mbps" : null;
                InteractiveMenu.RenderProgressBar(p.Stage, p.ProgressPercent, extra);
            });

        var result = await _tools.RunSpeedTestAsync(prog, ct);
        var state = _persistence.Load();
        state.LastSpeedTest = result;
        _persistence.Save(state);

        if (asJson)
        {
            _out.WriteLine(JsonSerializer.Serialize(result, JsonOptions));
            return 0;
        }

        InteractiveMenu.CompleteProgressBar("Speed test complete");
        _out.WriteLine();
        _out.WriteLine($"  Download : {result.DownloadMbps:F2} Mbps");
        _out.WriteLine($"  Upload   : {result.UploadMbps:F2} Mbps");
        _out.WriteLine($"  Ping     : {result.PingMs:F1} ms");
        _out.WriteLine($"  Jitter   : {result.JitterMs:F1} ms");
        return 0;
    }

    private int HandleAlerts(string[] args)
    {
        var state = _persistence.Load();
        if (HasFlag(args, "--clear"))
        {
            state.Alerts.Clear();
            _persistence.Save(state);
            _out.WriteLine("Security alerts cleared.");
            return 0;
        }

        if (state.Alerts.Count == 0)
        {
            _out.WriteLine("No security alerts.");
            return 0;
        }

        _out.WriteLine($"{"SEVERITY",-9} {"TIME",-20} {"TITLE",-36} DESCRIPTION");
        foreach (var a in state.Alerts)
            _out.WriteLine($"{a.Severity,-9} {a.Timestamp.ToLocalTime(),-20:yyyy-MM-dd HH:mm:ss} {Truncate(a.Title, 35),-36} {a.Description}");

        return 0;
    }

    private int HandleExport(string[] args)
    {
        var path = GetPositional(args);
        if (string.IsNullOrWhiteSpace(path))
        {
            _err.WriteLine("Usage: netscope export <output.csv>");
            return 1;
        }

        var state = _persistence.Load();
        var csv = StatePersistenceService.ExportDevicesToCsv(state.Devices);
        File.WriteAllText(path, csv);
        _out.WriteLine($"Exported {state.Devices.Count} device(s) to {path}.");
        return 0;
    }

    private int UnknownCommand(string cmd)
    {
        _err.WriteLine($"Unknown command '{cmd}'. Run 'netscope --help' for usage.");
        return 1;
    }

    private void PrintDeviceTable(List<NetworkDevice> devices)
    {
        _out.WriteLine($"  {"STATUS",-8} {"IP",-16} {"MAC",-18} {"VENDOR",-18} {"TYPE",-13} {"PING",-7} NAME");
        _out.WriteLine($"  {new string('─', 88)}");
        foreach (var d in devices)
        {
            var status = d.IsOnline ? "Online" : "Offline";
            var ping = d.LatencyMs >= 0 ? $"{d.LatencyMs}ms" : "--";
            _out.WriteLine($"  {status,-8} {d.IpAddress,-16} {d.MacAddress,-18} {Truncate(d.Vendor, 17),-18} {d.DeviceType,-13} {ping,-7} {d.DisplayName}");
        }
    }

    private void PrintHelp()
    {
        _out.WriteLine("""
NetScope CLI — Local Network Scanner & Diagnostic Suite

Usage:
  netscope                               Launch interactive arrow-key CLI menu
  netscope <command> [options]

Commands:
  tui / interactive                      Launch interactive arrow-key CLI menu
  info                                   Show active adapter, Wi-Fi, gateway, and public IP/ISP
  scan [--ports] [--json] [--no-save]    Scan LAN for connected devices
  devices [--online|--offline|--untrusted] [--json]
                                         List known devices from saved state
  ping <target> [-n <count>]             Ping a host (default 4 packets)
  ports <target> [--range 1-1024|--top]  Scan TCP ports on a target
  trace <target> [--max-hops <n>]        Run traceroute to a target
  dns <query> [--type A] [--server 1.1.1.1]
                                         Perform DNS lookup (A, AAAA, MX, NS, TXT, CNAME, PTR)
  wol <mac> [--broadcast 255.255.255.255] [--port 9]
                                         Send Wake-on-LAN magic packet
  speedtest [--json]                     Run download/upload/ping/jitter speed test
  alerts [--clear]                       View or clear security alerts
  export <output.csv>                    Export known devices to CSV
""");
    }

    private static bool HasFlag(string[] args, string flag)
        => args.Any(a => a.Equals(flag, StringComparison.OrdinalIgnoreCase));

    private static string? GetOption(string[] args, string name)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (args[i].Equals(name, StringComparison.OrdinalIgnoreCase))
                return args[i + 1];
        }
        return null;
    }

    private static string? GetPositional(string[] args)
    {
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i].StartsWith('-'))
            {
                // Skip option value for known value flags
                if (args[i] is "-n" or "--count" or "--range" or "--max-hops" or "--type" or "--server" or "--broadcast" or "--port")
                    i++;
                continue;
            }
            return args[i];
        }
        return null;
    }

    private static string Truncate(string s, int max)
        => s.Length <= max ? s : s[..(max - 1)] + "…";
}
