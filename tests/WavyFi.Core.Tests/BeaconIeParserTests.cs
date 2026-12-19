using WavyFi.Wlan;

namespace WavyFi.Core.Tests;

public class BeaconIeParserTests
{
    private static byte[] Ie(byte id, params byte[] body)
    {
        var ie = new byte[2 + body.Length];
        ie[0] = id;
        ie[1] = (byte)body.Length;
        body.CopyTo(ie, 2);
        return ie;
    }

    private static byte[] Concat(params byte[][] ies) =>
        ies.SelectMany(x => x).ToArray();

    // ----- WPS ------------------------------------------------------------

    [Fact]
    public void NoIes_YieldsDefaults()
    {
        var info = BeaconIeParser.Parse(Array.Empty<byte>(), primaryChannel: 6);
        Assert.Null(info.WpsVersion);
        Assert.Equal(20, info.WidthMhz);
        Assert.Equal(6, info.CenterChannel);
        Assert.False(info.Ht);
        Assert.Equal(0, info.MaxRateMbps);
    }

    [Fact]
    public void WpsIe_WithLegacyVersionAttribute_ParsesVersion()
    {
        // Vendor IE 221, OUI 00-50-F2 type 4, then TLV 0x104A len 1 value 0x10.
        var wps = Ie(221, 0x00, 0x50, 0xF2, 0x04, 0x10, 0x4A, 0x00, 0x01, 0x10);
        var info = BeaconIeParser.Parse(wps, 1);
        Assert.Equal("1.0", info.WpsVersion);
    }

    [Fact]
    public void WpsIe_WfaVendorExtensionVersion2_WinsOverLegacy()
    {
        var wps = Ie(221, 0x00, 0x50, 0xF2, 0x04,
            0x10, 0x4A, 0x00, 0x01, 0x10,             // Version = 1.0
            0x10, 0x49, 0x00, 0x06,                    // Vendor Extension, len 6
            0x00, 0x37, 0x2A,                          // WFA OUI
            0x00, 0x01, 0x20);                         // subelement 0 (Version2) = 0x20
        var info = BeaconIeParser.Parse(wps, 1);
        Assert.Equal("2.0", info.WpsVersion);
    }

    [Fact]
    public void WpsIe_WithoutVersionAttribute_DefaultsTo10()
    {
        var wps = Ie(221, 0x00, 0x50, 0xF2, 0x04);
        var info = BeaconIeParser.Parse(wps, 1);
        Assert.Equal("1.0", info.WpsVersion);
    }

    [Fact]
    public void NonWpsVendorIe_IsIgnored()
    {
        var vendor = Ie(221, 0x00, 0x50, 0xF2, 0x01, 0x01, 0x02); // WPA IE, not WPS
        var info = BeaconIeParser.Parse(vendor, 1);
        Assert.Null(info.WpsVersion);
        Assert.Null(info.WpsDevice);
    }

    // ----- WPS device description -------------------------------------------

    private static byte[] Tlv(int type, params byte[] value) =>
        Concat(new[] { (byte)(type >> 8), (byte)type, (byte)(value.Length >> 8), (byte)value.Length }, value);

    private static byte[] Tlv(int type, string text) => Tlv(type, System.Text.Encoding.UTF8.GetBytes(text));

    /// <summary>One WPS vendor element holding these raw attribute bytes.</summary>
    private static byte[] WpsIe(params byte[][] attributes) =>
        Ie(221, Concat(new byte[] { 0x00, 0x50, 0xF2, 0x04 }, Concat(attributes)));

    private static readonly byte[] WpsVersion10 = Tlv(0x104A, 0x10);
    private static readonly byte[] WpsStateConfigured = Tlv(0x1044, 0x02);
    private static readonly byte[] WpsVersion2Ext = Tlv(0x1049, 0x00, 0x37, 0x2A, 0x00, 0x01, 0x20);

    /// <summary>What an AP adds to the WPS element of its probe responses.</summary>
    private static byte[] ArcherDescription() => Concat(
        Tlv(0x103B, 0x03),                         // Response Type = AP
        Tlv(0x1021, "TP-Link"),
        Tlv(0x1023, "Archer C20"),
        Tlv(0x1024, "5.0"),
        Tlv(0x1042, "1.0"),
        Tlv(0x1011, "Wireless Router Archer C20"));

