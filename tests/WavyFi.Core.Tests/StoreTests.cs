using WavyFi.Models;
using WavyFi.WifiDirect;

namespace WavyFi.Core.Tests;

public class NetworkStoreTests
{
    private static WifiNetwork Net(string bssid, int rssi, Guid adapter = default) => new()
    {
        Ssid = "X",
        Bssid = bssid,
        Rssi = rssi,
        Band = "2.4 GHz",
        Channel = 6,
        CenterChannel = 6,
        AdapterGuid = adapter,
    };

    [Fact]
    public void SameBssid_UpdatesInPlace()
    {
        var store = new NetworkStore();
        var t = DateTime.Now;
        store.ApplyScan(new[] { Net("AA:BB:CC:00:00:01", -50) }, t);
        store.ApplyScan(new[] { Net("AA:BB:CC:00:00:01", -60) }, t.AddSeconds(5));

        var entry = Assert.Single(store.Entries);
        Assert.Equal(-60, entry.Rssi);
        Assert.Equal(2, entry.History.Count);
    }

    [Fact]
    public void DuplicateKeysInOneScan_DoNotPoisonTheStore()
    {
        var store = new NetworkStore();
        var t = DateTime.Now;
        var dup = new[] { Net("AA:BB:CC:00:00:01", -50), Net("AA:BB:CC:00:00:01", -55) };
        store.ApplyScan(dup, t);
        store.ApplyScan(dup, t.AddSeconds(5)); // second pass must not throw

        Assert.Single(store.Entries);
    }

    [Fact]
    public void SameBssidOnTwoAdapters_KeepsSeparateRows()
    {
        var store = new NetworkStore();
        var t = DateTime.Now;
        store.ApplyScan(new[]
        {
            Net("AA:BB:CC:00:00:01", -50, Guid.NewGuid()),
            Net("AA:BB:CC:00:00:01", -60, Guid.NewGuid()),
        }, t);

        Assert.Equal(2, store.Entries.Count);
    }

    [Fact]
    public void WpsDescription_SurvivesScansThatLackIt_AndIsReplacedAsASet()
    {
        const string bssid = "AA:BB:CC:00:00:01";
        var store = new NetworkStore();
        var t = DateTime.Now;

        // First scan catches the probe response, the second only the beacon.
        store.ApplyScan(new[]
        {
            new WifiNetwork
            {
                Bssid = bssid, WpsManufacturer = "TP-Link", WpsModel = "Archer C20 (5.0)",
                WpsDeviceName = "Wireless Router Archer C20", WpsSerialNumber = "1.0",
            },
        }, t);
        store.ApplyScan(new[] { Net(bssid, -60) }, t.AddSeconds(5));

        var entry = Assert.Single(store.Entries);
        Assert.Equal("TP-Link", entry.WpsManufacturer);
        Assert.Equal("Archer C20 (5.0)", entry.WpsModel);
        Assert.Equal("Wireless Router Archer C20", entry.WpsDeviceName);
        Assert.Equal("1.0", entry.WpsSerialNumber);

        // A new description replaces every field, including ones it leaves empty.
        store.ApplyScan(new[] { new WifiNetwork { Bssid = bssid, WpsModel = "RTL8671" } }, t.AddSeconds(10));
        Assert.Equal("RTL8671", entry.WpsModel);
        Assert.Equal("", entry.WpsManufacturer);
        Assert.Equal("", entry.WpsDeviceName);
        Assert.Equal("", entry.WpsSerialNumber);
    }

