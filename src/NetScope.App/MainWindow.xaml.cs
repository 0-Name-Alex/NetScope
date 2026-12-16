using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using NetScope.Core.Models;
using NetScope.Core.Services;

namespace NetScope.App;

public partial class MainWindow : Window
{
    private readonly NetworkInfoService _netInfoService = new();
    private readonly DeviceDiscoveryService _discoveryService = new();
    private readonly NetworkToolsService _toolsService = new();
    private readonly SecurityMonitorService _securityService = new();
    private readonly StatePersistenceService _persistence = new();

    private PersistedState _state = new();
    private NetworkAdapterInfo? _activeAdapter;
    private NetworkDevice? _selectedDevice;
    private CancellationTokenSource? _scanCts;
    private bool _isScanning;
    private bool _internetWasOnline = true;
    private bool _exiting;

    private readonly DispatcherTimer _autoScanTimer = new();
    private readonly DispatcherTimer _heartbeatTimer = new();
    private System.Windows.Forms.NotifyIcon? _trayIcon;

    public MainWindow()
    {
        InitializeComponent();
        InspDeviceType.ItemsSource = Enum.GetValues<DeviceType>();

        _state = _persistence.Load();
        LoadSettingsIntoUi();
        SetupTrayIcon();

        _autoScanTimer.Tick += async (_, _) => await StartScanAsync();
        _heartbeatTimer.Interval = TimeSpan.FromSeconds(15);
        _heartbeatTimer.Tick += async (_, _) => await CheckHeartbeatAsync();

        Loaded += async (_, _) =>
        {
            RefreshAllLists();
            await RefreshNetworkContextAsync();
            await CheckHeartbeatAsync();
            _heartbeatTimer.Start();
            ConfigureAutoScanTimer();
            await StartScanAsync();
        };
    }

    private void SetupTrayIcon()
    {
        _trayIcon = new System.Windows.Forms.NotifyIcon
        {
            Text = "NetScope — LAN & Security Monitor",
            Icon = System.Drawing.SystemIcons.Information,
            Visible = true
        };

        var menu = new System.Windows.Forms.ContextMenuStrip();
        menu.Items.Add("Open NetScope", null, (_, _) => Dispatcher.Invoke(RestoreFromTray));
        menu.Items.Add("Scan Network Now", null, async (_, _) => await Dispatcher.InvokeAsync(async () => await StartScanAsync()));
        menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => Dispatcher.Invoke(ExitApp));

