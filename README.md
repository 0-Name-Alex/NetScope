# ◉ NetScope

**Fing-style Local Network Scanner, Security Monitor & Diagnostic Suite for Windows 11**

NetScope combines a modern dark-theme **WPF desktop application** (with system tray monitoring) and an **interactive arrow-key CLI** (`netscope`) powered by a shared **.NET 10** networking core.

---

## ✨ Features

### 1. Multi-Protocol LAN Discovery
- **Subnet Sweep**: Concurrent ICMP ping + TCP quick-probe + native Windows `SendARP` (`iphlpapi.dll`) MAC resolution + OS ARP table merge.
- **Name & Service Resolution**: Reverse DNS, NetBIOS (`UDP 137`), and SSDP/UPnP (`239.255.255.250:1900`) discovery.
- **Vendor & Device Classification**: Built-in IEEE OUI MAC-to-vendor lookup, randomized/locally administered MAC detection, and automatic device-type classification (Router, Desktop, Laptop, Phone, Tablet, Smart TV, IoT, Printer, NAS, Console, Speaker).
- **Device Customization**: Assign custom nicknames, device types, trusted/untrusted flags, and notes.

### 2. Security & Background Monitoring
- **Intruder & Change Alerts**: Detects unknown/untrusted devices joining the LAN, IP address changes, and gateway MAC changes (ARP spoofing indicator).
- **Risky Port Audit**: Flags high-risk open ports (`21/FTP`, `23/Telnet`, `1433/MSSQL`, `3306/MySQL`, `3389/RDP`, `5432/PostgreSQL`, `5900/VNC`).
- **Outage Heartbeat & Tray Alerts**: Periodic connectivity check with Windows tray balloon notifications and an event timeline persisted to `%LocalAppData%\NetScope\network_state.json`.

### 3. Built-in Network Diagnostic Tools
- **Ping**: Multi-packet latency with min/avg/max/loss statistics.
- **Port Scanner**: Top common ports or custom port ranges with service names and risk levels.
- **Traceroute**: Hop-by-hop IP, RTT, and reverse DNS path tracing.
- **DNS Lookup**: Direct UDP queries for `A`, `AAAA`, `MX`, `NS`, `TXT`, `CNAME`, and `PTR` records.
- **Wake-on-LAN (WoL)**: Send UDP magic packets to wake devices by MAC address.
- **Speed Test**: Latency, jitter, download, and upload throughput test via Cloudflare Edge.

---

## 🖥️ Two Ways to Use NetScope

### 1. Desktop App (`NetScope.App`)
```powershell
dotnet run --project src/NetScope.App/NetScope.App.csproj -c Release
```
- **Overview**: Active adapter, Wi-Fi SSID/BSSID/signal/channel, gateway, DNS, and public IP/ISP.
- **Devices**: Searchable/filterable device table, right-hand **Device Inspector** drawer, quick actions, and CSV export.
- **Security & Alerts**, **Network Tools**, **Timeline**, **Settings**, and **System Tray** minimize/notifications.

### 2. Interactive Arrow-Key CLI (`netscope`)
Launch with no arguments for the interactive terminal UI (live progress bars, `↑`/`↓` navigation, bottom live device stats preview, and per-device open-port inspection):
```powershell
dotnet run --project src/NetScope.Cli/NetScope.Cli.csproj -c Release
```
Or run direct subcommands for scripting:
```powershell
netscope info [--json]
netscope scan [--ports] [--json] [--no-save]
netscope devices [--online|--offline|--untrusted] [--json]
netscope ping <target> [-n <count>]
netscope ports <target> [--range 1-1024 | --top]
netscope trace <target> [--max-hops <n>]
netscope dns <query> [--type A|AAAA|MX|NS|TXT|CNAME|PTR] [--server 1.1.1.1]
netscope wol <mac> [--broadcast 255.255.255.255] [--port 9]
netscope speedtest [--json]
netscope alerts [--clear]
netscope export <output.csv>
```

---

## 🏗️ Project Structure

```text
NetScope/
├── NetScope.slnx
├── src/
│   ├── NetScope.Core/    # Networking, discovery, OUI DB, tools, security monitor, persistence
│   ├── NetScope.App/     # .NET 10 WPF desktop UI + system tray monitor
│   └── NetScope.Cli/     # Interactive arrow-key TUI & scriptable CLI (netscope.exe)
└── tests/
    └── NetScope.Tests/   # xUnit unit tests for Core & CLI
```

---

## 🛠️ Build & Test

Requires **.NET 10 SDK** on Windows 10/11:

```powershell
# Run unit tests
dotnet test NetScope.slnx -c Release

# Build Release binaries
dotnet build NetScope.slnx -c Release
```
