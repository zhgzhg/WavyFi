using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace WavyFi.Models;

/// <summary>
/// A network tracked across scans. Entries persist when they drop out of a
/// scan (marked stale and faded) instead of disappearing immediately.
/// </summary>
public class NetworkEntry : INotifyPropertyChanged
{
    private string _ssid = "";
    private string _vendor = "";
    private int _rssi;
    private int _signalPercent;
    private int _channel;
    private int _channelWidthMhz = 20;
    private int _centerChannel;
    private int _frequencyMhz;
    private string _band = "";
    private string _standards = "";
    private string _security = "";
    private string _cipher = "";
    private string _wpsVersion = "-";
    private string _wpsManufacturer = "";
    private string _wpsModel = "";
    private string _wpsDeviceName = "";
    private string _wpsSerialNumber = "";
    private string _wpsState = "";
    private string _wpsLocked = "";
    private string _wpsSetup = "";
    private string _wpsMethods = "";
    private string _wpsDeviceType = "";
    private string _wpsBands = "";
    private string _wpsUuid = "";
    private int? _stations;
    private int? _channelBusyPercent;
    private string _legacyProtection = "";
    private string _pmf = "";
    private string _country = "";
    private string _chipset = "";
    private string _roamingAids = "";
    private int? _txPowerDbm;
    private long? _uptimeSeconds;
    private int? _beaconIntervalTu;
    private int? _dtimPeriod;
    private int? _bssColor;
    private bool _isSiblingOfSelection;
    private string _ratesCsv = "";
    private double _maxRateMbps;
    private bool _isConnected;
    private bool _isStale;
    private int _lastSeenSeconds;

    public NetworkEntry(WifiNetwork n, DateTime now)
    {
        Bssid = n.Bssid;
        AdapterGuid = n.AdapterGuid;
        AdapterIndex = n.AdapterIndex;
        AdapterName = n.AdapterName;
        UpdateFrom(n, now);
    }

    public string Bssid { get; }
    public Guid AdapterGuid { get; }
    public int AdapterIndex { get; }
    public string AdapterName { get; }

    /// <summary>Identity across scans: one entry per (adapter, BSSID).</summary>
    public string Key => $"{Bssid}|{AdapterGuid}";

    public string AdapterText => $"[{AdapterIndex}] {AdapterName}";

    public DateTime LastSeen { get; private set; }

    /// <summary>RSSI samples from each scan the network appeared in (last 10 min).</summary>
    public List<(DateTime Time, int Rssi)> History { get; } = new();

    public string Ssid
    {
        get => _ssid;
        private set { if (Set(ref _ssid, value)) OnPropertyChanged(nameof(DisplayName)); }
    }

    /// <summary>The network name, or the "(hidden)" stand-in in the
    /// interface language.</summary>
    public string DisplayName => string.IsNullOrEmpty(Ssid) ? Localization.Loc.T("net.hidden") : Ssid;
    public string Vendor { get => _vendor; private set => Set(ref _vendor, value); }
    public int Rssi { get => _rssi; private set => Set(ref _rssi, value); }
    public int SignalPercent { get => _signalPercent; private set => Set(ref _signalPercent, value); }
    public int Channel { get => _channel; private set => Set(ref _channel, value); }
    public int ChannelWidthMhz { get => _channelWidthMhz; private set => Set(ref _channelWidthMhz, value); }
    public int CenterChannel { get => _centerChannel; private set => Set(ref _centerChannel, value); }
    public int FrequencyMhz { get => _frequencyMhz; private set => Set(ref _frequencyMhz, value); }
    public string Band
    {
        get => _band;
        private set
        {
            if (Set(ref _band, value))
            {
                OnPropertyChanged(nameof(BandText));
                OnPropertyChanged(nameof(Generation)); // WiFi 6E depends on band
            }
        }
    }

    /// <summary>Band without the unit — the column header carries "GHz".</summary>
    public string BandText => Band.Replace(" GHz", "");
    public string Standards
    {
        get => _standards;
        private set { if (Set(ref _standards, value)) OnPropertyChanged(nameof(Generation)); }
    }

