using WavyFi.Analysis;
using WavyFi.Models;

namespace WavyFi.Core.Tests;

public class ApSiblingsTests
{
    private const string RouterUuid = "00000000-0000-1000-0000-b01921317fde";
    private const string OtherUuid = "63041253-1019-2006-1228-d82918706718";

    private static NetworkEntry Entry(string bssid, string uuid = "", Guid adapter = default) =>
        new(new WifiNetwork { Bssid = bssid, WpsUuid = uuid, AdapterGuid = adapter }, DateTime.Now);

    [Fact]
    public void RadiosAnnouncingOneUuid_AreSiblings()
    {
        // The addresses have nothing in common: the UUID alone links them.
        var radio24 = Entry("B0:19:21:31:7F:DE", RouterUuid);
        var radio5 = Entry("1C:3B:F3:A0:52:74", RouterUuid);
        var neighbour = Entry("D8:29:18:70:67:18", OtherUuid);
        var noWps = Entry("50:C7:BF:07:11:B3");
        var all = new[] { radio24, radio5, neighbour, noWps };

        var siblings = ApSiblings.Of(new[] { radio24 }, all);

        Assert.Equal(new[] { radio5 }, siblings);
    }

    [Fact]
    public void SelectedEntries_AreNotTheirOwnSiblings()
    {
        var radio24 = Entry("B0:19:21:31:7F:DE", RouterUuid);
        var radio5 = Entry("B0:19:21:31:7F:E0", RouterUuid);

        Assert.Empty(ApSiblings.Of(new[] { radio24, radio5 }, new[] { radio24, radio5 }));
    }

    [Fact]
    public void SeveralSelections_CollectTheSiblingsOfEach()
    {
        var a1 = Entry("B0:19:21:31:7F:DE", RouterUuid);
        var a2 = Entry("B0:19:21:31:7F:E0", RouterUuid);
        var b1 = Entry("D8:29:18:70:67:18", OtherUuid);
        var b2 = Entry("D8:29:18:70:67:1C", OtherUuid);
        var loner = Entry("E4:FB:5D:E8:5C:AC");

        var siblings = ApSiblings.Of(new[] { a1, b1 }, new[] { a1, a2, b1, b2, loner });

        Assert.Equal(2, siblings.Count);
        Assert.Contains(a2, siblings);
        Assert.Contains(b2, siblings);
    }

    [Fact]
    public void NothingSelected_NoSiblings() =>
        Assert.Empty(ApSiblings.Of(Array.Empty<NetworkEntry>(), new[] { Entry("B0:19:21:31:7F:DE", RouterUuid) }));

    [Fact]
    public void RadiosWithMatchingAddresses_AreSiblings_EvenWithWpsOff()
    {
        // One router: 2.4 GHz, 5 GHz, and a virtual BSSID with the
        // locally-administered bit set in the first octet.
        var radio24 = Entry("50:C7:BF:07:11:B3");
        var radio5 = Entry("50:C7:BF:07:11:B5");
        var virtualBss = Entry("62:C7:BF:07:11:B5");
        var sameVendor = Entry("50:C7:BF:9A:42:10");   // only the vendor prefix in common

        var siblings = ApSiblings.Of(new[] { radio24 }, new[] { radio24, radio5, virtualBss, sameVendor });

        Assert.Equal(2, siblings.Count);
        Assert.Contains(radio5, siblings);
        Assert.Contains(virtualBss, siblings);
    }

    [Fact]
    public void UnrelatedAddressesWithoutAUuid_AreNotGroupedTogether()
    {
        // Two boxes of one model, a few thousand serial numbers apart.
        var a = Entry("D8:29:18:70:67:18");
        var b = Entry("D8:29:18:70:92:F8");

        Assert.Empty(ApSiblings.Of(new[] { a }, new[] { a, b }));
    }

    [Fact]
    public void MatchingAddresses_LinkRadiosThatAnnounceDifferentUuids()
    {
        // Firmware is free to give each radio a UUID of its own.
        var radio24 = Entry("D4:61:95:5A:04:A7", "41201380-b6ac-1c0e-8601-d461955a04a7");
        var radio5 = Entry("D4:61:95:5A:04:A8", "41201380-b6ac-1c0e-8601-d461955a04a8");

        Assert.Equal(new[] { radio5 }, ApSiblings.Of(new[] { radio24 }, new[] { radio24, radio5 }));
    }

    [Theory]
    [InlineData("50:C7:BF:07:11:B3", "50:C7:BF:07:11:B5", true)]
    [InlineData("50:C7:BF:07:11:B5", "62:C7:BF:07:11:B5", true)]    // first octet tweaked
    [InlineData("50:C7:BF:07:11:B3", "50:C7:BF:07:12:B3", false)]   // fifth octet differs
    [InlineData("50:C7:BF:07:11:B3", "50:C8:BF:07:11:B3", false)]
    [InlineData("50:C7:BF:07:11:B3", "", false)]
    [InlineData("not a mac", "not a mac", false)]
    public void SameRouterMac_ComparesTheMiddleFourOctets(string a, string b, bool expected) =>
        Assert.Equal(expected, ApSiblings.SameRouterMac(a, b));

    [Fact]
    public void TheSameRadioHeardByAnotherAdapter_IsASibling()
    {
        // One row per adapter; the second adapter has not caught the UUID yet.
        var onFirst = Entry("B0:19:21:31:7F:DE", RouterUuid, Guid.NewGuid());
        var onSecond = Entry("B0:19:21:31:7F:DE", "", Guid.NewGuid());

        Assert.Equal(new[] { onSecond }, ApSiblings.Of(new[] { onFirst }, new[] { onFirst, onSecond }));
    }

    [Theory]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    [InlineData("ffffffff-ffff-ffff-ffff-ffffffffffff")]
    [InlineData("12345678-9abc-def0-1234-56789abcdef0")]   // hostapd's sample, shipped unchanged by some firmware
    public void UuidsThatManyDevicesShare_DoNotGroup(string uuid)
    {
        var a = Entry("B0:19:21:31:7F:DE", uuid);
        var b = Entry("D8:29:18:70:67:18", uuid);

        Assert.False(ApSiblings.IsDistinctiveUuid(uuid));
        Assert.Empty(ApSiblings.Of(new[] { a }, new[] { a, b }));
    }

    [Theory]
    [InlineData(RouterUuid, true)]
    [InlineData("12345678-9abc-def0-1234-d844898660c6", true)]   // sample prefix, the unit's own MAC at the end
    [InlineData("", false)]
    public void IsDistinctiveUuid(string uuid, bool expected) =>
        Assert.Equal(expected, ApSiblings.IsDistinctiveUuid(uuid));
}
