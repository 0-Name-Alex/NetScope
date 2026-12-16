using NetScope.Core.Models;

namespace NetScope.Core.Services;

public sealed class SecurityMonitorService
{
    public (List<NetworkDevice> Merged, List<NetworkEvent> NewEvents, List<SecurityAlert> NewAlerts) ReconcileScan(
        PersistedState state,
        List<NetworkDevice> scannedDevices,
        NetworkAdapterInfo? activeAdapter)
    {
        var newEvents = new List<NetworkEvent>();
        var newAlerts = new List<SecurityAlert>();
        var existingByMac = state.Devices
            .Where(d => !string.IsNullOrWhiteSpace(d.MacAddress))
            .ToDictionary(d => d.MacAddress, StringComparer.OrdinalIgnoreCase);

        var scannedMacs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Check Gateway MAC change (potential ARP spoofing)
        if (activeAdapter is not null &&
            !string.IsNullOrWhiteSpace(activeAdapter.GatewayIp) &&
            !string.IsNullOrWhiteSpace(activeAdapter.GatewayMac))
        {
            if (!string.IsNullOrWhiteSpace(state.LastKnownGatewayIp) &&
                state.LastKnownGatewayIp == activeAdapter.GatewayIp &&
                !string.IsNullOrWhiteSpace(state.LastKnownGatewayMac) &&
                !string.Equals(state.LastKnownGatewayMac, activeAdapter.GatewayMac, StringComparison.OrdinalIgnoreCase))
            {
                var alert = new SecurityAlert
                {
                    Severity = RiskLevel.High,
                    Title = "Gateway MAC Address Changed",
                    Description = $"Gateway {activeAdapter.GatewayIp} MAC changed from {state.LastKnownGatewayMac} to {activeAdapter.GatewayMac}. This may indicate router replacement or ARP spoofing.",
                    TargetIp = activeAdapter.GatewayIp,
                    TargetMac = activeAdapter.GatewayMac
                };
                newAlerts.Add(alert);
                newEvents.Add(new NetworkEvent
                {
                    EventType = "GatewayMacChanged",
                    Title = alert.Title,
                    Details = alert.Description,
                    IpAddress = activeAdapter.GatewayIp,
                    MacAddress = activeAdapter.GatewayMac,
                    Severity = EventSeverity.Alert
                });
            }

            state.LastKnownGatewayIp = activeAdapter.GatewayIp;
            state.LastKnownGatewayMac = activeAdapter.GatewayMac;
        }

        foreach (var scanned in scannedDevices)
        {
            scannedMacs.Add(scanned.MacAddress);

            if (existingByMac.TryGetValue(scanned.MacAddress, out var known))
            {
                var wasOnline = known.IsOnline;
                var oldIp = known.IpAddress;

                known.IsOnline = true;
                known.IpAddress = scanned.IpAddress;
                known.LatencyMs = scanned.LatencyMs;
                known.LastSeen = DateTime.UtcNow;
                known.IsGateway = scanned.IsGateway;
                known.IsLocalHost = scanned.IsLocalHost;
                if (!string.IsNullOrWhiteSpace(scanned.Hostname))
                    known.Hostname = scanned.Hostname;
                if (scanned.Vendor != "Unknown Vendor")
                    known.Vendor = scanned.Vendor;
                if (scanned.OpenPorts.Count > 0)
                    known.OpenPorts = scanned.OpenPorts;
                if (scanned.DiscoveredServices.Count > 0)
                    known.DiscoveredServices = scanned.DiscoveredServices;
                if (known.DeviceType == DeviceType.Unknown)
                    known.DeviceType = scanned.DeviceType;

                if (!wasOnline)
                {
                    newEvents.Add(new NetworkEvent
                    {
                        EventType = "DeviceJoined",
                        Title = $"{known.DisplayName} came online",
                        Details = $"IP {known.IpAddress} ({known.Vendor})",
                        IpAddress = known.IpAddress,
                        MacAddress = known.MacAddress,
                        Severity = EventSeverity.Info
                    });
                }

                if (!string.Equals(oldIp, known.IpAddress, StringComparison.OrdinalIgnoreCase))
                {
                    newEvents.Add(new NetworkEvent
                    {
                        EventType = "IpChanged",
                        Title = $"{known.DisplayName} IP changed",
                        Details = $"{oldIp} → {known.IpAddress}",
                        IpAddress = known.IpAddress,
                        MacAddress = known.MacAddress,
                        Severity = EventSeverity.Warning
                    });
                }
            }
            else
            {
                existingByMac[scanned.MacAddress] = scanned;
                var isAlert = !scanned.IsLocalHost && !scanned.IsGateway && !scanned.IsTrusted;

                newEvents.Add(new NetworkEvent
                {
                    EventType = "NewDevice",
                    Title = $"New device discovered: {scanned.DisplayName}",
                    Details = $"IP {scanned.IpAddress} • MAC {scanned.MacAddress} • {scanned.Vendor}",
                    IpAddress = scanned.IpAddress,
                    MacAddress = scanned.MacAddress,
                    Severity = isAlert ? EventSeverity.Warning : EventSeverity.Info
                });

                if (isAlert)
                {
                    newAlerts.Add(new SecurityAlert
                    {
                        Severity = RiskLevel.Medium,
                        Title = $"Unknown device joined: {scanned.DisplayName}",
                        Description = $"New untrusted device ({scanned.Vendor}) appeared at {scanned.IpAddress} [{scanned.MacAddress}].",
                        TargetIp = scanned.IpAddress,
                        TargetMac = scanned.MacAddress
                    });
                }
            }

            // Check risky open ports
            foreach (var port in scanned.OpenPorts.Where(p => p.Risk == RiskLevel.High))
            {
                newAlerts.Add(new SecurityAlert
                {
                    Severity = RiskLevel.High,
                    Title = $"High-risk port {port.Port} ({port.ServiceName}) open on {scanned.DisplayName}",
                    Description = $"{port.RiskReason}. Target: {scanned.IpAddress}",
                    TargetIp = scanned.IpAddress,
                    TargetMac = scanned.MacAddress
                });
            }
        }

        // Mark devices not seen in this scan as offline
        foreach (var dev in existingByMac.Values)
        {
            if (!scannedMacs.Contains(dev.MacAddress) && dev.IsOnline)
            {
                dev.IsOnline = false;
                dev.LatencyMs = -1;
                newEvents.Add(new NetworkEvent
                {
                    EventType = "DeviceLeft",
                    Title = $"{dev.DisplayName} went offline",
                    Details = $"Last IP {dev.IpAddress}",
                    IpAddress = dev.IpAddress,
                    MacAddress = dev.MacAddress,
                    Severity = EventSeverity.Info
                });
            }
        }

        var merged = existingByMac.Values
            .OrderByDescending(d => d.IsOnline)
            .ThenByDescending(d => d.IsGateway)
            .ThenByDescending(d => d.IsLocalHost)
            .ThenBy(d => d.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        state.Devices = merged;
        state.Events.InsertRange(0, newEvents);
        if (state.Events.Count > 500)
            state.Events = state.Events.Take(500).ToList();

        state.Alerts.InsertRange(0, newAlerts);
        if (state.Alerts.Count > 200)
            state.Alerts = state.Alerts.Take(200).ToList();

        return (merged, newEvents, newAlerts);
    }
}
