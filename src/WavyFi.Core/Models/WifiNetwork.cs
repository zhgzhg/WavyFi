namespace WavyFi.Models;

public class WifiNetwork
{
    public string Ssid { get; init; } = "";
    public string Bssid { get; init; } = "";
    /// <summary>The WLAN adapter this reading came from — one row exists
    /// per (adapter, BSSID) when scanning with several adapters.</summary>
    public Guid AdapterGuid { get; init; }
    public int AdapterIndex { get; init; }
    public string AdapterName { get; init; } = "";
    /// <summary>AP manufacturer resolved from the BSSID's OUI.</summary>
    public string Vendor { get; init; } = "";
    public int Rssi { get; init; }
    public int SignalPercent { get; init; }
    public int Channel { get; init; }
    public int ChannelWidthMhz { get; init; } = 20;
    /// <summary>Center of the full bonded span; equals Channel at 20 MHz.</summary>
    public int CenterChannel { get; init; }
    public int FrequencyMhz { get; init; }
    public string Band { get; init; } = "";
    /// <summary>802.11 generations the AP supports, e.g. "b/g/n/ax".</summary>
    public string Standards { get; init; } = "";
    public string Security { get; init; } = "";
    public string Cipher { get; init; } = "";
    public string WpsVersion { get; init; } = "-";
    /// <summary>How the AP describes itself in its WPS data — free text from
    /// its firmware, sent in probe responses only. All four are "" when WPS
    /// is off or this scan caught just the beacon.</summary>
    public string WpsManufacturer { get; init; } = "";
    /// <summary>Model name with the model number in parentheses.</summary>
    public string WpsModel { get; init; } = "";
    public string WpsDeviceName { get; init; } = "";
    public string WpsSerialNumber { get; init; } = "";

    // WPS setup status, as text for the grid; all "" when WPS is off.
    /// <summary>"configured" or "not configured" (still out-of-box).</summary>
    public string WpsState { get; init; } = "";
    /// <summary>"yes" when the AP has locked its PIN, otherwise "no".</summary>
    public string WpsLocked { get; init; } = "";
    /// <summary>"no", or how a device is being added right now:
    /// "push button", "PIN", "NFC" or just "yes".</summary>
    public string WpsSetup { get; init; } = "";
    /// <summary>Setup methods the AP offers, e.g. "PIN (label, display)".
    /// Like the next two it comes with probe responses only, so it can be
    /// "" on a reading that caught just the beacon.</summary>
    public string WpsMethods { get; init; } = "";
    public string WpsDeviceType { get; init; } = "";
    /// <summary>Bands the device says it serves, e.g. "2.4 + 5 GHz".</summary>
    public string WpsBands { get; init; } = "";
    /// <summary>The device's WPS UUID, shared by all its radios; "" when
    /// WPS is off or the reading did not carry it.</summary>
    public string WpsUuid { get; init; } = "";

    // What else the AP reports about itself; null / "" when it does not say.
    /// <summary>Connected clients.</summary>
    public int? Stations { get; init; }
    /// <summary>Share of time the AP senses its channel busy.</summary>
    public int? ChannelBusyPercent { get; init; }
    /// <summary>"on" / "off": slowed down to coexist with 802.11b devices.</summary>
    public string LegacyProtection { get; init; } = "";
    /// <summary>Protected management frames: "required", "optional", "off".</summary>
    public string Pmf { get; init; } = "";
    public string Country { get; init; } = "";
    /// <summary>WiFi chip maker inferred from the beacon.</summary>
    public string Chipset { get; init; } = "";
    /// <summary>Supported roaming amendments, e.g. "k/v".</summary>
    public string RoamingAids { get; init; } = "";
    public int? TxPowerDbm { get; init; }
    /// <summary>Time since the radio started, from the beacon's timestamp.</summary>
    public long? UptimeSeconds { get; init; }
    /// <summary>Beacon spacing in time units (1 TU = 1.024 ms).</summary>
    public int? BeaconIntervalTu { get; init; }
    /// <summary>Beacon-only, so null on a reading that caught just the
    /// probe response.</summary>
    public int? DtimPeriod { get; init; }
    /// <summary>WiFi 6 BSS color 1-63, or 0 when coloring is switched off.</summary>
    public int? BssColor { get; init; }

    public string RatesCsv { get; init; } = "";
    /// <summary>Theoretical top PHY rate computed from the advertised MCS
    /// map, spatial streams and operating width.</summary>
    public double MaxRateMbps { get; init; }
    public bool IsConnected { get; init; }

    public string DisplayName => string.IsNullOrEmpty(Ssid) ? Localization.Loc.T("net.hidden") : Ssid;
}
