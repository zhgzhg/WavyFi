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
    public string RatesCsv { get; init; } = "";
    /// <summary>Theoretical top PHY rate computed from the advertised MCS
    /// map, spatial streams and operating width.</summary>
    public double MaxRateMbps { get; init; }
    public bool IsConnected { get; init; }

    public string DisplayName => string.IsNullOrEmpty(Ssid) ? "(hidden)" : Ssid;
}
