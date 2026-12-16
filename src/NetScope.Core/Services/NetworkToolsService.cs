using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using NetScope.Core.Models;

namespace NetScope.Core.Services;

public sealed class NetworkToolsService
{
    public static readonly int[] TopCommonPorts =
    [
        21, 22, 23, 25, 53, 80, 110, 135, 139, 143, 443, 445,
        548, 554, 631, 993, 995, 1433, 1883, 3306, 3389, 5000,
        5353, 5432, 5900, 8000, 8008, 8080, 8443, 8883, 9100
    ];

    private static readonly Dictionary<int, (string Name, RiskLevel Risk, string Reason)> PortCatalog = new()
    {
        [21] = ("FTP", RiskLevel.High, "Unencrypted file transfer"),
        [22] = ("SSH", RiskLevel.Low, "Remote shell (ensure key auth)"),
        [23] = ("Telnet", RiskLevel.High, "Plaintext remote shell"),
        [25] = ("SMTP", RiskLevel.Medium, "Mail relay port"),
        [53] = ("DNS", RiskLevel.Info, "Domain name service"),
        [80] = ("HTTP", RiskLevel.Low, "Unencrypted web interface"),
        [110] = ("POP3", RiskLevel.Medium, "Unencrypted mail retrieval"),
        [135] = ("MS-RPC", RiskLevel.Medium, "Windows RPC endpoint"),
        [139] = ("NetBIOS", RiskLevel.Medium, "Legacy Windows file sharing"),
        [143] = ("IMAP", RiskLevel.Medium, "Unencrypted mail access"),
        [443] = ("HTTPS", RiskLevel.Info, "Encrypted web interface"),
        [445] = ("SMB", RiskLevel.Medium, "Windows file sharing (restrict to LAN)"),
        [548] = ("AFP", RiskLevel.Low, "Apple Filing Protocol"),
        [554] = ("RTSP", RiskLevel.Medium, "Camera/media stream"),
        [631] = ("IPP", RiskLevel.Info, "Network printing"),
        [993] = ("IMAPS", RiskLevel.Info, "Encrypted IMAP"),
        [995] = ("POP3S", RiskLevel.Info, "Encrypted POP3"),
        [1433] = ("MSSQL", RiskLevel.High, "Database exposed"),
        [1883] = ("MQTT", RiskLevel.Medium, "Unencrypted IoT broker"),
        [3306] = ("MySQL", RiskLevel.High, "Database exposed"),
        [3389] = ("RDP", RiskLevel.High, "Remote Desktop exposed"),
        [5000] = ("UPnP/HTTP", RiskLevel.Low, "Local service / NAS UI"),
        [5353] = ("mDNS", RiskLevel.Info, "Bonjour / ZeroConf"),
        [5432] = ("PostgreSQL", RiskLevel.High, "Database exposed"),
        [5900] = ("VNC", RiskLevel.High, "Remote screen sharing"),
        [8000] = ("HTTP-Alt", RiskLevel.Low, "Web / camera interface"),
        [8008] = ("Chromecast", RiskLevel.Info, "Google Cast HTTP"),
        [8080] = ("HTTP-Proxy", RiskLevel.Low, "Alternate web service"),
        [8443] = ("HTTPS-Alt", RiskLevel.Info, "Alternate HTTPS"),
        [8883] = ("MQTTS", RiskLevel.Info, "Encrypted MQTT"),
        [9100] = ("JetDirect", RiskLevel.Info, "RAW network printing")
    };

    public async Task<PingSample> PingOnceAsync(string target, int sequence, int timeoutMs = 2000, CancellationToken ct = default)
    {
        try
        {
            using var ping = new Ping();
            var reply = await ping.SendPingAsync(target, timeoutMs).WaitAsync(ct);
            return new PingSample
            {
                Sequence = sequence,
                Success = reply.Status == IPStatus.Success,
                RoundtripMs = reply.Status == IPStatus.Success ? reply.RoundtripTime : -1,
                Ttl = reply.Options?.Ttl ?? 0,
                Status = reply.Status.ToString(),
                Timestamp = DateTime.UtcNow
            };
        }
        catch (Exception ex)
        {
            return new PingSample
            {
                Sequence = sequence,
                Success = false,
                RoundtripMs = -1,
                Status = ex.Message,
                Timestamp = DateTime.UtcNow
            };
        }
    }