    [Fact]
    public void WpsIe_FromBeaconOnly_HasNoDeviceDescription()
    {
        var info = BeaconIeParser.Parse(WpsIe(WpsVersion10, WpsStateConfigured, WpsVersion2Ext), 1);
        Assert.Equal("2.0", info.WpsVersion);
        Assert.Null(info.WpsDevice);
    }

    [Fact]
    public void WpsIe_FromProbeResponse_ParsesDeviceDescription()
    {
        var info = BeaconIeParser.Parse(WpsIe(WpsVersion10, WpsStateConfigured, ArcherDescription()), 1);

        var device = Assert.IsType<WpsDeviceInfo>(info.WpsDevice);
        Assert.Equal("TP-Link", device.Manufacturer);
        Assert.Equal("Archer C20", device.ModelName);
        Assert.Equal("5.0", device.ModelNumber);
        Assert.Equal("1.0", device.SerialNumber);
        Assert.Equal("Wireless Router Archer C20", device.DeviceName);
        Assert.Equal("Archer C20 (5.0)", device.Model);
    }

    [Fact]
    public void WpsIe_BeaconElementFollowedByProbeResponseElement_UsesBoth()
    {
        // What Windows returns once it has heard both frames: the beacon's
        // short element, then the probe response's full one.
        var ies = Concat(
            WpsIe(WpsVersion10, WpsStateConfigured, WpsVersion2Ext),
            Ie(45, 0, 0, 0, 0xFF, 0, 0, 0), // unrelated element in between
            WpsIe(WpsVersion10, WpsStateConfigured, ArcherDescription(), WpsVersion2Ext));
        var info = BeaconIeParser.Parse(ies, 1);

        Assert.Equal("2.0", info.WpsVersion);
        Assert.Equal("Archer C20", info.WpsDevice?.ModelName);
        Assert.True(info.Ht);
    }

    [Fact]
    public void WpsIe_FragmentedAcrossElements_IsReassembled()
    {
        // WPS data over 251 bytes is split across elements at arbitrary byte
        // positions — here in the middle of the device-name text.
        var stream = Concat(WpsVersion10, ArcherDescription());
        int cut = stream.Length - 9;
        var ies = Concat(WpsIe(stream[..cut]), WpsIe(stream[cut..]));

        var info = BeaconIeParser.Parse(ies, 1);
        Assert.Equal("Wireless Router Archer C20", info.WpsDevice?.DeviceName);
        Assert.Equal("TP-Link", info.WpsDevice?.Manufacturer);
    }

    [Fact]
    public void WpsDeviceText_IsCleaned()
    {
        var info = BeaconIeParser.Parse(WpsIe(
            Tlv(0x1021, "ACME\0\0\0junk"),          // NUL padding ends the text
            Tlv(0x1023, "  Road\tRunner\r\n9000  "), // control characters, outer spaces
            Tlv(0x1011, new string('x', 200))), 1);  // far beyond the 64-character limit

        var device = Assert.IsType<WpsDeviceInfo>(info.WpsDevice);
        Assert.Equal("ACME", device.Manufacturer);
        Assert.Equal("Road Runner  9000", device.ModelName);
        Assert.Equal(new string('x', 64), device.DeviceName);
        Assert.Equal("", device.SerialNumber);
    }

    [Fact]
    public void WpsDeviceAttributes_ThatAreAllEmpty_YieldNoDescription()
    {
        var info = BeaconIeParser.Parse(WpsIe(Tlv(0x1021, ""), Tlv(0x1023, "\0\0"), Tlv(0x1011, "   ")), 1);
        Assert.Equal("1.0", info.WpsVersion);
        Assert.Null(info.WpsDevice);
    }

    [Theory]
    [InlineData("Archer C20", "5.0", "Archer C20 (5.0)")]
    [InlineData("R7000", "r7000", "R7000")]   // number repeating the name adds nothing
    [InlineData("WAP", "", "WAP")]
    [InlineData("", "123", "123")]
    [InlineData("", "", "")]
    public void WpsDeviceInfo_Model_CombinesNameAndNumber(string name, string number, string expected) =>
        Assert.Equal(expected, new WpsDeviceInfo("", name, number, "", "").Model);

    // ----- WPS setup status ---------------------------------------------------

    private static readonly byte[] DanubeUuid =
    {
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x10, 0x00,
        0x00, 0x00, 0xB0, 0x19, 0x21, 0x31, 0x7F, 0xDE,
    };

