using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace WavyFi.Ui;

/// <summary>
/// Per-grid header dressing: a column-chooser context menu built from the
/// grid's own columns, plus a descriptive tooltip per header. Compact grids
/// get tighter header padding.
/// </summary>
public static class GridChrome
{
    private static readonly Dictionary<string, string> ColumnDescriptions = new()
    {
        ["(E)SSID"] = "Extended Service Set ID — the network name broadcast by the access point; \"(hidden)\" when suppressed.",
        ["Signal (%)"] = "Signal quality as a percentage derived from RSSI.",
        ["RSSI (dBm)"] = "Received signal strength — closer to 0 is stronger (-40 excellent, -85 weak).",
        ["Ch"] = "Channel — the number of the primary 20 MHz channel the AP beacons on.",
        ["Width (MHz)"] = "Total bonded channel width: 20/40/80/160, or up to 320 on WiFi 7 (802.11be).",
        ["Max rate (Mbps)"] = "Theoretical top PHY rate from the AP's advertised MCS map, spatial streams and operating width (0.8 µs GI). Real throughput is roughly half.",
        ["Freq (MHz)"] = "Center frequency of the primary channel.",
        ["Band (GHz)"] = "Frequency band: 2.4, 5 or 6 GHz.",
        ["802.11"] = "Supported 802.11 generations: b/g/a legacy, n = WiFi 4, ac = WiFi 5, ax = WiFi 6, be = WiFi 7.",
        ["Generation"] = "Friendly name of the newest supported standard: WiFi 4 = n, 5 = ac, 6 = ax (6E on the 6 GHz band), 7 = be. WiFi 1-3 are informal retro-names for b/a/g.",
        ["Security"] = "Authentication method (WPA2/WPA3 Personal or Enterprise, Open, WEP...).",
        ["Cipher"] = "Encryption cipher. AES-CCMP/GCMP are current; TKIP and WEP are legacy and weak.",
        ["WPS"] = "WiFi Protected Setup version advertised by the AP, or \"-\" when not supported.",
        ["Legacy rates (Mbps)"] = "802.11a/b/g compatibility rates from the beacon's Supported Rates elements — modern rates are expressed as MCS instead; see Max rate.",
        ["BSSID"] = "MAC address of this access point radio (one SSID can have several).",
        ["Vendor"] = "Manufacturer resolved from the MAC prefix (embedded IEEE OUI registry).",
        ["WPS manufacturer"] = "Manufacturer the access point reports about itself in its WPS data — sometimes the chipset maker rather than the brand. Empty when WPS is off or no scan has caught the AP's probe response yet.",
        ["WPS model"] = "Model name the access point reports in its WPS data, with its model number (often the hardware revision) in parentheses. Often the real product, sometimes a chipset default.",
        ["WPS device name"] = "Device name the access point reports in its WPS data.",
        ["WPS serial number"] = "Serial number the access point reports in its WPS data — usually a placeholder rather than the real one.",
        ["WPS state"] = "Whether WPS on the access point has been set up: \"not configured\" means it is still in its out-of-box state. Empty when WPS is off.",
        ["WPS locked"] = "\"yes\" when the access point has locked its WPS PIN — usually after repeated failed attempts — so PIN guessing gets nowhere for now. Empty when WPS is off.",
        ["WPS setup active"] = "Whether someone is adding a device through WPS right now, and how: push button, PIN or NFC. Empty when WPS is off.",
        ["WPS methods"] = "Setup methods the access point offers. A PIN method means it accepts a WPS PIN — the mode brute-force attacks go after, unless WPS is locked. Sent in probe responses only, so empty until a scan has caught one; remembered afterwards.",
        ["WPS device type"] = "What kind of device the access point says it is (WPS Primary Device Type). Remembered once seen.",
        ["WPS bands"] = "The bands the device says it serves — a dual-band router reports \"2.4 + 5 GHz\" on each radio. Remembered once seen.",
        ["WPS UUID"] = "The device's WPS identifier, normally the same on every radio of one device. Selecting a row tints the other radios of its device, recognised by this UUID or by matching MAC addresses. Remembered once seen.",
        ["PMF"] = "Protected Management Frames (802.11w): \"required\", \"optional\" or \"off\". Protects against forged disconnects; mandatory with WPA3. Empty for networks without WPA2/WPA3.",
        ["Chipset"] = "Maker of the access point's WiFi chip, inferred from maker-specific data in its beacons. Empty when the AP sends none.",
        ["Country"] = "Regulatory country code the access point announces — it decides the allowed channels and power. A wrong one hints at a misconfigured router.",
        ["Stations"] = "Number of clients connected to the access point, as it reports itself. Empty when it does not say.",
        ["Channel busy (%)"] = "Share of time the access point senses its channel occupied — a direct congestion reading. Empty when it does not report one (a flat 0 counts as not measured).",
        ["Legacy protection"] = "\"on\" when the access point has slowed down to coexist with old 802.11b devices nearby, which costs everyone on it throughput. 2.4 GHz only.",
        ["Roaming (802.11)"] = "Roaming aids the access point supports: k = neighbour reports, v = it can steer clients to a better AP, r = fast handover.",
        ["Tx power (dBm)"] = "Transmit power the access point claims. Few report it, and implausible values are left out.",
        ["Uptime"] = "How long this radio has been running, from the beacon's timestamp. Radios restarting together suggest a power cut or a firmware update; some APs also restart the counter when they change channel.",
        ["Beacon interval (TU)"] = "Time between beacons in time units (1 TU = 1.024 ms); 100 is the usual default.",
        ["DTIM"] = "Every how many beacons the access point delivers buffered broadcast traffic. Higher values save client battery but delay broadcasts. Remembered once seen.",
        ["BSS color"] = "WiFi 6 BSS color (1-63), which lets radios ignore overlapping networks of another color; \"off\" when the AP has it disabled.",
        ["Adapter"] = "The WLAN adapter that heard this reading, as [index] and name — one row per adapter when scanning with several.",
        ["Last seen (s)"] = "Seconds since last seen; faded rows are stale.",
        ["Name"] = "Device name advertised over WiFi Direct.",
        ["Paired"] = "Whether this device is paired with Windows.",
        ["Type"] = "Device category from the WPS Primary Device Type attribute.",
        ["MAC"] = "MAC address of the device's WiFi Direct interface.",
    };