    public static async Task<List<PortResult>> ScanPortsInternalAsync(
        string target,
        IEnumerable<int> ports,
        int timeoutMs = 350,
        IProgress<(int Done, int Total)>? progress = null,
        CancellationToken ct = default)
    {
        var portList = ports.Distinct().OrderBy(p => p).ToList();
        var openPorts = new ConcurrentBag<PortResult>();
        var done = 0;

        using var sem = new SemaphoreSlim(64);
        var tasks = portList.Select(async port =>
        {
            await sem.WaitAsync(ct);
            try
            {
                using var tcp = new TcpClient();
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(timeoutMs);

                await tcp.ConnectAsync(target, port, cts.Token);

                var info = PortCatalog.TryGetValue(port, out var cat)
                    ? cat
                    : ("Unknown", RiskLevel.Info, string.Empty);

                openPorts.Add(new PortResult
                {
                    Port = port,
                    ServiceName = info.Item1,
                    Risk = info.Item2,
                    RiskReason = info.Item3
                });
            }
            catch
            {
                // Port closed or filtered
            }
            finally
            {
                var current = Interlocked.Increment(ref done);
                if (current % 10 == 0 || current == portList.Count)
                    progress?.Report((current, portList.Count));
                sem.Release();
            }
        });

        await Task.WhenAll(tasks);
        return openPorts.OrderBy(p => p.Port).ToList();
    }

    public Task<List<PortResult>> ScanPortsAsync(
        string target,
        int startPort,
        int endPort,
        IProgress<(int Done, int Total)>? progress = null,
        CancellationToken ct = default)
    {
        var start = Math.Clamp(startPort, 1, 65535);
        var end = Math.Clamp(endPort, start, 65535);
        var ports = Enumerable.Range(start, end - start + 1);
        return ScanPortsInternalAsync(target, ports, 300, progress, ct);
    }

    public async IAsyncEnumerable<TracerouteHop> TracerouteAsync(
        string target,
        int maxHops = 30,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
    {
        IPAddress? destIp = null;
        try
        {
            var addrs = await Dns.GetHostAddressesAsync(target, ct);
            destIp = addrs.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork) ?? addrs.FirstOrDefault();
        }
        catch
        {
            yield break;
        }

        if (destIp is null)
            yield break;

        var buffer = Encoding.ASCII.GetBytes("NetScopeTracePacket0123456789");
        using var ping = new Ping();

        for (var ttl = 1; ttl <= maxHops; ttl++)
        {
            ct.ThrowIfCancellationRequested();

            var options = new PingOptions(ttl, true);
            var sw = Stopwatch.StartNew();
            PingReply? reply = null;
            string statusText;

            try
            {
                reply = await ping.SendPingAsync(destIp, 2000, buffer, options).WaitAsync(ct);
                sw.Stop();
                statusText = reply.Status.ToString();
            }
            catch (Exception ex)
            {
                sw.Stop();
                statusText = ex.Message;
            }

            if (reply is null || reply.Status == IPStatus.TimedOut)
            {
                yield return new TracerouteHop
                {
                    HopNumber = ttl,
                    IpAddress = "*",
                    Hostname = "Request timed out",
                    RoundtripMs = null,
                    Status = "TimedOut"
                };
                continue;
            }

            var hopIp = reply.Address?.ToString() ?? "*";
            var hopHost = string.Empty;
            if (reply.Address is not null)
            {
                try
                {
                    using var dnsCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    dnsCts.CancelAfter(350);
                    var entry = await Dns.GetHostEntryAsync(reply.Address).WaitAsync(dnsCts.Token);
                    hopHost = entry.HostName;
                }
                catch
                {
                    // No rDNS
                }
            }

            yield return new TracerouteHop
            {
                HopNumber = ttl,
                IpAddress = hopIp,
                Hostname = hopHost,
                RoundtripMs = sw.ElapsedMilliseconds,
                Status = statusText
            };

            if (reply.Status == IPStatus.Success)
                yield break;
        }
    }