    /// <summary>WiFi Alliance generation name for the newest supported
    /// standard. WiFi 1-3 were never officially certified names but are the
    /// common retro-names for b/a/g. ax on 6 GHz is marketed as WiFi 6E.</summary>
    public string Generation
    {
        get
        {
            var s = Standards.Split('/');
            return s.Contains("be") ? "WiFi 7"
                : s.Contains("ax") ? (Band == "6 GHz" ? "WiFi 6E" : "WiFi 6")
                : s.Contains("ac") ? "WiFi 5"
                : s.Contains("n") ? "WiFi 4"
                : s.Contains("g") ? "WiFi 3"
                : s.Contains("a") ? "WiFi 2"
                : s.Contains("b") ? "WiFi 1"
                : "";
        }
    }
    public string Security { get => _security; private set => Set(ref _security, value); }
    public string Cipher { get => _cipher; private set => Set(ref _cipher, value); }
    public string WpsVersion { get => _wpsVersion; private set => Set(ref _wpsVersion, value); }

    /// <summary>The AP's self-description from its WPS data. Remembered once
    /// seen: it arrives only when a scan catches the probe response, which
    /// weak APs deliver now and then.</summary>
    public string WpsManufacturer { get => _wpsManufacturer; private set => Set(ref _wpsManufacturer, value); }
    public string WpsModel { get => _wpsModel; private set => Set(ref _wpsModel, value); }
    public string WpsDeviceName { get => _wpsDeviceName; private set => Set(ref _wpsDeviceName, value); }
    public string WpsSerialNumber { get => _wpsSerialNumber; private set => Set(ref _wpsSerialNumber, value); }

    // WPS setup status as of the latest scan ("" when WPS is off).
    public string WpsState { get => _wpsState; private set => Set(ref _wpsState, value); }
    public string WpsLocked { get => _wpsLocked; private set => Set(ref _wpsLocked, value); }
    public string WpsSetup { get => _wpsSetup; private set => Set(ref _wpsSetup, value); }

    // Remembered once seen, each on its own: these are facts about the
    // device that only some readings carry (see WifiNetwork).
    public string WpsMethods { get => _wpsMethods; private set => Set(ref _wpsMethods, value); }
    public string WpsDeviceType { get => _wpsDeviceType; private set => Set(ref _wpsDeviceType, value); }
    public string WpsBands { get => _wpsBands; private set => Set(ref _wpsBands, value); }
    public string WpsUuid { get => _wpsUuid; private set => Set(ref _wpsUuid, value); }

    public int? Stations { get => _stations; private set => Set(ref _stations, value); }
    public int? ChannelBusyPercent { get => _channelBusyPercent; private set => Set(ref _channelBusyPercent, value); }
    public string LegacyProtection { get => _legacyProtection; private set => Set(ref _legacyProtection, value); }
    public string Pmf { get => _pmf; private set => Set(ref _pmf, value); }
    public string Country { get => _country; private set => Set(ref _country, value); }
    public string Chipset { get => _chipset; private set => Set(ref _chipset, value); }
    public string RoamingAids { get => _roamingAids; private set => Set(ref _roamingAids, value); }
    public int? TxPowerDbm { get => _txPowerDbm; private set => Set(ref _txPowerDbm, value); }

    public long? UptimeSeconds
    {
        get => _uptimeSeconds;
        private set { if (Set(ref _uptimeSeconds, value)) OnPropertyChanged(nameof(UptimeText)); }
    }

    /// <summary>Uptime in compact units for display ("8.2d"); sort by
    /// <see cref="UptimeSeconds"/>.</summary>
    public string UptimeText => UptimeSeconds is long s ? AgeFormat.Uptime(s) : "";

    public int? BeaconIntervalTu { get => _beaconIntervalTu; private set => Set(ref _beaconIntervalTu, value); }

    /// <summary>Remembered once seen: only beacons carry it.</summary>
    public int? DtimPeriod { get => _dtimPeriod; private set => Set(ref _dtimPeriod, value); }

    public int? BssColor
    {
        get => _bssColor;
        private set { if (Set(ref _bssColor, value)) OnPropertyChanged(nameof(BssColorText)); }
    }

