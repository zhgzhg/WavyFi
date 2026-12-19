using System.Buffers;
using System.Text;

namespace WavyFi.Wlan;

/// <summary>Facts extracted from a beacon's information elements. The
/// optional details are null when the AP did not send the element.</summary>
public readonly record struct BeaconInfo(
    string? WpsVersion, WpsDeviceInfo? WpsDevice, int WidthMhz, int CenterChannel,
    bool Ht, bool Vht, bool He, bool Eht, double MaxRateMbps)
{
    /// <summary>WPS setup state and identification; null without WPS.</summary>
    public WpsStatus? Wps { get; init; }

    /// <summary>Clients connected to the AP (BSS Load element).</summary>
    public int? Stations { get; init; }

    /// <summary>Share of time the AP senses its channel busy (BSS Load).
    /// Null when the AP reports a flat zero: an AP hears at least its own
    /// beacons, so zero means "not measured" (common on MediaTek firmware).</summary>
    public int? ChannelBusyPercent { get; init; }

    /// <summary>"on" when the AP has slowed down to coexist with 802.11b
    /// devices (ERP element, 2.4 GHz only), otherwise "off".</summary>
    public string? LegacyProtection { get; init; }

    /// <summary>Protected management frames: "required", "optional" or "off";
    /// null when the network has no RSN element (open, WEP, WPA1).</summary>
    public string? Pmf { get; init; }

    /// <summary>Two-letter regulatory country code the AP announces.</summary>
    public string? Country { get; init; }

    /// <summary>WiFi chip maker(s), inferred from maker-specific elements.</summary>
    public string? Chipset { get; init; }

    /// <summary>Roaming amendments supported, e.g. "k/v/r" (802.11k
    /// neighbour reports, 802.11v BSS transition, 802.11r fast transition).</summary>
    public string? RoamingAids { get; init; }

    /// <summary>Transmit power the AP claims (TPC Report); implausible
    /// values are dropped.</summary>
    public int? TxPowerDbm { get; init; }

    /// <summary>Beacons between buffered-broadcast deliveries (TIM element,
    /// carried by beacons only — absent from a probe response).</summary>
    public int? DtimPeriod { get; init; }

    /// <summary>WiFi 6 BSS color 1-63; 0 when the AP has coloring switched off.</summary>
    public int? BssColor { get; init; }
}

/// <summary>
/// What an AP's WPS data says about setup on it. State, lock and the
/// in-progress flag ride on every beacon; the configuration methods and the
/// device type come with probe responses only, and UUID and bands arrive in
/// beacons just for dual-band APs — so those can be missing from a reading.
/// </summary>
public sealed record WpsStatus
{
    /// <summary>False while the AP is still in its out-of-box WPS state.</summary>
    public bool? Configured { get; init; }

    /// <summary>The AP has locked its PIN (usually after failed attempts).</summary>
    public bool Locked { get; init; }

    /// <summary>A registrar is selected: someone is adding a device now.</summary>
    public bool SetupActive { get; init; }

    /// <summary>How the device being added authenticates (Device Password
    /// ID); only meaningful while <see cref="SetupActive"/>.</summary>
    public int? DevicePasswordId { get; init; }

    /// <summary>Config Methods bit field.</summary>
    public int? ConfigMethods { get; init; }

    /// <summary>RF Bands bit field: 1 = 2.4 GHz, 2 = 5 GHz, 4 = 60 GHz.</summary>
    public int? RfBands { get; init; }

    /// <summary>The device's WPS UUID as lowercase hyphenated hex, or "".
    /// All radios of one device announce the same UUID.</summary>
    public string Uuid { get; init; } = "";

    /// <summary>Primary device type in words, or "".</summary>
    public string DeviceType { get; init; } = "";

    public string StateText => Configured switch
    {
        true => "configured",
        false => "not configured",
        null => "",
    };

    public string LockedText => Locked ? "yes" : "no";

    public string SetupText => !SetupActive ? "no" : DevicePasswordId switch
    {
        4 => "push button",
        0 or 1 or 2 or 5 => "PIN",
        7 => "NFC",
        _ => "yes",
    };