    public async Task<List<DnsRecordResult>> DnsLookupAsync(
        string query,
        string recordType,
        string dnsServer = "1.1.1.1",
        CancellationToken ct = default)
    {
        var results = new List<DnsRecordResult>();
        var qtype = recordType.ToUpperInvariant() switch
        {
            "A" => (ushort)1,
            "NS" => (ushort)2,
            "CNAME" => (ushort)5,
            "PTR" => (ushort)12,
            "MX" => (ushort)15,
            "TXT" => (ushort)16,
            "AAAA" => (ushort)28,
            _ => (ushort)1
        };

        var effectiveQuery = query.Trim();
        if (qtype == 12 && IPAddress.TryParse(effectiveQuery, out var ip) && ip.AddressFamily == AddressFamily.InterNetwork)
        {
            effectiveQuery = string.Join(".", ip.GetAddressBytes().Reverse()) + ".in-addr.arpa";
        }

        var packet = BuildDnsQuery(effectiveQuery, qtype, out var txId);
        using var udp = new UdpClient();
        await udp.SendAsync(packet, packet.Length, dnsServer, 53);

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(3000);
        var response = await udp.ReceiveAsync(cts.Token);
        var buf = response.Buffer;

        if (buf.Length < 12 || BinaryPrimitives.ReadUInt16BigEndian(buf.AsSpan(0, 2)) != txId)
            return results;

        var qdCount = BinaryPrimitives.ReadUInt16BigEndian(buf.AsSpan(4, 2));
        var anCount = BinaryPrimitives.ReadUInt16BigEndian(buf.AsSpan(6, 2));

        var offset = 12;
        for (var i = 0; i < qdCount; i++)
        {
            ReadDnsName(buf, ref offset);
            offset += 4; // QTYPE + QCLASS
        }

        for (var i = 0; i < anCount && offset < buf.Length; i++)
        {
            var name = ReadDnsName(buf, ref offset);
            if (offset + 10 > buf.Length) break;

            var type = BinaryPrimitives.ReadUInt16BigEndian(buf.AsSpan(offset, 2));
            var ttl = BinaryPrimitives.ReadUInt32BigEndian(buf.AsSpan(offset + 4, 4));
            var rdLen = BinaryPrimitives.ReadUInt16BigEndian(buf.AsSpan(offset + 8, 2));
            offset += 10;

            if (offset + rdLen > buf.Length) break;

            var value = ParseRdata(buf, offset, rdLen, type);
            offset += rdLen;

            results.Add(new DnsRecordResult
            {
                Name = name,
                RecordType = TypeCodeToString(type),
                Ttl = ttl,
                Value = value
            });
        }

        return results;
    }

    public async Task SendWakeOnLanAsync(string macAddress, string broadcastIp = "255.255.255.255", int port = 9)
    {
        var clean = new string(macAddress.Where(Uri.IsHexDigit).ToArray());
        if (clean.Length != 12)
            throw new ArgumentException("MAC address must contain 12 hex digits.", nameof(macAddress));

        var macBytes = Enumerable.Range(0, 6)
            .Select(i => Convert.ToByte(clean.Substring(i * 2, 2), 16))
            .ToArray();

        var packet = new byte[6 + 16 * 6];
        Array.Fill(packet, (byte)0xFF, 0, 6);
        for (var i = 0; i < 16; i++)
            Buffer.BlockCopy(macBytes, 0, packet, 6 + i * 6, 6);

        using var udp = new UdpClient();
        udp.EnableBroadcast = true;
        await udp.SendAsync(packet, packet.Length, broadcastIp, port);
    }

    public async Task<SpeedTestResult> RunSpeedTestAsync(
        IProgress<SpeedTestProgress>? progress = null,
        CancellationToken ct = default)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("NetScope/1.0");

        // 1. Latency & Jitter
        progress?.Report(new SpeedTestProgress { Stage = "Measuring latency...", ProgressPercent = 5 });
        var latencies = new List<double>();
        for (var i = 0; i < 5; i++)
        {
            var sw = Stopwatch.StartNew();
            using var resp = await http.GetAsync("https://speed.cloudflare.com/__down?bytes=0", ct);
            sw.Stop();
            latencies.Add(sw.Elapsed.TotalMilliseconds);
        }

        var avgPing = latencies.Average();
        var jitter = latencies.Count > 1
            ? latencies.Zip(latencies.Skip(1), (a, b) => Math.Abs(a - b)).Average()
            : 0;

        // 2. Download test (15 MB)
        progress?.Report(new SpeedTestProgress { Stage = "Testing download speed...", ProgressPercent = 20 });
        const int downloadBytes = 15_000_000;
        var dlSw = Stopwatch.StartNew();
        long totalRead = 0;
        using (var resp = await http.GetAsync($"https://speed.cloudflare.com/__down?bytes={downloadBytes}", HttpCompletionOption.ResponseHeadersRead, ct))
        {
            resp.EnsureSuccessStatusCode();
            await using var stream = await resp.Content.ReadAsStreamAsync(ct);
            var buffer = new byte[65536];
            int read;
            while ((read = await stream.ReadAsync(buffer, ct)) > 0)
            {
                totalRead += read;
                var sec = Math.Max(dlSw.Elapsed.TotalSeconds, 0.05);
                var mbps = (totalRead * 8.0) / (sec * 1_000_000.0);
                var pct = 20 + ((double)totalRead / downloadBytes) * 45;
                progress?.Report(new SpeedTestProgress { Stage = "Downloading...", CurrentMbps = mbps, ProgressPercent = Math.Min(pct, 65) });
            }
        }
        dlSw.Stop();
        var downloadMbps = (totalRead * 8.0) / (Math.Max(dlSw.Elapsed.TotalSeconds, 0.05) * 1_000_000.0);