    [Fact]
    public void WithoutWps_ThereIsNoStatus() =>
        Assert.Null(BeaconIeParser.Parse(Ie(45, 0, 0, 0, 0xFF, 0, 0, 0), 1).Wps);

    [Fact]
    public void WpsBeacon_ReportsStateAndLock()
    {
        var info = BeaconIeParser.Parse(WpsIe(WpsVersion10, WpsStateConfigured, Tlv(0x1057, 0x01)), 1);

        var wps = Assert.IsType<WpsStatus>(info.Wps);
        Assert.True(wps.Configured);
        Assert.True(wps.Locked);
        Assert.False(wps.SetupActive);
        Assert.Equal("configured", wps.StateText);
        Assert.Equal("yes", wps.LockedText);
        Assert.Equal("no", wps.SetupText);
        // What only a probe response carries stays empty.
        Assert.Equal("", wps.MethodsText);
        Assert.Equal("", wps.BandsText);
        Assert.Equal("", wps.Uuid);
        Assert.Equal("", wps.DeviceType);
    }

    [Fact]
    public void WpsProbeResponse_ReportsMethodsBandsUuidAndDeviceType()
    {
        var info = BeaconIeParser.Parse(WpsIe(
            WpsVersion10, Tlv(0x1044, 0x01),                              // not configured
            Tlv(0x1047, DanubeUuid),
            Tlv(0x1054, 0x00, 0x06, 0x00, 0x50, 0xF2, 0x04, 0x00, 0x01), // network infrastructure / AP
            Tlv(0x1008, 0x22, 0x8C),
            Tlv(0x103C, 0x03)), 1);

        var wps = Assert.IsType<WpsStatus>(info.Wps);
        Assert.False(wps.Configured);
        Assert.Equal("not configured", wps.StateText);
        Assert.False(wps.Locked);
        Assert.Equal("no", wps.LockedText);
        Assert.Equal("PIN (label, display), push button", wps.MethodsText);
        Assert.Equal("2.4 + 5 GHz", wps.BandsText);
        Assert.Equal("00000000-0000-1000-0000-b01921317fde", wps.Uuid);
        Assert.Equal("Access point", wps.DeviceType);
    }

    [Fact]
    public void WpsSetupInProgress_NamesTheMethod()
    {
        var info = BeaconIeParser.Parse(WpsIe(
            WpsVersion10, WpsStateConfigured,
            Tlv(0x1041, 0x01),          // Selected Registrar
            Tlv(0x1012, 0x00, 0x04),    // Device Password ID = push button
            Tlv(0x1053, 0x00, 0x80)), 1);

        var wps = Assert.IsType<WpsStatus>(info.Wps);
        Assert.True(wps.SetupActive);
        Assert.Equal("push button", wps.SetupText);
    }

    [Fact]
    public void WpsFlags_RaisedByEitherCopy_Count()
    {
        // The beacon's element says nothing about a lock, the probe response's does.
        var ies = Concat(
            WpsIe(WpsVersion10, WpsStateConfigured),
            WpsIe(WpsVersion10, WpsStateConfigured, Tlv(0x1057, 0x01), ArcherDescription()));
        Assert.True(BeaconIeParser.Parse(ies, 1).Wps?.Locked);
    }

    [Fact]
    public void WpsUuidOrDeviceType_OfTheWrongLength_AreIgnored()
    {
        var info = BeaconIeParser.Parse(WpsIe(Tlv(0x1047, 1, 2, 3), Tlv(0x1054, 0, 6)), 1);
        Assert.Equal("", info.Wps?.Uuid);
        Assert.Equal("", info.Wps?.DeviceType);
    }

    [Theory]
    [InlineData(0x0680, "push button")]                     // virtual + physical button
    [InlineData(0x210C, "PIN (label, display, keypad)")]
    [InlineData(0x228C, "PIN (label, display), push button")]
    [InlineData(0x0040, "NFC")]
    [InlineData(0x0003, "USB, Ethernet")]
    [InlineData(0x0000, "none")]
    [InlineData(null, "")]
    public void WpsStatus_MethodsText(int? methods, string expected) =>
        Assert.Equal(expected, new WpsStatus { ConfigMethods = methods }.MethodsText);

