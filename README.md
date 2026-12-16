<div align="center">

# ◉ NetScope

**Fing-style Local Network Scanner, Security Monitor & Diagnostic Suite for Windows.**  
Built with **.NET 10**, **C# 14**, and **WPF** — featuring both a dark-mode **Desktop App** (with system tray monitoring) and an **Interactive Arrow-Key CLI** (`netscope`).

[![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11%20(x64)-0078D6?logo=windows&logoColor=white)](https://github.com/0-Name-Alex/NetScope)
[![.NET](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)
[![Language](https://img.shields.io/badge/Language-C%23%2014-239120?logo=csharp&logoColor=white)](https://github.com/0-Name-Alex/NetScope)
[![UI](https://img.shields.io/badge/UI-WPF%20%2B%20Interactive%20CLI-0EA5E9)](https://github.com/0-Name-Alex/NetScope)
[![Local-First](https://img.shields.io/badge/Privacy-100%25%20Local-22C55E)](https://github.com/0-Name-Alex/NetScope)

</div>

---

## 🤔 What is NetScope?

NetScope is a **local-first network discovery and diagnostic tool** for Windows 10/11. It scans your Wi-Fi or Ethernet subnet, identifies devices by MAC vendor and service fingerprints, alerts you when unknown devices or risky ports appear, and packs a full suite of network utilities into both a native desktop UI and a terminal TUI.

> 🔒 **100% local state** — device history, custom nicknames, alerts, and event timelines are stored locally in `%LocalAppData%\NetScope\network_state.json`.

---

## ✨ Features at a Glance

| Feature | Details |
|---|---|
| 📡 **Multi-Protocol LAN Discovery** | Concurrent ICMP sweep, TCP quick-probe, native Windows `SendARP` (`iphlpapi.dll`) MAC resolution, and OS ARP table merge. |
| 🏷️ **Vendor & Device Fingerprinting** | Reverse DNS, NetBIOS (`UDP 137`), SSDP/UPnP (`239.255.255.250:1900`), built-in IEEE OUI vendor lookup, randomized MAC detection, and auto device-type icons. |
| 🛡️ **Security & Intruder Alerts** | Flags unknown/untrusted devices joining the LAN, IP address changes, gateway MAC changes (ARP spoofing indicator), and risky open ports (`FTP`, `Telnet`, `RDP`, `VNC`, `MSSQL`, `MySQL`). |
| 📶 **Wi-Fi & Public IP Telemetry** | Active adapter details, CIDR, gateway IP/MAC, DNS servers, `netsh wlan` SSID/BSSID/signal/channel, and public IP/ISP/location lookup. |
| 🧰 **Built-in Diagnostic Tools** | **Ping** (min/avg/max/loss), **Port Scanner** (top common or custom range), **Traceroute**, **DNS Lookup** (`A`, `AAAA`, `MX`, `NS`, `TXT`, `CNAME`, `PTR`), **Wake-on-LAN**, and **Speed Test** (Cloudflare Edge). |
| 🖥️ **Desktop UI & System Tray** | Dark-theme WPF app with **Overview**, **Devices + Inspector Drawer**, **Security**, **Tools**, **Timeline**, **Settings**, auto-scan timer, and outage tray alerts. |
| ⌨️ **Interactive Arrow-Key CLI** | Launch `netscope` with no arguments for a sleek terminal menu with live progress bars, `↑`/`↓` navigation, bottom live stats preview, and per-device open-port inspection. |

---

## ⌨️ Interactive CLI & Commands (`netscope`)

Run `netscope` with no arguments (or `netscope tui`) to open the interactive arrow-key terminal interface:

```text
┌──────────────────────────────────────────────────────────────────────┐
│ ◉ NetScope Interactive CLI                                           │
│ Fing-style Local Network Scanner & Diagnostic Suite                  │
└──────────────────────────────────────────────────────────────────────┘
  ↑/↓ Navigate   Enter Select   Esc/Q Back

  ❯ Network Overview & Wi-Fi
    Scan Local Network
    Scan Local Network + Common Ports
    Browse Discovered Devices (Inspect & Ports)
    Ping Host
    Port Scanner
    ...
  ──────────────────────────────────────────────────────────────────────
  ℹ View active network adapter, Wi-Fi SSID/signal/channel, gateway, DNS, and public IP/ISP.
```

- **Live Progress Bars**: Real-time `[████████████░░░░] 62.0%` progress bars for LAN scans, port scans, and speed tests.
- **Device Inspector in Terminal**: After a scan completes, browse devices with `↑`/`↓` (with a live 2-line **Device Stats** preview at the bottom) and press `Enter` on any device to view/scan its **Open Ports**, **Ping**, **Wake-on-LAN**, **Trust/Untrust**, or **Rename**.

### Direct Subcommands (for Scripting)

| Command | Description |
|---|---|
| `netscope info [--json]` | Active adapter, Wi-Fi SSID/signal, gateway, DNS, and public IP/ISP |
| `netscope scan [--ports] [--json] [--no-save]` | Scan LAN for connected devices (optionally probe common ports) |
| `netscope devices [--online\|--offline\|--untrusted] [--json]` | List known devices from saved state |
| `netscope ping <target> [-n <count>]` | Ping host with min/avg/max/loss summary |
| `netscope ports <target> [--range 1-1024 \| --top]` | Scan TCP ports with service name & risk level |
| `netscope trace <target> [--max-hops <n>]` | Hop-by-hop traceroute with RTT & reverse DNS |
| `netscope dns <query> [--type A\|AAAA\|MX\|NS\|TXT\|CNAME\|PTR] [--server 1.1.1.1]` | Direct UDP DNS lookup |
| `netscope wol <mac> [--broadcast 255.255.255.255] [--port 9]` | Send Wake-on-LAN magic packet |
| `netscope speedtest [--json]` | Measure download, upload, ping, and jitter via Cloudflare Edge |
| `netscope alerts [--clear]` | View or clear security alerts |
| `netscope export <output.csv>` | Export known devices and open ports to CSV |

---

## 🏗️ Architecture

```text
NetScope/
├── NetScope.slnx
├── src/
│   ├── NetScope.Core/
│   │   ├── Models/NetworkModels.cs             # Devices, adapters, ports, alerts, events, settings
│   │   └── Services/
│   │       ├── DeviceDiscoveryService.cs       # Parallel ICMP/TCP/ARP sweep + NetBIOS + SSDP
│   │       ├── NativeArp.cs                    # iphlpapi.dll SendARP & OS ARP table reader
│   │       ├── NetworkInfoService.cs           # Adapter/CIDR, netsh Wi-Fi, public IP/ISP
│   │       ├── NetworkToolsService.cs          # Ping, port scan, traceroute, DNS, WoL, speed test
│   │       ├── OuiDatabase.cs                  # IEEE OUI vendor lookup & device-type inference
│   │       ├── SecurityMonitorService.cs       # Unknown device, IP/gateway MAC & port risk checks
│   │       └── StatePersistenceService.cs      # JSON state persistence & CSV export
│   ├── NetScope.App/                           # .NET 10 WPF dark-mode GUI & system tray monitor
│   └── NetScope.Cli/                           # Interactive arrow-key TUI & CLI (netscope.exe)
└── tests/
    └── NetScope.Tests/                         # xUnit unit tests for Core & CLI
```

---

## 🚀 Getting Started

### Requirements
- **Windows 10** (1809+) or **Windows 11**
- **.NET 10 SDK** (`winget install Microsoft.DotNet.SDK.10`)

### Clone, Build & Test
```powershell
git clone https://github.com/0-Name-Alex/NetScope.git
cd NetScope

# Run unit tests
dotnet test NetScope.slnx -c Release

# Build all projects
dotnet build NetScope.slnx -c Release
```

### Run Desktop App or CLI
```powershell
# Launch WPF Desktop App
dotnet run --project src/NetScope.App/NetScope.App.csproj -c Release

# Launch Interactive Arrow-Key CLI
dotnet run --project src/NetScope.Cli/NetScope.Cli.csproj -c Release
```

### Publish Standalone Single-File CLI
```powershell
dotnet publish src/NetScope.Cli/NetScope.Cli.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -o publish
```
