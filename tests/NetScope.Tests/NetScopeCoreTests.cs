using NetScope.Core.Models;
using NetScope.Core.Services;
using Xunit;

namespace NetScope.Tests;

public sealed class NetScopeCoreTests
{
    [Fact]
    public void OuiLookup_ResolvesKnownVendors_AndDetectsRandomizedMac()
    {
        Assert.Equal("Apple", OuiDatabase.LookupVendor("28-CF-E9-11-22-33"));
        Assert.Equal("Espressif", OuiDatabase.LookupVendor("24:6f:28:aa:bb:cc"));
        Assert.True(OuiDatabase.IsLocallyAdministered("02:11:22:33:44:55"));
        Assert.False(OuiDatabase.IsLocallyAdministered("28:CF:E9:11:22:33"));
        Assert.Equal("Private / Randomized MAC", OuiDatabase.LookupVendor("06:AA:BB:CC:DD:EE"));
    }

    [Fact]
    public void InferDeviceType_ClassifiesGatewayIoTAndPrinter()
    {
        Assert.Equal(DeviceType.Router, OuiDatabase.InferDeviceType("Unknown", "", [], isGateway: true, isLocalHost: false));
        Assert.Equal(DeviceType.IoT, OuiDatabase.InferDeviceType("Espressif", "esp32-sensor", [], isGateway: false, isLocalHost: false));
        Assert.Equal(DeviceType.Printer, OuiDatabase.InferDeviceType("Brother", "BRN1234", [], isGateway: false, isLocalHost: false));
    }

    [Fact]
    public void EnumerateSubnetHosts_HandlesSlash24AndCapsLargeSubnets()
    {
        var slash24 = NetworkInfoService.EnumerateSubnetHosts("192.168.1.42", "255.255.255.0");
        Assert.Equal(254, slash24.Count);
        Assert.Equal("192.168.1.1", slash24[0].ToString());
        Assert.Equal("192.168.1.254", slash24[^1].ToString());

        var slash16 = NetworkInfoService.EnumerateSubnetHosts("10.0.5.10", "255.255.0.0");
        Assert.Equal(254, slash16.Count);
        Assert.Equal("10.0.5.1", slash16[0].ToString());
    }

    [Fact]
    public void SecurityMonitor_DetectsNewDeviceIpChangeAndGatewayMacChange()
    {
        var monitor = new SecurityMonitorService();
        var state = new PersistedState
        {
            LastKnownGatewayIp = "192.168.1.1",
            LastKnownGatewayMac = "AA:BB:CC:DD:EE:01",
            Devices =
            [
                new NetworkDevice
                {
                    MacAddress = "11:22:33:44:55:66",
                    IpAddress = "192.168.1.20",
                    IsOnline = true,
                    IsTrusted = true
                }
            ]
        };

        var adapter = new NetworkAdapterInfo
        {
            GatewayIp = "192.168.1.1",
            GatewayMac = "AA:BB:CC:DD:EE:99" // Changed MAC!
        };

        var scanned = new List<NetworkDevice>
        {
            new()
            {
                MacAddress = "11:22:33:44:55:66",
                IpAddress = "192.168.1.25", // Changed IP!
                Vendor = "Dell",
                IsOnline = true
            },
            new()
            {
                MacAddress = "77:88:99:AA:BB:CC",
                IpAddress = "192.168.1.50",
                Vendor = "Xiaomi",
                IsOnline = true,
                IsTrusted = false,
                OpenPorts = [new PortResult { Port = 23, ServiceName = "Telnet", Risk = RiskLevel.High, RiskReason = "Plaintext" }]
            }
        };

        var (merged, events, alerts) = monitor.ReconcileScan(state, scanned, adapter);

        Assert.Equal(2, merged.Count);
        Assert.Contains(events, e => e.EventType == "IpChanged");
        Assert.Contains(events, e => e.EventType == "NewDevice");
        Assert.Contains(alerts, a => a.Title.Contains("Gateway MAC Address Changed"));
        Assert.Contains(alerts, a => a.Title.Contains("Unknown device joined"));
        Assert.Contains(alerts, a => a.Title.Contains("High-risk port 23"));
    }

    [Fact]
    public void Persistence_RoundtripsStateAndExportsCsv()
    {
        var tempFile = Path.Combine(Path.GetTempPath(), $"netscope_test_{Guid.NewGuid():N}.json");
        try
        {
            var svc = new StatePersistenceService(tempFile);
            var state = new PersistedState
            {
                Devices =
                [
                    new NetworkDevice
                    {
                        IpAddress = "192.168.1.10",
                        MacAddress = "AA:BB:CC:11:22:33",
                        CustomName = "My Desktop",
                        Vendor = "Intel",
                        IsOnline = true
                    }
                ]
            };

            svc.Save(state);
            var loaded = svc.Load();
            Assert.Single(loaded.Devices);
            Assert.Equal("My Desktop", loaded.Devices[0].CustomName);

            var csv = StatePersistenceService.ExportDevicesToCsv(loaded.Devices);
            Assert.Contains("My Desktop", csv);
            Assert.Contains("192.168.1.10", csv);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public async Task WakeOnLan_RejectsInvalidMac()
    {
        var tools = new NetworkToolsService();
        await Assert.ThrowsAsync<ArgumentException>(() => tools.SendWakeOnLanAsync("INVALID"));
    }
}