        // 3. Upload test (5 MB)
        progress?.Report(new SpeedTestProgress { Stage = "Testing upload speed...", ProgressPercent = 70 });
        const int uploadBytes = 5_000_000;
        var payload = new byte[uploadBytes];
        Random.Shared.NextBytes(payload);

        var ulSw = Stopwatch.StartNew();
        using (var content = new ByteArrayContent(payload))
        {
            using var resp = await http.PostAsync("https://speed.cloudflare.com/__up", content, ct);
            resp.EnsureSuccessStatusCode();
        }
        ulSw.Stop();
        var uploadMbps = (uploadBytes * 8.0) / (Math.Max(ulSw.Elapsed.TotalSeconds, 0.05) * 1_000_000.0);

        progress?.Report(new SpeedTestProgress { Stage = "Completed", CurrentMbps = uploadMbps, ProgressPercent = 100 });

        return new SpeedTestResult
        {
            PingMs = Math.Round(avgPing, 1),
            JitterMs = Math.Round(jitter, 1),
            DownloadMbps = Math.Round(downloadMbps, 2),
            UploadMbps = Math.Round(uploadMbps, 2),
            Server = "Cloudflare Edge",
            Timestamp = DateTime.UtcNow
        };
    }

    private static byte[] BuildDnsQuery(string domain, ushort qtype, out ushort txId)
    {
        txId = (ushort)Random.Shared.Next(1, 65535);
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);

        Span<byte> header = stackalloc byte[12];
        BinaryPrimitives.WriteUInt16BigEndian(header[0..2], txId);
        BinaryPrimitives.WriteUInt16BigEndian(header[2..4], 0x0100); // Standard query, recursion desired
        BinaryPrimitives.WriteUInt16BigEndian(header[4..6], 1);      // QDCOUNT = 1
        bw.Write(header);

        foreach (var label in domain.TrimEnd('.').Split('.'))
        {
            var bytes = Encoding.ASCII.GetBytes(label);
            bw.Write((byte)bytes.Length);
            bw.Write(bytes);
        }
        bw.Write((byte)0);

        Span<byte> qtail = stackalloc byte[4];
        BinaryPrimitives.WriteUInt16BigEndian(qtail[0..2], qtype);
        BinaryPrimitives.WriteUInt16BigEndian(qtail[2..4], 1); // IN class
        bw.Write(qtail);

        return ms.ToArray();
    }

    private static string ReadDnsName(byte[] buf, ref int offset)
    {
        var labels = new List<string>();
        var jumped = false;
        var originalOffset = offset;
        var guard = 0;

        while (offset < buf.Length && guard++ < 64)
        {
            var len = buf[offset];
            if (len == 0)
            {
                if (!jumped) offset++;
                break;
            }

            if ((len & 0xC0) == 0xC0)
            {
                if (offset + 1 >= buf.Length) break;
                var ptr = ((len & 0x3F) << 8) | buf[offset + 1];
                if (!jumped) originalOffset = offset + 2;
                offset = ptr;
                jumped = true;
                continue;
            }

            offset++;
            if (offset + len > buf.Length) break;
            labels.Add(Encoding.ASCII.GetString(buf, offset, len));
            offset += len;
        }

        if (jumped)
            offset = originalOffset;

        return string.Join(".", labels);
    }

    private static string ParseRdata(byte[] buf, int offset, int rdLen, ushort type)
    {
        switch (type)
        {
            case 1 when rdLen == 4:
                return new IPAddress(buf.AsSpan(offset, 4)).ToString();
            case 28 when rdLen == 16:
                return new IPAddress(buf.AsSpan(offset, 16)).ToString();
            case 2 or 5 or 12:
            {
                var tmp = offset;
                return ReadDnsName(buf, ref tmp);
            }
            case 15 when rdLen >= 3:
            {
                var pref = BinaryPrimitives.ReadUInt16BigEndian(buf.AsSpan(offset, 2));
                var tmp = offset + 2;
                return $"{pref} {ReadDnsName(buf, ref tmp)}";
            }
            case 16:
            {
                var sb = new StringBuilder();
                var end = offset + rdLen;
                var cur = offset;
                while (cur < end)
                {
                    var len = buf[cur++];
                    if (cur + len > end) break;
                    sb.Append(Encoding.UTF8.GetString(buf, cur, len));
                    cur += len;
                }
                return sb.ToString();
            }
            default:
                return BitConverter.ToString(buf, offset, rdLen);
        }
    }

    private static string TypeCodeToString(ushort type) => type switch
    {
        1 => "A",
        2 => "NS",
        5 => "CNAME",
        6 => "SOA",
        12 => "PTR",
        15 => "MX",
        16 => "TXT",
        28 => "AAAA",
        _ => $"TYPE{type}"
    };
}