    [Theory]
    [InlineData(1, "2.4 GHz")]
    [InlineData(2, "5 GHz")]
    [InlineData(3, "2.4 + 5 GHz")]
    [InlineData(0, "")]
    [InlineData(null, "")]
    public void WpsStatus_BandsText(int? bands, string expected) =>
        Assert.Equal(expected, new WpsStatus { RfBands = bands }.BandsText);

    [Theory]
    [InlineData(false, 4, "no")]      // a leftover password ID means nothing while idle
    [InlineData(true, 4, "push button")]
    [InlineData(true, 0, "PIN")]
    [InlineData(true, 7, "NFC")]
    [InlineData(true, null, "yes")]
    public void WpsStatus_SetupText(bool active, int? passwordId, string expected) =>
        Assert.Equal(expected, new WpsStatus { SetupActive = active, DevicePasswordId = passwordId }.SetupText);

    // ----- what else the AP reports about itself ----------------------------

    [Fact]
    public void NoIes_ReportNoDetails()
    {
        var info = BeaconIeParser.Parse(Array.Empty<byte>(), 6);
        Assert.Null(info.Wps);
        Assert.Null(info.Stations);
        Assert.Null(info.ChannelBusyPercent);
        Assert.Null(info.LegacyProtection);
        Assert.Null(info.Pmf);
        Assert.Null(info.Country);
        Assert.Null(info.Chipset);
        Assert.Null(info.RoamingAids);
        Assert.Null(info.TxPowerDbm);
        Assert.Null(info.DtimPeriod);
        Assert.Null(info.BssColor);
    }

    [Fact]
    public void BssLoad_GivesStationsAndChannelBusy()
    {
        // Station count (little-endian), utilization out of 255, admission capacity.
        var info = BeaconIeParser.Parse(Ie(11, 3, 0, 51, 0, 0), 1);
        Assert.Equal(3, info.Stations);
        Assert.Equal(20, info.ChannelBusyPercent);
    }

    [Fact]
    public void BssLoad_WithFlatZeroUtilization_CountsAsNotMeasured()
    {
        var info = BeaconIeParser.Parse(Ie(11, 6, 0, 0, 0, 0), 1);
        Assert.Equal(6, info.Stations);
        Assert.Null(info.ChannelBusyPercent);
    }

    [Theory]
    [InlineData(0x00, "off")]
    [InlineData(0x04, "off")]   // Barker preamble bit alone is not protection
    [InlineData(0x01, "off")]
    [InlineData(0x02, "on")]
    [InlineData(0x06, "on")]
    [InlineData(0x03, "on (802.11b device present)")]
    public void Erp_GivesLegacyProtection(int erp, string expected) =>
        Assert.Equal(expected, BeaconIeParser.Parse(Ie(42, (byte)erp), 1).LegacyProtection);

    [Theory]
    [InlineData('B', 'G', "BG")]
    [InlineData('d', 'e', "DE")]
    [InlineData('E', '0', null)]   // seen in the wild: not a country
    [InlineData('\0', '\0', null)]
    public void Country_IsTwoLetters(char a, char b, string? expected) =>
        Assert.Equal(expected, BeaconIeParser.Parse(Ie(7, (byte)a, (byte)b, 0x20, 1, 13, 20), 1).Country);

    [Theory]
    [InlineData(3, 3)]
    [InlineData(1, 1)]
    [InlineData(0, null)]   // reserved value
    public void Tim_GivesDtimPeriod(int period, int? expected) =>
        Assert.Equal(expected, BeaconIeParser.Parse(Ie(5, /*count*/ 0, (byte)period, 0, 0), 1).DtimPeriod);

    [Theory]
    [InlineData(21, 21)]
    [InlineData(36, 36)]
    [InlineData(63, null)]    // beyond any legal limit: an unset field
    [InlineData(0, null)]
    [InlineData(0xF6, null)]  // -10
    public void TpcReport_KeepsOnlyPlausibleTxPower(int raw, int? expected) =>
        Assert.Equal(expected, BeaconIeParser.Parse(Ie(35, (byte)raw, 0), 1).TxPowerDbm);

    /// <summary>RSN element with one CCMP pairwise suite, the given AKM
    /// suites and, unless null, the capabilities field.</summary>
    private static byte[] Rsn(int akmCount, byte? capsLow)
    {
        var body = new List<byte> { 1, 0, 0x00, 0x0F, 0xAC, 4, 1, 0, 0x00, 0x0F, 0xAC, 4, (byte)akmCount, 0 };
        for (int i = 0; i < akmCount; i++) body.AddRange(new byte[] { 0x00, 0x0F, 0xAC, 2 });
        if (capsLow is byte low) body.AddRange(new byte[] { low, 0 });
        return Ie(48, body.ToArray());
    }

