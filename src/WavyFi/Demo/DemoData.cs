using WavyFi.Models;
using WavyFi.WifiDirect;

namespace WavyFi.Demo;

/// <summary>
/// Synthetic scan feed behind the --demo flag: a fixed roster of made-up
/// networks and peers so screenshots expose no real environment. RSSI
/// jitters a little each sweep so the history graphs draw live-looking
/// traces, and entries occasionally miss a sweep so ages vary naturally.
/// </summary>
public sealed class DemoData
{
    public const string AdapterDisplay = "[0] Demo Wireless Adapter";

    private static readonly Guid AdapterGuid = new("00000000-0000-4000-8000-0000d3300001");
    private const string AdapterName = "Demo Wireless Adapter";

    private const string Rates24 = "1, 2, 5.5, 11, 6, 9, 12, 18, 24, 36, 48, 54";
    private const string Rates5 = "6, 9, 12, 18, 24, 36, 48, 54";

    private readonly Random _rng = new(20260724);
    private readonly DateTime _started = DateTime.Now;
    private DateTime _printerSeen;

    /// <summary>What a WPS-enabled AP says about itself (Model already
    /// carries the model number in parentheses) and about WPS setup on it.</summary>
    private sealed record WpsDevice(
        string Manufacturer = "", string Model = "", string Name = "", string Serial = "",
        string Uuid = "", string Methods = "", string Bands = "", string Type = "",
        string State = "configured", bool Locked = false);

    /// <summary>The smaller things a beacon reports. Null and "" stand for
    /// "the AP does not say", which is common for every one of them.</summary>
    private sealed record Air(
        string Chipset, double UptimeDays, string Pmf = "off", string Country = "DE",
        int? Stations = null, int? Busy = null, string Protection = "", string Roaming = "",
        int? TxPower = null, int Dtim = 1, int? BssColor = null);

    private sealed record Ap(
        string Ssid, string Bssid, string Vendor, int BaseRssi,
        string Band, int Channel, int WidthMhz, int CenterChannel,
        string Standards, string Security, string Cipher, string Wps,
        double MaxRateMbps, bool Connected, Air Air, WpsDevice? Device = null);

    private const string FritzUuid = "9f2c7a10-5b3e-4d18-a6c4-3ca62f8e04d0";
    private const string PinAndButton = "PIN (label, display), push button";

