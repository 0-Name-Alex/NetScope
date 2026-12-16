using NetScope.Cli;
using NetScope.Core.Models;
using NetScope.Core.Services;
using Xunit;

namespace NetScope.Tests;

public sealed class CliRunnerTests
{
    [Fact]
    public async Task Help_PrintsUsageAndReturnsZero()
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var cli = new CliRunner(stdout, stderr);

        var code = await cli.RunAsync(["--help"]);

        Assert.Equal(0, code);
        Assert.Contains("NetScope CLI", stdout.ToString());
        Assert.Contains("speedtest", stdout.ToString());
        Assert.Equal(string.Empty, stderr.ToString());
    }

    [Fact]
    public async Task UnknownCommand_ReturnsOneWithError()
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var cli = new CliRunner(stdout, stderr);

        var code = await cli.RunAsync(["bogus"]);

        Assert.Equal(1, code);
        Assert.Contains("Unknown command 'bogus'", stderr.ToString());
    }

    [Fact]
    public async Task DevicesAlertsAndExport_ReadAndClearPersistedState()
    {
        var tempState = Path.Combine(Path.GetTempPath(), $"netscope_cli_{Guid.NewGuid():N}.json");
        var tempCsv = Path.Combine(Path.GetTempPath(), $"netscope_cli_{Guid.NewGuid():N}.csv");
        try
        {
            var persistence = new StatePersistenceService(tempState);
            persistence.Save(new PersistedState
            {
                Devices =
                [
                    new NetworkDevice
                    {
                        IpAddress = "192.168.1.10",
                        MacAddress = "AA:BB:CC:11:22:33",
                        CustomName = "Lab Server",
                        Vendor = "Dell",
                        DeviceType = DeviceType.NasServer,
                        IsOnline = true,
                        IsTrusted = true,
                        LatencyMs = 2
                    },
                    new NetworkDevice
                    {
                        IpAddress = "192.168.1.99",
                        MacAddress = "02:AA:BB:CC:DD:EE",
                        Vendor = "Private / Randomized MAC",
                        IsOnline = false,
                        IsTrusted = false
                    }
                ],
                Alerts =
                [
                    new SecurityAlert
                    {
                        Severity = RiskLevel.High,
                        Title = "Test Alert",
                        Description = "Open Telnet"
                    }
                ]
            });

            var stdout = new StringWriter();
            var cli = new CliRunner(stdout, new StringWriter(), tempState);

            Assert.Equal(0, await cli.RunAsync(["devices", "--online"]));
            Assert.Contains("Lab Server", stdout.ToString());
            Assert.DoesNotContain("192.168.1.99", stdout.ToString());

            stdout.GetStringBuilder().Clear();
            Assert.Equal(0, await cli.RunAsync(["alerts"]));
            Assert.Contains("Test Alert", stdout.ToString());

            Assert.Equal(0, await cli.RunAsync(["alerts", "--clear"]));
            Assert.Empty(persistence.Load().Alerts);

            Assert.Equal(0, await cli.RunAsync(["export", tempCsv]));
            Assert.True(File.Exists(tempCsv));
            Assert.Contains("Lab Server", File.ReadAllText(tempCsv));
        }
        finally
        {
            if (File.Exists(tempState)) File.Delete(tempState);
            if (File.Exists(tempCsv)) File.Delete(tempCsv);
        }
    }

    [Fact]
    public void InteractiveMenu_NavigatesWithArrowsAndReturnsSelectedOrNegativeOnEsc()
    {
        var keys = new Queue<ConsoleKeyInfo>(
        [
            new ConsoleKeyInfo('\0', ConsoleKey.DownArrow, false, false, false),
            new ConsoleKeyInfo('\0', ConsoleKey.DownArrow, false, false, false),
            new ConsoleKeyInfo('\0', ConsoleKey.UpArrow, false, false, false),
            new ConsoleKeyInfo('\r', ConsoleKey.Enter, false, false, false)
        ]);

        var selected = InteractiveMenu.SelectIndex(
            "Test",
            ["Item 0", "Item 1", "Item 2"],
            readKey: () => keys.Dequeue());

        Assert.Equal(1, selected);

        var escKeys = new Queue<ConsoleKeyInfo>(
        [
            new ConsoleKeyInfo('\0', ConsoleKey.UpArrow, false, false, false), // wraps to last
            new ConsoleKeyInfo('\x1b', ConsoleKey.Escape, false, false, false)
        ]);

        var cancelled = InteractiveMenu.SelectIndex(
            "Test",
            ["Item 0", "Item 1", "Item 2"],
            readKey: () => escKeys.Dequeue());

        Assert.Equal(-1, cancelled);
    }
}