        _trayIcon.ContextMenuStrip = menu;
        _trayIcon.DoubleClick += (_, _) => Dispatcher.Invoke(RestoreFromTray);
    }

    private void RestoreFromTray()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }

    private void ExitApp()
    {
        _exiting = true;
        _trayIcon?.Dispose();
        System.Windows.Application.Current.Shutdown();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_exiting && _state.Settings.MinimizeToTray)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        _trayIcon?.Dispose();
        base.OnClosing(e);
    }

    private void Nav_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button btn || btn.Tag is not string page)
            return;

        PageOverview.Visibility = page == "Overview" ? Visibility.Visible : Visibility.Collapsed;
        PageDevices.Visibility = page == "Devices" ? Visibility.Visible : Visibility.Collapsed;
        PageSecurity.Visibility = page == "Security" ? Visibility.Visible : Visibility.Collapsed;
        PageTools.Visibility = page == "Tools" ? Visibility.Visible : Visibility.Collapsed;
        PageTimeline.Visibility = page == "Timeline" ? Visibility.Visible : Visibility.Collapsed;
        PageSettings.Visibility = page == "Settings" ? Visibility.Visible : Visibility.Collapsed;
    }

    private async Task RefreshNetworkContextAsync()
    {
        var adapters = await Task.Run(() => _netInfoService.GetActiveAdapters());
        _activeAdapter = adapters.FirstOrDefault();

        if (_activeAdapter is null)
        {
            HeaderNetworkTitle.Text = "No active network adapter";
            HeaderSubnetBadge.Text = "Offline";
            return;
        }

        await _netInfoService.EnrichWifiDetailsAsync(_activeAdapter);

        var netLabel = !string.IsNullOrWhiteSpace(_activeAdapter.WifiSsid)
            ? $"Wi-Fi: {_activeAdapter.WifiSsid}"
            : _activeAdapter.Name;

        HeaderNetworkTitle.Text = netLabel;
        HeaderSubnetBadge.Text = _activeAdapter.Cidr;

        OvAdapter.Text = $"{_activeAdapter.Name} ({_activeAdapter.Description})";
        OvLocalIp.Text = _activeAdapter.Cidr;
        OvGatewayIp.Text = string.IsNullOrWhiteSpace(_activeAdapter.GatewayIp) ? "--" : _activeAdapter.GatewayIp;
        OvGatewayMac.Text = string.IsNullOrWhiteSpace(_activeAdapter.GatewayMac) ? "--" : _activeAdapter.GatewayMac;
        OvDns.Text = _activeAdapter.DnsServers.Count > 0 ? string.Join(", ", _activeAdapter.DnsServers) : "--";
        OvLinkSpeed.Text = _activeAdapter.LinkSpeedMbps > 0 ? $"{_activeAdapter.LinkSpeedMbps} Mbps" : "--";
        OvLocalMac.Text = _activeAdapter.MacAddress;

        OvSsid.Text = string.IsNullOrWhiteSpace(_activeAdapter.WifiSsid) ? "Wired / N/A" : _activeAdapter.WifiSsid;
        OvBssid.Text = string.IsNullOrWhiteSpace(_activeAdapter.WifiBssid) ? "--" : _activeAdapter.WifiBssid;
        OvSignal.Text = _activeAdapter.WifiSignalPercent.HasValue ? $"{_activeAdapter.WifiSignalPercent}%" : "--";
        OvChannel.Text = string.IsNullOrWhiteSpace(_activeAdapter.WifiChannel)
            ? "--"
            : $"Ch {_activeAdapter.WifiChannel} ({_activeAdapter.WifiRadio})";

        var pub = await _netInfoService.GetPublicIpInfoAsync();
        KpiPublicIp.Text = pub.Ip;
        KpiIsp.Text = pub.Isp;
        OvLocation.Text = string.IsNullOrWhiteSpace(pub.LocationDisplay) ? "--" : pub.LocationDisplay;
    }

    private async Task CheckHeartbeatAsync()
    {
        try
        {
            using var ping = new Ping();
            var internetOk = false;
            try
            {
                var r = await ping.SendPingAsync("1.1.1.1", 1500);
                internetOk = r.Status == IPStatus.Success;
            }
            catch
            {
                internetOk = false;
            }

            InternetDot.Fill = internetOk
                ? (System.Windows.Media.Brush)FindResource("OnlineGreen")
                : (System.Windows.Media.Brush)FindResource("DangerRed");
            InternetStatusText.Text = internetOk ? "Online" : "Offline / Outage";

            if (_internetWasOnline != internetOk)
            {
                _internetWasOnline = internetOk;
                var ev = new NetworkEvent
                {
                    EventType = internetOk ? "InternetRestored" : "InternetOutage",
                    Title = internetOk ? "Internet connection restored" : "Internet outage detected",
                    Details = internetOk ? "Connectivity to 1.1.1.1 resumed." : "Unable to reach 1.1.1.1.",
                    Severity = internetOk ? EventSeverity.Info : EventSeverity.Alert
                };
                _state.Events.Insert(0, ev);
                _persistence.Save(_state);
                RefreshAllLists();

                if (_state.Settings.NotifyOnOutage)
                    ShowTrayBalloon("NetScope Connectivity", ev.Title, internetOk ? System.Windows.Forms.ToolTipIcon.Info : System.Windows.Forms.ToolTipIcon.Error);
            }

            if (_activeAdapter is not null && !string.IsNullOrWhiteSpace(_activeAdapter.GatewayIp))
            {
                var gw = await ping.SendPingAsync(_activeAdapter.GatewayIp, 1000);
                GatewayPingText.Text = gw.Status == IPStatus.Success
                    ? $"Gateway: {gw.RoundtripTime} ms"
                    : "Gateway: unreachable";
            }
        }
        catch
        {
            // Ignore heartbeat error
        }
    }

    private async void ScanNow_Click(object sender, RoutedEventArgs e)
    {
        if (_isScanning)
        {
            _scanCts?.Cancel();
            return;
        }
        await StartScanAsync();
    }

    private async Task StartScanAsync()
    {
        if (_isScanning) return;
        if (_activeAdapter is null)
            await RefreshNetworkContextAsync();
        if (_activeAdapter is null)
            return;

        _isScanning = true;
        _scanCts = new CancellationTokenSource();
        ScanNowBtn.Content = "■  Stop Scan";
        ScanProgressBar.Value = 0;

        try
        {
            var progress = new Progress<ScanProgress>(p =>
            {
                ScanProgressBar.Value = p.Percent;
                ScanStatusText.Text = $"{p.Stage} ({p.FoundDevices} found)";
            });

            var scanned = await _discoveryService.ScanNetworkAsync(
                _activeAdapter,
                _state.Settings.ProbeCommonPortsDuringScan,
                progress,
                _scanCts.Token);

            var (_, _, newAlerts) = _securityService.ReconcileScan(_state, scanned, _activeAdapter);
            _persistence.Save(_state);
            RefreshAllLists();

            ScanStatusText.Text = $"Last scan: {DateTime.Now:HH:mm:ss} • {scanned.Count} online";
            ScanProgressBar.Value = 100;

            if (_state.Settings.NotifyOnNewDevice && newAlerts.Count > 0)
            {
                var first = newAlerts[0];
                ShowTrayBalloon("NetScope Security Alert", first.Title, System.Windows.Forms.ToolTipIcon.Warning);
            }
        }
        catch (OperationCanceledException)
        {
            ScanStatusText.Text = "Scan cancelled";
        }
        catch (Exception ex)
        {
            ScanStatusText.Text = $"Scan error: {ex.Message}";
        }
        finally
        {
            _isScanning = false;
            ScanNowBtn.Content = "⟳  Scan Network";
        }
    }

    private void RefreshAllLists()
    {
        ApplyDeviceFilter();
        AlertsListView.ItemsSource = null;
        AlertsListView.ItemsSource = _state.Alerts;
        TimelineListView.ItemsSource = null;
        TimelineListView.ItemsSource = _state.Events;

        var onlineCount = _state.Devices.Count(d => d.IsOnline);
        KpiOnline.Text = onlineCount.ToString();
        KpiTotal.Text = $"{_state.Devices.Count} total known";
        KpiAlerts.Text = _state.Alerts.Count.ToString();

        if (_state.LastSpeedTest is not null)
        {
            KpiSpeed.Text = $"{_state.LastSpeedTest.DownloadMbps:F1} Mbps";
            KpiSpeedSub.Text = $"↑ {_state.LastSpeedTest.UploadMbps:F1} Mbps • {_state.LastSpeedTest.PingMs} ms";
        }
    }

    private void DeviceFilter_Changed(object sender, EventArgs e) => ApplyDeviceFilter();

    private void ApplyDeviceFilter()
    {
        if (DevicesListView is null || DeviceSearchBox is null || DeviceFilterCombo is null)
            return;

        var query = DeviceSearchBox.Text.Trim().ToLowerInvariant();
        var mode = DeviceFilterCombo.SelectedIndex;

        var filtered = _state.Devices.Where(d =>
        {
            if (mode == 1 && !d.IsOnline) return false;
            if (mode == 2 && d.IsOnline) return false;
            if (mode == 3 && d.IsTrusted) return false;

            if (string.IsNullOrEmpty(query)) return true;

            return d.DisplayName.ToLowerInvariant().Contains(query) ||
                   d.IpAddress.ToLowerInvariant().Contains(query) ||
                   d.MacAddress.ToLowerInvariant().Contains(query) ||
                   d.Vendor.ToLowerInvariant().Contains(query);
        }).ToList();

        DevicesListView.ItemsSource = filtered;
    }

    private void DevicesListView_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DevicesListView.SelectedItem is not NetworkDevice dev)
            return;

        _selectedDevice = dev;
        InspHeader.Text = $"{dev.DisplayName} ({dev.IpAddress})";
        InspCustomName.Text = dev.CustomName;
        InspDeviceType.SelectedItem = dev.DeviceType;
        InspTrusted.IsChecked = dev.IsTrusted;
        InspNotes.Text = dev.Notes;

        var portsText = dev.OpenPorts.Count > 0
            ? string.Join(", ", dev.OpenPorts.Select(p => $"{p.Port}/{p.ServiceName}"))
            : "None scanned yet";

        var svcsText = dev.DiscoveredServices.Count > 0
            ? string.Join("\n", dev.DiscoveredServices.Take(3))
            : "None";

        InspMetaText.Text =
            $"MAC: {dev.MacAddress}\n" +
            $"Vendor: {dev.Vendor}\n" +
            $"Randomized MAC: {(dev.IsRandomizedMac ? "Yes" : "No")}\n" +
            $"First Seen: {dev.FirstSeen.ToLocalTime():g}\n" +
            $"Last Seen: {dev.LastSeen.ToLocalTime():g}\n" +
            $"Open Ports: {portsText}\n" +
            $"SSDP/mDNS:\n{svcsText}";
    }

    private void SaveDeviceMeta_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedDevice is null) return;
        _selectedDevice.CustomName = InspCustomName.Text.Trim();
        if (InspDeviceType.SelectedItem is DeviceType dt)
            _selectedDevice.DeviceType = dt;
        _selectedDevice.IsTrusted = InspTrusted.IsChecked == true;
        _selectedDevice.Notes = InspNotes.Text.Trim();

        _persistence.Save(_state);
        RefreshAllLists();
    }

    private void QuickPingDevice_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedDevice is null) return;
        PingTargetBox.Text = _selectedDevice.IpAddress;
        Nav_Click(NavToolsBtn, new RoutedEventArgs());
        PageTools.SelectedIndex = 0;
        RunPing_Click(sender, e);
    }

    private void QuickScanDevice_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedDevice is null) return;
        PortTargetBox.Text = _selectedDevice.IpAddress;
        Nav_Click(NavToolsBtn, new RoutedEventArgs());
        PageTools.SelectedIndex = 1;
        RunTopPortScan_Click(sender, e);
    }

    private async void QuickWolDevice_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedDevice is null) return;
        try
        {
            await _toolsService.SendWakeOnLanAsync(_selectedDevice.MacAddress);
            System.Windows.MessageBox.Show($"Wake-on-LAN magic packet sent to {_selectedDevice.MacAddress}.", "NetScope", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(ex.Message, "Wake-on-LAN Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void QuickHttpDevice_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedDevice is null) return;
        Process.Start(new ProcessStartInfo($"http://{_selectedDevice.IpAddress}") { UseShellExecute = true });
    }

    private void ExportCsv_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "CSV Files (*.csv)|*.csv",
            FileName = $"NetScope_Devices_{DateTime.Now:yyyyMMdd_HHmm}.csv"
        };
        if (dlg.ShowDialog() == true)
        {
            File.WriteAllText(dlg.FileName, StatePersistenceService.ExportDevicesToCsv(_state.Devices));
        }
    }

    private void ClearAlerts_Click(object sender, RoutedEventArgs e)
    {
        _state.Alerts.Clear();
        _persistence.Save(_state);
        RefreshAllLists();
    }

    private async void RunPing_Click(object sender, RoutedEventArgs e)
    {
        var target = PingTargetBox.Text.Trim();
        if (string.IsNullOrEmpty(target)) return;

        PingStartBtn.IsEnabled = false;
        PingOutputList.Items.Clear();
        var rtts = new List<long>();

        for (var i = 1; i <= 10; i++)
        {
            var sample = await _toolsService.PingOnceAsync(target, i);
            if (sample.Success)
            {
                rtts.Add(sample.RoundtripMs);
                PingOutputList.Items.Add($"Reply #{sample.Sequence} from {target}: time={sample.RoundtripMs}ms TTL={sample.Ttl}");
            }
            else
            {
                PingOutputList.Items.Add($"Request #{sample.Sequence} failed: {sample.Status}");
            }
            await Task.Delay(350);
        }

        var loss = (10 - rtts.Count) * 10;
        PingSummaryText.Text = rtts.Count > 0
            ? $"Min {rtts.Min()}ms | Avg {rtts.Average():F1}ms | Max {rtts.Max()}ms | Loss {loss}%"
            : "100% packet loss";
        PingStartBtn.IsEnabled = true;
    }

    private async void RunPortScan_Click(object sender, RoutedEventArgs e)
    {
        var target = PortTargetBox.Text.Trim();
        if (!int.TryParse(PortStartBox.Text, out var start) || !int.TryParse(PortEndBox.Text, out var end))
            return;

        PortScanBtn.IsEnabled = false;
        PortResultsList.ItemsSource = null;
        var prog = new Progress<(int Done, int Total)>(p => PortScanStatus.Text = $"Scanning {p.Done}/{p.Total}...");
        var res = await _toolsService.ScanPortsAsync(target, start, end, prog);
        PortResultsList.ItemsSource = res;
        PortScanStatus.Text = $"Done: {res.Count} open port(s)";
        PortScanBtn.IsEnabled = true;
    }

    private async void RunTopPortScan_Click(object sender, RoutedEventArgs e)
    {
        var target = PortTargetBox.Text.Trim();
        PortScanBtn.IsEnabled = false;
        PortResultsList.ItemsSource = null;
        var prog = new Progress<(int Done, int Total)>(p => PortScanStatus.Text = $"Scanning top ports ({p.Done}/{p.Total})...");
        var res = await NetworkToolsService.ScanPortsInternalAsync(target, NetworkToolsService.TopCommonPorts, 300, prog);
        PortResultsList.ItemsSource = res;
        PortScanStatus.Text = $"Done: {res.Count} open port(s)";
        PortScanBtn.IsEnabled = true;
    }

    private async void RunTraceroute_Click(object sender, RoutedEventArgs e)
    {
        var target = TraceTargetBox.Text.Trim();
        if (string.IsNullOrEmpty(target)) return;

        TraceBtn.IsEnabled = false;
        var hops = new System.Collections.ObjectModel.ObservableCollection<TracerouteHop>();
        TraceResultsList.ItemsSource = hops;

        await foreach (var hop in _toolsService.TracerouteAsync(target))
            hops.Add(hop);

        TraceBtn.IsEnabled = true;
    }

    private async void RunDnsLookup_Click(object sender, RoutedEventArgs e)
    {
        var query = DnsQueryBox.Text.Trim();
        var type = (DnsTypeCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "A";
        var dnsServer = string.IsNullOrWhiteSpace(_state.Settings.CustomDnsServer) ? "1.1.1.1" : _state.Settings.CustomDnsServer;

        try
        {
            DnsResultsList.ItemsSource = await _toolsService.DnsLookupAsync(query, type, dnsServer);
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(ex.Message, "DNS Lookup Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void RunWol_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await _toolsService.SendWakeOnLanAsync(WolMacBox.Text.Trim(), WolBroadcastBox.Text.Trim());
            WolStatusText.Text = $"Magic packet sent at {DateTime.Now:HH:mm:ss}";
        }
        catch (Exception ex)
        {
            WolStatusText.Text = $"Error: {ex.Message}";
        }
    }

    private async void RunSpeedTest_Click(object sender, RoutedEventArgs e)
    {
        SpeedTestBtn.IsEnabled = false;
        SpeedProgressBar.Value = 0;

        try
        {
            var prog = new Progress<SpeedTestProgress>(p =>
            {
                SpeedStageText.Text = p.CurrentMbps > 0 ? $"{p.Stage} ({p.CurrentMbps:F1} Mbps)" : p.Stage;
                SpeedProgressBar.Value = p.ProgressPercent;
            });

            var result = await _toolsService.RunSpeedTestAsync(prog);
            SpeedDlText.Text = $"{result.DownloadMbps:F1} Mbps";
            SpeedUlText.Text = $"{result.UploadMbps:F1} Mbps";
            SpeedPingText.Text = $"{result.PingMs:F1} ms";
            SpeedJitterText.Text = $"{result.JitterMs:F1} ms";

            _state.LastSpeedTest = result;
            _persistence.Save(_state);
            RefreshAllLists();
        }
        catch (Exception ex)
        {
            SpeedStageText.Text = $"Speed test failed: {ex.Message}";
        }
        finally
        {
            SpeedTestBtn.IsEnabled = true;
        }
    }

    private void LoadSettingsIntoUi()
    {
        SetAutoScan.IsChecked = _state.Settings.AutoScanEnabled;
        SetIntervalBox.Text = _state.Settings.AutoScanIntervalMinutes.ToString();
        SetNotifyNew.IsChecked = _state.Settings.NotifyOnNewDevice;
        SetNotifyOutage.IsChecked = _state.Settings.NotifyOnOutage;
        SetMinimizeTray.IsChecked = _state.Settings.MinimizeToTray;
        SetProbePorts.IsChecked = _state.Settings.ProbeCommonPortsDuringScan;
        SetDnsBox.Text = _state.Settings.CustomDnsServer;
    }

    private void SaveSettings_Click(object sender, RoutedEventArgs e)
    {
        _state.Settings.AutoScanEnabled = SetAutoScan.IsChecked == true;
        if (int.TryParse(SetIntervalBox.Text, out var mins))
            _state.Settings.AutoScanIntervalMinutes = Math.Clamp(mins, 1, 120);
        _state.Settings.NotifyOnNewDevice = SetNotifyNew.IsChecked == true;
        _state.Settings.NotifyOnOutage = SetNotifyOutage.IsChecked == true;
        _state.Settings.MinimizeToTray = SetMinimizeTray.IsChecked == true;
        _state.Settings.ProbeCommonPortsDuringScan = SetProbePorts.IsChecked == true;
        _state.Settings.CustomDnsServer = string.IsNullOrWhiteSpace(SetDnsBox.Text) ? "1.1.1.1" : SetDnsBox.Text.Trim();

        _persistence.Save(_state);
        ConfigureAutoScanTimer();
        System.Windows.MessageBox.Show("Settings saved.", "NetScope", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void ConfigureAutoScanTimer()
    {
        _autoScanTimer.Stop();
        if (_state.Settings.AutoScanEnabled)
        {
            _autoScanTimer.Interval = TimeSpan.FromMinutes(Math.Max(1, _state.Settings.AutoScanIntervalMinutes));
            _autoScanTimer.Start();
        }
    }

    private void ShowTrayBalloon(string title, string message, System.Windows.Forms.ToolTipIcon icon)
    {
        _trayIcon?.ShowBalloonTip(4000, title, message, icon);
    }
}
