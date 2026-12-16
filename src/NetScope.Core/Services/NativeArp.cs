using System.Net;
using System.Runtime.InteropServices;

namespace NetScope.Core.Services;

public static partial class NativeArp
{
    [LibraryImport("iphlpapi.dll")]
    private static partial int SendARP(uint destIp, uint srcIp, byte[] macAddr, ref int phyAddrLen);

    public static string? ResolveMac(IPAddress targetIp, IPAddress? sourceIp = null)
    {
        if (targetIp.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
            return null;

        var destBytes = targetIp.GetAddressBytes();
        var destInt = BitConverter.ToUInt32(destBytes, 0);

        uint srcInt = 0;
        if (sourceIp is { AddressFamily: System.Net.Sockets.AddressFamily.InterNetwork })
            srcInt = BitConverter.ToUInt32(sourceIp.GetAddressBytes(), 0);

        var mac = new byte[6];
        var len = mac.Length;

        var result = SendARP(destInt, srcInt, mac, ref len);
        if (result != 0 || len != 6)
            return null;

        return string.Join(":", mac.Select(b => b.ToString("X2")));
    }

    public static async Task<Dictionary<string, string>> ReadOsArpTableAsync(CancellationToken ct = default)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo("arp", "-a")
            {
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = System.Diagnostics.Process.Start(psi);
            if (proc is null) return map;

            var output = await proc.StandardOutput.ReadToEndAsync(ct);
            await proc.WaitForExitAsync(ct);

            foreach (var rawLine in output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = rawLine.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 2 && IPAddress.TryParse(parts[0], out var ip) && ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                {
                    var mac = OuiDatabase.NormalizeMac(parts[1]);
                    if (mac.Length == 17 && mac != "FF:FF:FF:FF:FF:FF")
                        map[ip.ToString()] = mac;
                }
            }
        }
        catch
        {
            // Ignore fallback errors
        }

        return map;
    }
}