    // Channel math must stay self-consistent (band, primary, width, center)
    // or the channel graphs draw nonsense lobes. The WPS descriptions cover
    // what real ones look like: a true model, placeholder numbers, a chipset
    // default — and Skynet_2G has WPS on but none (only its beacon is heard).
    // Both FRITZ!Box radios announce one WPS UUID, so selecting either row
    // tints the other.
    private static readonly Ap[] Roster =
    {
        new("Sunflower_Home", "A4:2B:B0:5C:11:38", "TP-Link", -46,
            "5 GHz", 36, 80, 42, "a/n/ac/ax", "WPA2/WPA3-Personal", "AES-CCMP/GCMP-256", "-", 1201.0, Connected: true,
            new Air("Qualcomm Atheros", 12.4, Pmf: "optional", Stations: 7, Busy: 12, Roaming: "k/v", BssColor: 23)),
        new("Sunflower_Home", "A4:2B:B0:5C:11:37", "TP-Link", -43,
            "2.4 GHz", 6, 20, 6, "b/g/n/ax", "WPA2/WPA3-Personal", "AES-CCMP/GCMP-256", "2.0", 286.8, Connected: false,
            new Air("Qualcomm Atheros", 12.4, Pmf: "optional", Stations: 4, Busy: 31, Protection: "off", Roaming: "k/v", BssColor: 41),
            new WpsDevice("TP-Link", "Archer AX55 (1.0)", "Archer AX55", "1.0",
                Uuid: "5d1f80c2-77a4-4e0b-9c31-a42bb05c1137", Methods: PinAndButton, Type: "Access point")),
        new("Sunflower_Guest", "A6:2B:B0:5C:11:39", "TP-Link", -47,
            "5 GHz", 36, 80, 42, "a/n/ac/ax", "WPA3-Personal", "AES-GCMP-256", "-", 1201.0, Connected: false,
            new Air("Qualcomm Atheros", 12.4, Pmf: "required", Stations: 1, Busy: 12, Roaming: "k/v", BssColor: 23)),
        new("FRITZ!Box 7590 KL", "3C:A6:2F:8E:04:D1", "AVM", -61,
            "2.4 GHz", 1, 20, 1, "b/g/n", "WPA2-Personal", "AES-CCMP", "2.0", 144.4, Connected: false,
            new Air("Qualcomm Atheros", 41.7, Pmf: "optional", Stations: 3, Busy: 44, Protection: "off", Roaming: "k/v"),
            new WpsDevice("AVM", "FRITZ!Box 7590 (0000)", "FRITZ!Box 7590", "0000",
                Uuid: FritzUuid, Methods: "push button", Bands: "2.4 + 5 GHz", Type: "Access point")),
        new("FRITZ!Box 7590 KL", "3C:A6:2F:8E:04:D2", "AVM", -64,
            "5 GHz", 52, 80, 58, "a/n/ac", "WPA2-Personal", "AES-CCMP", "2.0", 866.7, Connected: false,
            new Air("Qualcomm Atheros", 41.7, Pmf: "optional", Stations: 5, Busy: 9, Roaming: "k/v"),
            new WpsDevice("AVM", "FRITZ!Box 7590 (0000)", "FRITZ!Box 7590", "0000",
                Uuid: FritzUuid, Methods: "push button", Bands: "2.4 + 5 GHz", Type: "Access point")),
        new("WLAN-482913", "44:CE:7D:AA:29:60", "Sagemcom", -72,
            "2.4 GHz", 11, 20, 11, "b/g/n/ax", "WPA2-Personal", "AES-CCMP", "2.0", 286.8, Connected: false,
            new Air("Broadcom", 3.1, Stations: 2, Busy: 38, Protection: "on", BssColor: 0),
            new WpsDevice("Broadcom", "Broadcom (123456)", "BroadcomAP", "1234",
                Uuid: "0a1b2c3d-4e5f-4a6b-8c7d-44ce7daa2960", Methods: PinAndButton, Type: "Router", Locked: true)),
        new("Office-Loft 5G", "78:8A:20:17:C3:44", "Ubiquiti", -58,
            "5 GHz", 149, 80, 155, "a/n/ac/ax", "WPA2-Enterprise", "AES-CCMP", "-", 1201.0, Connected: false,
            new Air("MediaTek", 96.5, Pmf: "optional", Stations: 14, Busy: 22, Roaming: "k/v/r", TxPower: 20, Dtim: 3, BssColor: 7)),
        new("CoffeeCorner Free WiFi", "88:15:44:2B:9A:07", "Cisco Meraki", -74,
            "2.4 GHz", 6, 20, 6, "b/g/n", "Open", "-", "-", 144.4, Connected: false,
            new Air("Qualcomm Atheros", 203.0, Pmf: "", Country: "US", Stations: 11, Busy: 57,
                Protection: "on (802.11b device present)", Roaming: "k/v", TxPower: 17)),
        new("", "9C:3D:CF:66:F0:2B", "Netgear", -67,
            "5 GHz", 44, 40, 46, "a/n/ac", "WPA2-Personal", "AES-CCMP", "-", 400.0, Connected: false,
            new Air("Broadcom", 0.9)),
        new("MeshPro-6G", "04:D9:F5:3B:72:E8", "ASUSTek Computer", -55,
            "6 GHz", 37, 160, 47, "ax/be", "WPA3-Personal", "AES-GCMP-256", "-", 2882.0, Connected: false,
            new Air("Broadcom", 5.6, Pmf: "required", Stations: 2, Busy: 3, Roaming: "k/v", BssColor: 52)),
        new("Milkyway", "48:8F:5A:D4:1E:90", "MikroTik", -70,
            "2.4 GHz", 11, 20, 11, "b/g/n", "WPA2-Personal", "AES-CCMP", "-", 144.4, Connected: false,
            new Air("Qualcomm Atheros", 412.0, Country: "", Protection: "off")),
        new("Skynet_2G", "A0:E4:CB:19:77:5C", "Zyxel", -79,
            "2.4 GHz", 3, 20, 3, "b/g/n", "WPA2-Personal", "AES-CCMP", "1.0", 72.2, Connected: false,
            new Air("Realtek", 0.26, Protection: "off"),
            new WpsDevice(State: "not configured")),
    };