    /// <summary>The color number, or "off" when the AP has coloring disabled.</summary>
    public string BssColorText => BssColor switch
    {
        null => "",
        0 => "off",
        var color => color.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
    };

    /// <summary>View state, set by the front-end: this entry is another
    /// radio of a device the user has selected (see ApSiblings).</summary>
    public bool IsSiblingOfSelection
    {
        get => _isSiblingOfSelection;
        set => Set(ref _isSiblingOfSelection, value);
    }

    public string RatesCsv { get => _ratesCsv; private set => Set(ref _ratesCsv, value); }
    public double MaxRateMbps { get => _maxRateMbps; private set => Set(ref _maxRateMbps, value); }
    public bool IsConnected { get => _isConnected; private set => Set(ref _isConnected, value); }
    public bool IsStale { get => _isStale; private set => Set(ref _isStale, value); }

    public int LastSeenSeconds { get => _lastSeenSeconds; private set => Set(ref _lastSeenSeconds, value); }

    public void UpdateFrom(WifiNetwork n, DateTime now)
    {
        Ssid = n.Ssid;
        Vendor = n.Vendor;
        Rssi = n.Rssi;
        SignalPercent = n.SignalPercent;
        Channel = n.Channel;
        ChannelWidthMhz = n.ChannelWidthMhz;
        CenterChannel = n.CenterChannel;
        FrequencyMhz = n.FrequencyMhz;
        Band = n.Band;
        Standards = n.Standards;
        Security = n.Security;
        Cipher = n.Cipher;
        WpsVersion = n.WpsVersion;
        // Replaced as a set, and only by a reading that carries a description:
        // a beacon-only scan must not blank what an earlier one learned.
        if (n.WpsManufacturer.Length + n.WpsModel.Length +
            n.WpsDeviceName.Length + n.WpsSerialNumber.Length > 0)
        {
            WpsManufacturer = n.WpsManufacturer;
            WpsModel = n.WpsModel;
            WpsDeviceName = n.WpsDeviceName;
            WpsSerialNumber = n.WpsSerialNumber;
        }
        WpsState = n.WpsState;
        WpsLocked = n.WpsLocked;
        WpsSetup = n.WpsSetup;
        if (n.WpsMethods.Length > 0) WpsMethods = n.WpsMethods;
        if (n.WpsDeviceType.Length > 0) WpsDeviceType = n.WpsDeviceType;
        if (n.WpsBands.Length > 0) WpsBands = n.WpsBands;
        if (n.WpsUuid.Length > 0) WpsUuid = n.WpsUuid;
        Stations = n.Stations;
        ChannelBusyPercent = n.ChannelBusyPercent;
        LegacyProtection = n.LegacyProtection;
        Pmf = n.Pmf;
        Country = n.Country;
        Chipset = n.Chipset;
        RoamingAids = n.RoamingAids;
        TxPowerDbm = n.TxPowerDbm;
        UptimeSeconds = n.UptimeSeconds;
        BeaconIntervalTu = n.BeaconIntervalTu;
        if (n.DtimPeriod is not null) DtimPeriod = n.DtimPeriod;
        BssColor = n.BssColor;
        RatesCsv = n.RatesCsv;
        MaxRateMbps = n.MaxRateMbps;
        IsConnected = n.IsConnected;
        LastSeen = now;
        IsStale = false;
        LastSeenSeconds = 0;

        History.Add((now, n.Rssi));
        while (History.Count > 0 && now - History[0].Time > TimeSpan.FromMinutes(10))
            History.RemoveAt(0);
    }

    /// <summary>Refresh age display; entries not seen recently become stale.</summary>
    public void Tick(DateTime now, TimeSpan staleAfter)
    {
        var age = now - LastSeen;
        LastSeenSeconds = (int)age.TotalSeconds;
        IsStale = age >= staleAfter;
        if (IsStale) IsConnected = false;
    }

    /// <summary>The interface language changed: every bound cell re-reads
    /// its value, so translated words and unit letters follow.</summary>
    public void NotifyLanguageChanged() => OnPropertyChanged(string.Empty);

    public event PropertyChangedEventHandler? PropertyChanged;

    private bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(name);
        return true;
    }

    private void OnPropertyChanged(string? name) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