    [Theory]
    [InlineData(1, 0x00, "off")]
    [InlineData(1, 0x0C, "off")]        // other capability bits only
    [InlineData(1, 0x80, "optional")]   // capable
    [InlineData(2, 0x80, "optional")]   // the AKM list length must be honoured
    [InlineData(1, 0xC0, "required")]
    [InlineData(1, null, "off")]        // capabilities left off: none set
    public void Rsn_GivesPmf(int akmCount, int? capsLow, string expected) =>
        Assert.Equal(expected, BeaconIeParser.Parse(Rsn(akmCount, (byte?)capsLow), 1).Pmf);

    [Fact]
    public void Rsn_CutShortAfterTheVersion_MeansNoPmf() =>
        Assert.Equal("off", BeaconIeParser.Parse(Ie(48, 1, 0), 1).Pmf);

    [Fact]
    public void RoamingAids_ListWhatTheApSupports()
    {
        var rrm = Ie(70, 0x73, 0, 0, 0, 0);
        var btm = Ie(127, 0, 0, 0x08, 0);
        var ft = Ie(54, 0x12, 0x34, 0);

        Assert.Equal("k", BeaconIeParser.Parse(rrm, 1).RoamingAids);
        Assert.Equal("v", BeaconIeParser.Parse(btm, 1).RoamingAids);
        Assert.Equal("r", BeaconIeParser.Parse(ft, 1).RoamingAids);
        Assert.Equal("k/v/r", BeaconIeParser.Parse(Concat(ft, btm, rrm), 1).RoamingAids);
        // Extended capabilities without the BSS Transition bit.
        Assert.Null(BeaconIeParser.Parse(Ie(127, 0xFF, 0xFF, 0xF7, 0xFF), 1).RoamingAids);
    }

    private static readonly byte[] EpigramHt = Ie(221, 0x00, 0x90, 0x4C, 0x33, 0, 0);

    [Fact]
    public void Chipset_ComesFromMakerSpecificElements()
    {
        var ralink = Ie(221, 0x00, 0x0C, 0x43, 0x03, 0, 0, 0);
        var mediatek = Ie(221, 0x00, 0x0C, 0xE7, 0x00);
        var realtek = Ie(221, 0x00, 0xE0, 0x4C, 0x02, 1, 0x60);
        var atheros = Ie(221, 0x00, 0x03, 0x7F, 0x01, 1, 0);
        var broadcom = Ie(221, 0x00, 0x10, 0x18, 0x02, 0, 0);

        // Ralink became MediaTek: both prefixes name one maker, once.
        Assert.Equal("MediaTek", BeaconIeParser.Parse(Concat(ralink, mediatek, ralink), 1).Chipset);
        Assert.Equal("Realtek", BeaconIeParser.Parse(Concat(EpigramHt, realtek), 1).Chipset);
        Assert.Equal("Broadcom, Qualcomm Atheros", BeaconIeParser.Parse(Concat(broadcom, atheros), 1).Chipset);
    }

    [Fact]
    public void Chipset_IsNotGuessedFromSharedOrStandardElements()
    {
        // Epigram's pre-standard 802.11n element is sent by several makers'
        // radios; WMM and WPS are Microsoft-prefixed on every AP.
        var wmm = Ie(221, 0x00, 0x50, 0xF2, 0x02, 1, 1);
        var info = BeaconIeParser.Parse(Concat(EpigramHt, wmm, WpsIe(WpsVersion10)), 1);
        Assert.Null(info.Chipset);
    }

    [Theory]
    [InlineData(0x17, 23)]
    [InlineData(0x57, 23)]    // "partial BSS color" bit does not change the color
    [InlineData(0x96, 0)]     // disabled: reported as 0 whatever color is configured
    [InlineData(0x80, 0)]
    public void HeOperation_GivesBssColor(int colorInfo, int expected) =>
        Assert.Equal(expected, BeaconIeParser.Parse(Ie(255, 36, 0, 0, 0, (byte)colorInfo, 0xFC, 0xFF), 1).BssColor);