    /// <summary>E.g. "PIN (label, display), push button". The virtual /
    /// physical qualifier bits are folded into their base method.</summary>
    public string MethodsText
    {
        get
        {
            if (ConfigMethods is not int m) return "";
            var pin = new List<string>(3);
            if ((m & 0x0004) != 0) pin.Add("label");
            if ((m & 0x0008) != 0) pin.Add("display");
            if ((m & 0x0100) != 0) pin.Add("keypad");

            var parts = new List<string>(5);
            if (pin.Count > 0) parts.Add($"PIN ({string.Join(", ", pin)})");
            if ((m & 0x0080) != 0) parts.Add("push button");
            if ((m & 0x0070) != 0) parts.Add("NFC");
            if ((m & 0x0001) != 0) parts.Add("USB");
            if ((m & 0x0002) != 0) parts.Add("Ethernet");
            return parts.Count > 0 ? string.Join(", ", parts) : "none";
        }
    }

    /// <summary>E.g. "2.4 + 5 GHz".</summary>
    public string BandsText
    {
        get
        {
            if (RfBands is not int b) return "";
            var bands = new List<string>(3);
            if ((b & 0x01) != 0) bands.Add("2.4");
            if ((b & 0x02) != 0) bands.Add("5");
            if ((b & 0x04) != 0) bands.Add("60");
            return bands.Count > 0 ? string.Join(" + ", bands) + " GHz" : "";
        }
    }
}

/// <summary>
/// How an access point describes itself in its WPS data. APs send this in
/// probe responses only, so it is missing whenever just a beacon was heard.
/// The strings are free text chosen by the firmware: often the real product,
/// sometimes a chipset reference default ("Realtek" / "RTL8671"), and the
/// serial number is usually a placeholder. Attributes the AP did not send
/// are empty.
/// </summary>
public sealed record WpsDeviceInfo(
    string Manufacturer, string ModelName, string ModelNumber, string SerialNumber, string DeviceName)
{
    /// <summary>Model name with the model number — frequently the hardware
    /// revision — in parentheses, e.g. "Archer C20 (5.0)".</summary>
    public string Model =>
        ModelNumber.Length == 0 || ModelNumber.Equals(ModelName, StringComparison.OrdinalIgnoreCase) ? ModelName
        : ModelName.Length == 0 ? ModelNumber
        : $"{ModelName} ({ModelNumber})";
}