    public static void Setup(DataGrid grid, bool compact)
    {
        var menu = BuildColumnChooserMenu(grid);
        var baseStyle = (Style)grid.FindResource(typeof(DataGridColumnHeader));
        foreach (var col in grid.Columns)
        {
            var style = new Style(typeof(DataGridColumnHeader), baseStyle);
            style.Setters.Add(new Setter(FrameworkElement.ContextMenuProperty, menu));
            if (compact)
                style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(6, 3, 6, 3)));
            if (col.Header is string header &&
                ColumnDescriptions.TryGetValue(header, out var description))
                style.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, description));
            col.HeaderStyle = style;
        }
    }

    private static ContextMenu BuildColumnChooserMenu(DataGrid grid)
    {
        var menu = new ContextMenu();
        // The networks grid has more columns than fit a screen one below the
        // other: flow the list into side-by-side columns.
        var panel = new FrameworkElementFactory(typeof(WrapPanel));
        panel.SetValue(WrapPanel.OrientationProperty, Orientation.Vertical);
        panel.SetValue(FrameworkElement.MaxHeightProperty, 400.0);
        menu.ItemsPanel = new ItemsPanelTemplate(panel);
        foreach (var column in grid.Columns)
        {
            var col = column;
            var item = new MenuItem
            {
                Header = col.Header?.ToString(),
                IsCheckable = true,
                IsChecked = col.Visibility == Visibility.Visible,
                StaysOpenOnClick = true,
            };
            item.Checked += (_, _) => col.Visibility = Visibility.Visible;
            item.Unchecked += (_, _) => col.Visibility = Visibility.Collapsed;
            menu.Items.Add(item);
        }
        return menu;
    }
}