    [Fact]
    public void RepeatedElements_TheFirstOneWins()
    {
        // Windows appends the probe response's elements that differ from the beacon's.
        var ies = Concat(Ie(11, 3, 0, 51, 0, 0), Ie(42, 0x02), Ie(11, 9, 0, 204, 0, 0), Ie(42, 0x00));
        var info = BeaconIeParser.Parse(ies, 1);
        Assert.Equal(3, info.Stations);
        Assert.Equal(20, info.ChannelBusyPercent);
        Assert.Equal("on", info.LegacyProtection);
    }

    // ----- channel width / center ------------------------------------------

    [Fact]
    public void HtOperation_SecondaryAbove_Gives40MhzCenterPlus2()
    {
        var htOp = Ie(61, /*primary*/ 6, /*info: offset=1|wide=0x04*/ 0x05, 0, 0, 0);
        var info = BeaconIeParser.Parse(htOp, 6);
        Assert.Equal(40, info.WidthMhz);
        Assert.Equal(8, info.CenterChannel);
    }

    [Fact]
    public void HtOperation_SecondaryBelow_Gives40MhzCenterMinus2()
    {
        var htOp = Ie(61, 13, /*offset=3|wide*/ 0x07, 0, 0, 0);
        var info = BeaconIeParser.Parse(htOp, 13);
        Assert.Equal(40, info.WidthMhz);
        Assert.Equal(11, info.CenterChannel);
    }

    [Fact]
    public void VhtOperation_80Mhz_UsesSegment0Center()
    {
        var vhtOp = Ie(192, /*cw*/ 1, /*seg0*/ 42, /*seg1*/ 0);
        var info = BeaconIeParser.Parse(vhtOp, 36);
        Assert.Equal(80, info.WidthMhz);
        Assert.Equal(42, info.CenterChannel);
    }

    [Fact]
    public void VhtOperation_160Mhz_Segment1EightApart_UsesSegment1Center()
    {
        var vhtOp = Ie(192, 1, 42, 50);
        var info = BeaconIeParser.Parse(vhtOp, 36);
        Assert.Equal(160, info.WidthMhz);
        Assert.Equal(50, info.CenterChannel);
    }

    [Fact]
    public void VhtOverridesHtOperation_RegardlessOfOrder()
    {
        var htOp = Ie(61, 36, 0x05, 0, 0, 0);
        var vhtOp = Ie(192, 1, 42, 0);
        foreach (var ies in new[] { Concat(htOp, vhtOp), Concat(vhtOp, htOp) })
        {
            var info = BeaconIeParser.Parse(ies, 36);
            Assert.Equal(80, info.WidthMhz);
            Assert.Equal(42, info.CenterChannel);
        }
    }

    [Fact]
    public void EhtOperation_320Mhz_OverridesVht_AndUsesCcfs1()
    {
        var vhtOp = Ie(192, 1, 42, 0);
        // ext 106: params bit0 = op info present; MCS(4); control=4 (320); ccfs0; ccfs1.
        var ehtOp = Ie(255, 106, 0x01, 0, 0, 0, 0, /*control*/ 4, /*ccfs0*/ 47, /*ccfs1*/ 63);
        var info = BeaconIeParser.Parse(Concat(vhtOp, ehtOp), 37);
        Assert.Equal(320, info.WidthMhz);
        Assert.Equal(63, info.CenterChannel);
    }

    [Fact]
    public void HeOperation_6GhzInfo_Gives160Mhz()
    {
        // ext 36: params(3) with bit17 (6 GHz info present) = byte3 bit1;
        // color(1), mcs(2); then 6 GHz info: primary, control(cw=3), seg0, seg1, minrate.
        var heOp = Ie(255, 36, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00,
            /*primary*/ 37, /*control cw=3*/ 0x03, /*seg0*/ 39, /*seg1*/ 47, /*minrate*/ 0);
        var info = BeaconIeParser.Parse(heOp, 37);
        Assert.Equal(160, info.WidthMhz);
        Assert.Equal(47, info.CenterChannel);
    }

    // ----- capabilities / standards flags ----------------------------------

    [Fact]
    public void CapabilityElements_SetGenerationFlags()
    {
        var ies = Concat(
            Ie(45, 0, 0, 0, 0xFF, 0, 0, 0),  // HT caps
            Ie(191, 0, 0, 0, 0, 0xFA, 0xFF), // VHT caps
            Ie(255, 35, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0xFA, 0xFF), // HE caps
            Ie(255, 108, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2, 2, 2)); // EHT caps
        var info = BeaconIeParser.Parse(ies, 1);
        Assert.True(info.Ht);
        Assert.True(info.Vht);
        Assert.True(info.He);
        Assert.True(info.Eht);
    }