/// <summary>
/// Single pass over a beacon's information elements, extracting:
/// WPS version (vendor IE 221 / OUI 00-50-F2 type 4; Version2 in the WFA
/// vendor extension wins over the legacy Version attribute) and the WPS
/// device description, the real channel
/// width and bonded-span center (HT Operation 61, VHT Operation 192,
/// HE Operation 6 GHz info and EHT Operation via element 255), supported
/// generations (HT/VHT/HE/EHT capabilities), and the top PHY rate computed
/// from the newest advertised MCS map at the operating width. Alongside it
/// collects the small status elements (load, protection, PMF, country,
/// roaming aids, DTIM, BSS color) and which chip maker left its mark.
/// Windows hands back the beacon's elements followed by those of the probe
/// response that differ, so for single-valued elements the first one wins.
/// </summary>
public static class BeaconIeParser
{
    public static BeaconInfo Parse(ReadOnlySpan<byte> ies, int primaryChannel)
    {
        ArrayBufferWriter<byte>? wpsData = null;
        int width = 20, center = primaryChannel;
        bool wideOpSeen = false; // VHT/HE info overrides HT
        bool ehtOpSeen = false;  // EHT (WiFi 7) info overrides everything
        bool ht = false, vht = false, he = false, eht = false;
        bool htSgi20 = false, htSgi40 = false, vhtSgi80 = false, vhtSgi160 = false;
        int htMaxMcsIndex = -1;              // 0..31 across 1-4 spatial streams
        int vhtMaxNss = 0, vhtMaxMcs = 0;
        int heMaxNss = 0, heMaxMcs = 0;
        int ehtMaxNss = 0, ehtMaxMcs = 0;
        int? stations = null, busyPercent = null, erp = null;
        int? txPower = null, dtim = null, bssColor = null;
        string? pmf = null, country = null;
        bool loadSeen = false, tpcSeen = false;
        bool rrm = false, btm = false, ft = false;
        List<string>? chipMakers = null;

        int pos = 0;
        while (pos + 2 <= ies.Length)
        {
            byte id = ies[pos], len = ies[pos + 1];
            int val = pos + 2;
            if (val + len > ies.Length) break;

            switch (id)
            {
                case 5 when len >= 2 && dtim is null && ies[val + 1] != 0: // TIM: count, period
                    dtim = ies[val + 1];
                    break;
                case 7 when len >= 2 && country is null: // Country
                    country = ParseCountry(ies[val], ies[val + 1]);
                    break;
                case 11 when len >= 3 && !loadSeen: // BSS Load: stations(2) utilization(1)
                    loadSeen = true;
                    stations = ies[val] | (ies[val + 1] << 8);
                    if (ies[val + 2] != 0)
                        busyPercent = (int)Math.Round(ies[val + 2] * 100 / 255.0);
                    break;
                case 35 when len >= 1 && !tpcSeen: // TPC Report: transmit power (dBm)
                {
                    tpcSeen = true;
                    int dbm = (sbyte)ies[val];
                    // Legal limits top out at 36 dBm; firmware that does not
                    // fill the field in sends 0, 63, 127 and the like.
                    if (dbm is >= 1 and <= 36) txPower = dbm;
                    break;
                }
                case 42 when len >= 1 && erp is null: // ERP
                    erp = ies[val];
                    break;
                case 48 when pmf is null: // RSN
                    pmf = ParsePmf(ies.Slice(val, len));
                    break;
                case 54: // Mobility Domain -> 802.11r
                    ft = true;
                    break;
                case 70: // RM Enabled Capabilities -> 802.11k
                    rrm = true;
                    break;
                case 127 when len >= 3: // Extended Capabilities, bit 19 = BSS Transition (802.11v)
                    btm |= (ies[val + 2] & 0x08) != 0;
                    break;
                case 45: // HT Capabilities -> 802.11n
                    ht = true;
                    if (len >= 7)
                    {
                        htSgi20 |= (ies[val] & 0x20) != 0;
                        htSgi40 |= (ies[val] & 0x40) != 0;
                        // RX MCS bitmap starts at offset 3; MCS 0-31 = 1-4 streams.
                        for (int bit = 31; bit >= 0; bit--)
                            if ((ies[val + 3 + bit / 8] & (1 << (bit % 8))) != 0)
                            {
                                htMaxMcsIndex = bit;
                                break;
                            }
                    }
                    break;
                case 191: // VHT Capabilities -> 802.11ac
                    vht = true;
                    if (len >= 6)
                    {
                        vhtSgi80 |= (ies[val] & 0x20) != 0;
                        vhtSgi160 |= (ies[val] & 0x40) != 0;
                        int vhtMap = ies[val + 4] | (ies[val + 5] << 8);
                        (vhtMaxNss, vhtMaxMcs) = MaxFromMcsMap(vhtMap, 7, 8, 9);
                    }
                    break;
                case 61 when len >= 2 && !wideOpSeen: // HT Operation
                {
                    int secondaryOffset = ies[val + 1] & 0x03;
                    bool wide = (ies[val + 1] & 0x04) != 0;
                    if (wide && secondaryOffset == 1) { width = 40; center = primaryChannel + 2; }
                    else if (wide && secondaryOffset == 3) { width = 40; center = primaryChannel - 2; }
                    break;
                }
                case 192 when len >= 3 && !ehtOpSeen: // VHT Operation
                {
                    int cw = ies[val];
                    int seg0 = ies[val + 1], seg1 = ies[val + 2];
                    if (cw == 1)
                    {
                        wideOpSeen = true;
                        if (seg1 != 0 && Math.Abs(seg1 - seg0) == 8) { width = 160; center = seg1; }
                        else { width = 80; center = seg0; }
                    }
                    else if (cw is 2 or 3) // deprecated 160 / 80+80 signaling
                    {
                        wideOpSeen = true;
                        width = 160;
                        center = seg0;
                    }
                    break;
                }
                case 255 when len >= 1: // Element ID Extension
                {
                    byte ext = ies[val];
                    if (ext == 36 && len >= 5 && bssColor is null)
                    {
                        // HE Operation: ext(1) parameters(3), then BSS Color
                        // Information: bits 0-5 color, bit 7 coloring disabled.
                        int colorInfo = ies[val + 4];
                        bssColor = (colorInfo & 0x80) != 0 ? 0 : colorInfo & 0x3F;
                    }
                    if (ext == 35) // HE Capabilities -> 802.11ax
                    {
                        he = true;
                        // ext(1) + MAC caps(6) + PHY caps(11), then RX HE-MCS map (<=80 MHz).
                        if (len >= 20)
                        {
                            int heMap = ies[val + 18] | (ies[val + 19] << 8);
                            (heMaxNss, heMaxMcs) = MaxFromMcsMap(heMap, 7, 9, 11);
                        }
                    }
                    else if (ext == 108) // EHT Capabilities -> 802.11be
                    {
                        eht = true;
                        // ext(1) + EHT MAC caps(2) + EHT PHY caps(9), then the
                        // EHT-MCS map (<=80 MHz): one byte per MCS group, low
                        // nibble = max RX spatial streams (valid 1-8).
                        if (len >= 15)
                        {
                            int nss09 = ies[val + 12] & 0x0F;
                            int nss1011 = ies[val + 13] & 0x0F;
                            int nss1213 = ies[val + 14] & 0x0F;
                            if (nss1213 is >= 1 and <= 8) (ehtMaxNss, ehtMaxMcs) = (nss1213, 13);
                            else if (nss1011 is >= 1 and <= 8) (ehtMaxNss, ehtMaxMcs) = (nss1011, 11);
                            else if (nss09 is >= 1 and <= 8) (ehtMaxNss, ehtMaxMcs) = (nss09, 9);
                        }
                    }
                    else if (ext == 106 && len >= 9 && (ies[val + 1] & 0x01) != 0) // EHT Operation
                    {
                        // EHT Operation Information present: Control(1) CCFS0(1) CCFS1(1).
                        int cwEht = ies[val + 6] & 0x07;
                        int ccfs0 = ies[val + 7], ccfs1 = ies[val + 8];
                        ehtOpSeen = true;
                        wideOpSeen = true;
                        width = cwEht switch { 0 => 20, 1 => 40, 2 => 80, 3 => 160, _ => 320 };
                        center = width >= 160 && ccfs1 != 0 ? ccfs1 : ccfs0;
                    }
                    else if (ext == 36 && len >= 7 && !ehtOpSeen) // HE Operation
                    {
                        // 24-bit HE Operation Parameters at val+1..3 (little-endian).
                        bool vhtInfoPresent = (ies[val + 2] & 0x40) != 0; // bit 14
                        bool coHostedBss = (ies[val + 2] & 0x80) != 0;    // bit 15
                        bool sixGhzInfo = (ies[val + 3] & 0x02) != 0;     // bit 17
                        if (sixGhzInfo)
                        {
                            int o = val + 7 + (vhtInfoPresent ? 3 : 0) + (coHostedBss ? 1 : 0);
                            if (o + 5 <= val + len)
                            {
                                int cw6 = ies[o + 1] & 0x03;
                                int seg0 = ies[o + 2], seg1 = ies[o + 3];
                                wideOpSeen = true;
                                width = cw6 switch { 0 => 20, 1 => 40, 2 => 80, _ => 160 };
                                center = cw6 == 0 ? ies[o]
                                    : cw6 == 3 && seg1 != 0 ? seg1
                                    : seg0;
                            }
                        }
                    }
                    break;
                }
                case 221 when len >= 4 &&
                              ies[val] == 0x00 && ies[val + 1] == 0x50 &&
                              ies[val + 2] == 0xF2 && ies[val + 3] == 0x04: // WPS
                    // WPS data is one attribute stream that can arrive in
                    // several elements: it is fragmented above 251 bytes, and
                    // Windows hands back the beacon's short element followed
                    // by the probe response's full one. Join them all, then
                    // parse once (as wpa_supplicant does).
                    (wpsData ??= new ArrayBufferWriter<byte>()).Write(ies.Slice(val + 4, len - 4));
                    break;
                case 221 when len >= 3: // other vendor elements: chip makers sign theirs
                    if (ChipMaker((ies[val] << 16) | (ies[val + 1] << 8) | ies[val + 2]) is { } maker &&
                        !(chipMakers ??= new List<string>(1)).Contains(maker))
                        chipMakers.Add(maker);
                    break;
            }
            pos += 2 + len;
        }

        string? wps = null;
        WpsDeviceInfo? wpsDevice = null;
        WpsStatus? wpsStatus = null;
        if (wpsData is not null)
            (wps, wpsDevice, wpsStatus) = ParseWps(wpsData.WrittenSpan);

        string? roaming = null;
        if (rrm || btm || ft)
        {
            var aids = new List<string>(3);
            if (rrm) aids.Add("k");
            if (btm) aids.Add("v");
            if (ft) aids.Add("r");
            roaming = string.Join("/", aids);
        }

        // Top PHY rate from the newest advertised generation at the operating
        // width. EHT reuses HE numerology (same symbol time and tone counts),
        // adding MCS 12/13 (4096-QAM).
        bool shortGi = width switch
        {
            >= 160 => vhtSgi160,
            >= 80 => vhtSgi80,
            >= 40 => htSgi40,
            _ => htSgi20,
        };
        double maxRate = 0;
        if (ehtMaxNss > 0)
            maxRate = PhyRates.DataRateMbps(ehtMaxMcs, ehtMaxNss, width, highEfficiency: true, shortGi: false);
        else if (heMaxNss > 0)
            maxRate = PhyRates.DataRateMbps(heMaxMcs, heMaxNss, width, highEfficiency: true, shortGi: false);
        else if (vhtMaxNss > 0)
            maxRate = PhyRates.DataRateMbps(vhtMaxMcs, vhtMaxNss, width, highEfficiency: false, shortGi);
        else if (htMaxMcsIndex >= 0)
            maxRate = PhyRates.DataRateMbps(htMaxMcsIndex % 8, htMaxMcsIndex / 8 + 1,
                Math.Min(width, 40), highEfficiency: false, shortGi);

        return new BeaconInfo(wps, wpsDevice, width, center, ht, vht, he, eht, maxRate)
        {
            Wps = wpsStatus,
            Stations = stations,
            ChannelBusyPercent = busyPercent,
            // Bit 1 = Use_Protection; bit 0 = a non-ERP (802.11b) device is present.
            LegacyProtection = erp is not int e ? null
                : (e & 0x02) == 0 ? "off"
                : (e & 0x01) != 0 ? "on (802.11b device present)"
                : "on",
            Pmf = pmf,
            Country = country,
            Chipset = chipMakers is null ? null : string.Join(", ", chipMakers),
            RoamingAids = roaming,
            TxPowerDbm = txPower,
            DtimPeriod = dtim,
            BssColor = bssColor,
        };
    }