    [Fact]
    public void DeviceFacts_AreRememberedPerField_WhileStatusFollowsTheLatestScan()
    {
        const string bssid = "AA:BB:CC:00:00:01";
        const string uuid = "00000000-0000-1000-0000-b01921317fde";
        var store = new NetworkStore();
        var t = DateTime.Now;

        // A reading with the beacon and the probe response...
        store.ApplyScan(new[]
        {
            new WifiNetwork
            {
                Bssid = bssid, WpsVersion = "2.0", WpsState = "configured", WpsLocked = "yes", WpsSetup = "no",
                WpsMethods = "push button", WpsDeviceType = "Access point", WpsUuid = uuid,
                DtimPeriod = 3, Stations = 4, ChannelBusyPercent = 20, Chipset = "MediaTek",
            },
        }, t);
        // ...then one that caught only the probe response, with the lock lifted.
        store.ApplyScan(new[]
        {
            new WifiNetwork
            {
                Bssid = bssid, WpsVersion = "2.0", WpsState = "configured", WpsLocked = "no", WpsSetup = "no",
                WpsBands = "2.4 + 5 GHz",
            },
        }, t.AddSeconds(5));

        var entry = Assert.Single(store.Entries);
        // Facts about the device stay, and each is kept on its own.
        Assert.Equal("push button", entry.WpsMethods);
        Assert.Equal("Access point", entry.WpsDeviceType);
        Assert.Equal(uuid, entry.WpsUuid);
        Assert.Equal("2.4 + 5 GHz", entry.WpsBands);
        Assert.Equal(3, entry.DtimPeriod);
        // What the AP reports about its current state follows the latest scan.
        Assert.Equal("no", entry.WpsLocked);
        Assert.Null(entry.Stations);
        Assert.Null(entry.ChannelBusyPercent);
        Assert.Equal("", entry.Chipset);
    }

    [Fact]
    public void UptimeAndBssColor_HaveDisplayTexts()
    {
        var t = DateTime.Now;
        var entry = new NetworkEntry(new WifiNetwork { Bssid = "AA:BB:CC:00:00:01" }, t);
        Assert.Equal("", entry.UptimeText);
        Assert.Equal("", entry.BssColorText);

        var changed = new List<string?>();
        entry.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        entry.UpdateFrom(new WifiNetwork { Bssid = entry.Bssid, UptimeSeconds = 708_480, BssColor = 23 }, t);
        Assert.Equal("8.2d", entry.UptimeText);
        Assert.Equal("23", entry.BssColorText);
        // The grid binds to the texts, so they must announce their changes.
        Assert.Contains(nameof(NetworkEntry.UptimeText), changed);
        Assert.Contains(nameof(NetworkEntry.BssColorText), changed);

        entry.UpdateFrom(new WifiNetwork { Bssid = entry.Bssid, BssColor = 0 }, t);
        Assert.Equal("off", entry.BssColorText);
        Assert.Equal("", entry.UptimeText);
    }

    [Fact]
    public void UnseenEntries_GoStaleThenExpire()
    {
        var store = new NetworkStore();
        var t = DateTime.Now;
        store.ApplyScan(new[] { Net("AA:BB:CC:00:00:01", -50) }, t);

        store.ApplyScan(Array.Empty<WifiNetwork>(), t.AddSeconds(30));
        Assert.True(Assert.Single(store.Entries).IsStale);

        store.ApplyScan(Array.Empty<WifiNetwork>(), t.AddSeconds(121));
        Assert.Empty(store.Entries);
    }
}

public class PeerStoreTests
{
    private static WifiDirectPeer Peer(string id, int? rssi, DateTime seen) =>
        new(id, "Phone", false, "AA:BB:CC:DD:EE:FF", rssi, "Phone", "", seen);

    [Fact]
    public void ApplyMergesByIdAndRemovesAbsent()
    {
        var store = new PeerStore();
        var t = DateTime.Now;
        store.Apply(new[] { Peer("a", -50, t), Peer("b", null, t) }, t);
        Assert.Equal(2, store.Entries.Count);

        store.Apply(new[] { Peer("a", -55, t.AddSeconds(10)) }, t.AddSeconds(10));
        var remaining = Assert.Single(store.Entries);
        Assert.Equal("a", remaining.Id);
        Assert.Equal(-55, remaining.SignalDbm);
    }

    [Fact]
    public void SignalReadings_AccumulateAsSparseHistory()
    {
        var store = new PeerStore();
        var t = DateTime.Now;
        store.Apply(new[] { Peer("a", -50, t) }, t);
        store.Apply(new[] { Peer("a", -52, t.AddSeconds(15)) }, t.AddSeconds(15));
        store.Apply(new[] { Peer("a", null, t.AddSeconds(30)) }, t.AddSeconds(30)); // no reading

        Assert.Equal(2, Assert.Single(store.Entries).History.Count);
    }
}