    // ----- max rate ---------------------------------------------------------

    [Fact]
    public void HtCaps_TwoStreams_ShortGi_40Mhz_Gives300Mbps()
    {
        var htCaps = Ie(45, /*SGI20|SGI40*/ 0x60, 0, 0, /*mcs 0-7*/ 0xFF, /*mcs 8-15*/ 0xFF, 0, 0);
        var htOp = Ie(61, 6, 0x05, 0, 0, 0); // 40 MHz
        var info = BeaconIeParser.Parse(Concat(htCaps, htOp), 6);
        Assert.Equal(300, info.MaxRateMbps, 1);
    }

    [Fact]
    public void VhtCaps_TwoStreamsMcs9_ShortGi80_Gives866Mbps()
    {
        // RX MCS map: nss1=2 (MCS0-9), nss2=2, rest unsupported -> 0xFFFA.
        var vhtCaps = Ie(191, /*SGI80*/ 0x20, 0, 0, 0, 0xFA, 0xFF);
        var vhtOp = Ie(192, 1, 42, 0); // 80 MHz
        var info = BeaconIeParser.Parse(Concat(vhtCaps, vhtOp), 36);
        Assert.Equal(866.7, info.MaxRateMbps, 1);
    }

    [Fact]
    public void HeCaps_TwoStreamsMcs11_80Mhz_Gives1201Mbps()
    {
        var heCaps = Ie(255, 35, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            /*rx map nss1..2 = MCS0-11*/ 0xFA, 0xFF);
        var vhtOp = Ie(192, 1, 42, 0); // 80 MHz
        var info = BeaconIeParser.Parse(Concat(heCaps, vhtOp), 36);
        Assert.Equal(1201, info.MaxRateMbps, 0);
    }

    [Fact]
    public void EhtCaps_TwoStreamsMcs13_BeatsHeRate()
    {
        var heCaps = Ie(255, 35, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0xFA, 0xFF);
        var ehtCaps = Ie(255, 108, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, /*mcs0-9*/ 2, /*10-11*/ 2, /*12-13*/ 2);
        var vhtOp = Ie(192, 1, 42, 0); // 80 MHz
        var info = BeaconIeParser.Parse(Concat(heCaps, ehtCaps, vhtOp), 36);
        Assert.Equal(1441.2, info.MaxRateMbps, 1); // MCS13 x 2SS x 80 MHz
    }

    // ----- robustness --------------------------------------------------------

    [Fact]
    public void TruncatedAndMalformedIes_DoNotThrow()
    {
        // Length byte exceeding the buffer, dangling header, zero-length IEs.
        var cases = new[]
        {
            new byte[] { 45 },
            new byte[] { 45, 200, 1, 2, 3 },
            new byte[] { 221, 4, 0x00, 0x50 },
            new byte[] { 255, 0 },
            new byte[] { 0, 0, 0, 0 },
            // WPS attributes: a header cut short, and a model name claiming
            // 64 bytes with one present.
            new byte[] { 221, 6, 0x00, 0x50, 0xF2, 0x04, 0x10, 0x23 },
            new byte[] { 221, 9, 0x00, 0x50, 0xF2, 0x04, 0x10, 0x23, 0x00, 0x40, 0x41 },
            // The small status elements, each shorter than its fixed part.
            new byte[] { 5, 1, 0 },
            new byte[] { 7, 1, 0x42 },
            new byte[] { 11, 2, 1, 0 },
            new byte[] { 35, 0 },
            new byte[] { 42, 0 },
            new byte[] { 48, 1, 1 },
            new byte[] { 127, 2, 0xFF, 0xFF },
            new byte[] { 221, 2, 0x00, 0x0C },
            new byte[] { 255, 3, 36, 0, 0 },
            // RSN claiming 65535 pairwise suites it does not carry.
            new byte[] { 48, 9, 1, 0, 0x00, 0x0F, 0xAC, 4, 0xFF, 0xFF, 0 },
        };
        foreach (var ies in cases)
        {
            var info = BeaconIeParser.Parse(ies, 11);
            Assert.Equal(11, info.CenterChannel);
            Assert.Equal(20, info.WidthMhz);
            Assert.Null(info.WpsDevice);
        }
    }
}