    /// <summary>Country codes are two ASCII letters; anything else is a
    /// misconfigured AP and is left out.</summary>
    private static string? ParseCountry(byte a, byte b)
    {
        char c1 = char.ToUpperInvariant((char)a), c2 = char.ToUpperInvariant((char)b);
        return c1 is >= 'A' and <= 'Z' && c2 is >= 'A' and <= 'Z' ? $"{c1}{c2}" : null;
    }

    /// <summary>RSN element: version(2) group cipher(4) pairwise count(2) +
    /// 4 each, AKM count(2) + 4 each, capabilities(2). Fields may be cut off
    /// from the end, and missing capabilities mean none: no PMF.</summary>
    private static string? ParsePmf(ReadOnlySpan<byte> rsn)
    {
        if (rsn.Length < 2) return null;
        int p = 6;
        for (int list = 0; list < 2; list++) // pairwise suites, then AKM suites
        {
            if (rsn.Length < p + 2) return "off";
            p += 2 + 4 * (rsn[p] | (rsn[p + 1] << 8));
        }
        if (rsn.Length < p + 2) return "off";
        int caps = rsn[p] | (rsn[p + 1] << 8);
        return (caps & 0x40) != 0 ? "required"   // MFPR
            : (caps & 0x80) != 0 ? "optional"    // MFPC
            : "off";
    }