    public IReadOnlyList<WifiNetwork> NextScan()
    {
        long sessionSeconds = (long)(DateTime.Now - _started).TotalSeconds;
        var result = new List<WifiNetwork>(Roster.Length);
        foreach (var ap in Roster)
        {
            // A missed sweep now and then makes the age column vary and
            // eventually fades a row, like a real environment.
            if (!ap.Connected && _rng.Next(100) < 12) continue;

            int rssi = ap.BaseRssi + _rng.Next(-2, 3);
            result.Add(new WifiNetwork
            {
                Ssid = ap.Ssid,
                Bssid = ap.Bssid,
                AdapterGuid = AdapterGuid,
                AdapterIndex = 0,
                AdapterName = AdapterName,
                Vendor = ap.Vendor,
                Rssi = rssi,
                SignalPercent = Math.Clamp((rssi + 100) * 2, 0, 100),
                Channel = ap.Channel,
                ChannelWidthMhz = ap.WidthMhz,
                CenterChannel = ap.CenterChannel,
                FrequencyMhz = Freq(ap.Band, ap.Channel),
                Band = ap.Band,
                Standards = ap.Standards,
                Security = ap.Security,
                Cipher = ap.Cipher,
                WpsVersion = ap.Wps,
                WpsManufacturer = ap.Device?.Manufacturer ?? "",
                WpsModel = ap.Device?.Model ?? "",
                WpsDeviceName = ap.Device?.Name ?? "",
                WpsSerialNumber = ap.Device?.Serial ?? "",
                WpsState = ap.Device?.State ?? "",
                WpsLocked = ap.Device is null ? "" : ap.Device.Locked ? "yes" : "no",
                WpsSetup = ap.Device is null ? "" : "no",
                WpsMethods = ap.Device?.Methods ?? "",
                WpsDeviceType = ap.Device?.Type ?? "",
                WpsBands = ap.Device?.Bands ?? "",
                WpsUuid = ap.Device?.Uuid ?? "",
                Stations = ap.Air.Stations,
                ChannelBusyPercent = ap.Air.Busy is int busy ? Math.Clamp(busy + _rng.Next(-3, 4), 1, 100) : null,
                LegacyProtection = ap.Air.Protection,
                Pmf = ap.Air.Pmf,
                Country = ap.Air.Country,
                Chipset = ap.Air.Chipset,
                RoamingAids = ap.Air.Roaming,
                TxPowerDbm = ap.Air.TxPower,
                UptimeSeconds = (long)(ap.Air.UptimeDays * 86400) + sessionSeconds,
                BeaconIntervalTu = 100,
                DtimPeriod = ap.Air.Dtim,
                BssColor = ap.Air.BssColor,
                RatesCsv = ap.Band == "2.4 GHz" ? Rates24 : Rates5,
                MaxRateMbps = ap.MaxRateMbps,
                IsConnected = ap.Connected,
            });
        }
        return result;
    }

    public IReadOnlyList<WifiDirectPeer> Peers(DateTime now)
    {
        // The printer re-advertises rarely, so its age counts up between
        // bursts — mirrors how real peers behave.
        if (_printerSeen == default || (now - _printerSeen).TotalSeconds > 40)
            _printerSeen = now;

        return new[]
        {
            new WifiDirectPeer("demo-peer-tv", "[TV] Living Room", IsPaired: true,
                "8C:79:F5:D2:66:1A", -54 + _rng.Next(-2, 3), "Display/TV", "Samsung Electronics", now),
            new WifiDirectPeer("demo-peer-printer", "DIRECT-7B-OfficeJet 9020", IsPaired: false,
                "F4:39:09:AC:52:7B", -63 + _rng.Next(-2, 3), "Printer/Scanner", "HP", _printerSeen),
            new WifiDirectPeer("demo-peer-phone", "Pixel 9 Pro", IsPaired: false,
                "94:EB:2C:31:5D:E0", -48 + _rng.Next(-3, 4), "Phone", "Google", now),
        };
    }

    private static int Freq(string band, int ch) => band switch
    {
        "2.4 GHz" => 2407 + ch * 5,
        "5 GHz" => 5000 + ch * 5,
        _ => 5950 + ch * 5, // 6 GHz
    };
}
