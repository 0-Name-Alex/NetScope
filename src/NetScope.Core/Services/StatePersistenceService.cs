using System.Text;
using System.Text.Json;
using NetScope.Core.Models;

namespace NetScope.Core.Services;

public sealed class StatePersistenceService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly string _filePath;

    public StatePersistenceService(string? customPath = null)
    {
        if (!string.IsNullOrWhiteSpace(customPath))
        {
            _filePath = customPath;
        }
        else
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "NetScope");
            Directory.CreateDirectory(dir);
            _filePath = Path.Combine(dir, "network_state.json");
        }
    }

    public PersistedState Load()
    {
        try
        {
            if (!File.Exists(_filePath))
                return new PersistedState();

            var json = File.ReadAllText(_filePath);
            return JsonSerializer.Deserialize<PersistedState>(json, JsonOptions) ?? new PersistedState();
        }
        catch
        {
            return new PersistedState();
        }
    }

    public void Save(PersistedState state)
    {
        var dir = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var json = JsonSerializer.Serialize(state, JsonOptions);
        File.WriteAllText(_filePath, json, Encoding.UTF8);
    }

    public static string ExportDevicesToCsv(IEnumerable<NetworkDevice> devices)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Status,Name,IP,MAC,Vendor,Type,Trusted,LatencyMs,FirstSeen,LastSeen,OpenPorts");
        foreach (var d in devices)
        {
            var ports = string.Join(";", d.OpenPorts.Select(p => $"{p.Port}/{p.ServiceName}"));
            sb.AppendLine(string.Join(",",
                d.IsOnline ? "Online" : "Offline",
                CsvEscape(d.DisplayName),
                CsvEscape(d.IpAddress),
                CsvEscape(d.MacAddress),
                CsvEscape(d.Vendor),
                d.DeviceType,
                d.IsTrusted,
                d.LatencyMs,
                d.FirstSeen.ToString("O"),
                d.LastSeen.ToString("O"),
                CsvEscape(ports)));
        }
        return sb.ToString();
    }

    private static string CsvEscape(string val)
    {
        if (val.Contains(',') || val.Contains('"') || val.Contains('\n'))
            return $"\"{val.Replace("\"", "\"\"")}\"";
        return val;
    }
}