    /// <summary>Chip makers put vendor elements of their own into the beacons
    /// their radios send. Only maker-specific prefixes count: Epigram's
    /// (00:90:4C) is left out on purpose — it carries pre-standard 802.11n
    /// data and is sent by Realtek and Atheros radios as well as Broadcom's.</summary>
    private static string? ChipMaker(int oui) => oui switch
    {
        0x000C43 or 0x000CE7 => "MediaTek", // 00:0C:43 is Ralink, now MediaTek
        0x00E04C => "Realtek",
        0x00037F or 0x001374 or 0x8CFDF0 or 0x00A0C6 => "Qualcomm Atheros",
        0x001018 => "Broadcom",
        0x005043 => "Marvell",
        0x18FE34 => "Espressif",
        0x002686 => "Quantenna",
        0x001C51 => "Celeno",
        0x001735 => "Intel",
        _ => null,
    };

    /// <summary>Walks the joined WPS attributes (16-bit big-endian type and
    /// length). The device description is null unless at least one of its
    /// attributes carried text.</summary>
    private static (string Version, WpsDeviceInfo? Device, WpsStatus Status) ParseWps(ReadOnlySpan<byte> data)
    {
        string version = "1.0"; // WPS present even if no version attribute found
        bool v2Found = false;
        string manufacturer = "", modelName = "", modelNumber = "", serialNumber = "", deviceName = "";
        bool? configured = null;
        bool locked = false, setupActive = false;
        int? passwordId = null, configMethods = null, rfBands = null;
        string uuid = "", deviceType = "";

        int tlv = 0;
        while (tlv + 4 <= data.Length)
        {
            int type = (data[tlv] << 8) | data[tlv + 1];
            int tlen = (data[tlv + 2] << 8) | data[tlv + 3];
            int tval = tlv + 4;
            if (tval + tlen > data.Length) break;
            var value = data.Slice(tval, tlen);

            switch (type)
            {
                case 0x104A when tlen >= 1 && !v2Found: // Version (legacy)
                    version = $"{value[0] >> 4}.{value[0] & 0xF}";
                    break;
                case 0x1049 when tlen >= 5 && // Vendor Extension, WFA OUI
                                 value[0] == 0x00 && value[1] == 0x37 && value[2] == 0x2A:
                {
                    int sub = 3;
                    while (sub + 2 <= tlen)
                    {
                        byte sid = value[sub], slen = value[sub + 1];
                        if (sub + 2 + slen > tlen) break;
                        if (sid == 0x00 && slen >= 1) // Version2
                        {
                            byte v2 = value[sub + 2];
                            version = $"{v2 >> 4}.{v2 & 0xF}";
                            v2Found = true;
                            break;
                        }
                        sub += 2 + slen;
                    }
                    break;
                }
                // The beacon and probe-response copies agree where both carry
                // an attribute, so the first text seen is kept.
                case 0x1021 when manufacturer.Length == 0: manufacturer = CleanText(value); break;
                case 0x1023 when modelName.Length == 0: modelName = CleanText(value); break;
                case 0x1024 when modelNumber.Length == 0: modelNumber = CleanText(value); break;
                case 0x1042 when serialNumber.Length == 0: serialNumber = CleanText(value); break;
                case 0x1011 when deviceName.Length == 0: deviceName = CleanText(value); break;

                case 0x1044 when tlen >= 1 && configured is null: // WPS State: 1 = not configured, 2 = configured
                    configured = value[0] == 2 ? true : value[0] == 1 ? false : null;
                    break;
                // The two flags are sent only while set by most APs; either
                // copy (beacon or probe response) raising one is enough.
                case 0x1057 when tlen >= 1: locked |= value[0] != 0; break;      // AP Setup Locked
                case 0x1041 when tlen >= 1: setupActive |= value[0] != 0; break; // Selected Registrar
                case 0x1012 when tlen >= 2 && passwordId is null: // Device Password ID
                    passwordId = (value[0] << 8) | value[1];
                    break;
                case 0x1008 when tlen >= 2 && configMethods is null: // Config Methods
                    configMethods = (value[0] << 8) | value[1];
                    break;
                case 0x103C when tlen >= 1 && rfBands is null: // RF Bands
                    rfBands = value[0];
                    break;
                case 0x1047 when tlen == 16 && uuid.Length == 0: // UUID-E
                    uuid = FormatUuid(value);
                    break;
                case 0x1054 when tlen == 8 && deviceType.Length == 0: // Primary Device Type
                    deviceType = WpsDeviceType.Describe(value);
                    break;
            }
            tlv = tval + tlen;
        }

        bool described = manufacturer.Length + modelName.Length + modelNumber.Length +
                         serialNumber.Length + deviceName.Length > 0;
        var status = new WpsStatus
        {
            Configured = configured,
            Locked = locked,
            SetupActive = setupActive,
            DevicePasswordId = passwordId,
            ConfigMethods = configMethods,
            RfBands = rfBands,
            Uuid = uuid,
            DeviceType = deviceType,
        };
        return (version, described
            ? new WpsDeviceInfo(manufacturer, modelName, modelNumber, serialNumber, deviceName)
            : null, status);
    }

    /// <summary>16 bytes in transmission order as the usual 8-4-4-4-12 text.</summary>
    private static string FormatUuid(ReadOnlySpan<byte> raw)
    {
        var hex = Convert.ToHexString(raw).ToLowerInvariant();
        return $"{hex[..8]}-{hex[8..12]}-{hex[12..16]}-{hex[16..20]}-{hex[20..]}";
    }

    /// <summary>WPS strings come straight off the air: cut at NUL padding,
    /// blank out control characters and cap the length (the spec allows at
    /// most 64 characters) so nothing odd reaches the grid or a CSV export.</summary>
    private static string CleanText(ReadOnlySpan<byte> raw)
    {
        const int maxChars = 64;
        int nul = raw.IndexOf((byte)0);
        if (nul >= 0) raw = raw[..nul];
        if (raw.Length > maxChars * 4) raw = raw[..(maxChars * 4)]; // UTF-8 worst case

        var text = Encoding.UTF8.GetString(raw);
        var sb = new StringBuilder(Math.Min(text.Length, maxChars));
        foreach (char c in text)
        {
            if (sb.Length == maxChars) break;
            sb.Append(char.IsControl(c) ? ' ' : c);
        }
        return sb.ToString().Trim();
    }

    /// <summary>Highest spatial-stream count an MCS map supports, with its MCS
    /// ceiling. Both VHT and HE maps pack 2 bits per stream (1..8); the value
    /// selects an MCS ceiling, 3 = stream count not supported.</summary>
    private static (int Nss, int Mcs) MaxFromMcsMap(int map, int mcs0, int mcs1, int mcs2)
    {
        int bestNss = 0, bestMcs = 0;
        for (int nss = 1; nss <= 8; nss++)
        {
            int v = (map >> ((nss - 1) * 2)) & 3;
            if (v == 3) continue;
            bestNss = nss;
            bestMcs = v switch { 0 => mcs0, 1 => mcs1, _ => mcs2 };
        }
        return (bestNss, bestMcs);
    }
}
