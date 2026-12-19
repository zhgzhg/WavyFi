using WavyFi.Models;

namespace WavyFi.Analysis;

/// <summary>
/// Finds the other radios of a physical device. A dual- or tri-band router
/// shows up as one network row per radio, each with its own BSSID. Two signs
/// tie them together: every radio of a device announces the device's one WPS
/// UUID, and vendors derive the radios' MAC addresses from one another.
/// </summary>
public static class ApSiblings
{
    // The sample value from hostapd's configuration file, which some firmware
    // ships unchanged — on those every unit announces this same UUID.
    private const string HostapdSampleUuid = "12345678-9abc-def0-1234-56789abcdef0";

    /// <summary>A UUID that can tell devices apart: present, not a single
    /// repeated byte (all zeros, all FF) and not a known shipped default.</summary>
    public static bool IsDistinctiveUuid(string uuid)
    {
        if (uuid.Length == 0 || uuid == HostapdSampleUuid) return false;
        var hex = uuid.Replace("-", "");
        if (hex.Length < 4) return false;
        for (int i = 2; i < hex.Length; i++)
            if (hex[i] != hex[i % 2]) return true;
        return false;
    }

    /// <summary>Heuristic: the same physical router's other radios and virtual
    /// BSSIDs share the middle four MAC octets — vendors derive per-radio MACs
    /// by tweaking the first and last octets. A 32-bit match rules out chance,
    /// though not two units off the same production run.</summary>
    public static bool SameRouterMac(string bssidA, string bssidB)
    {
        var a = bssidA.Split(':');
        var b = bssidB.Split(':');
        return a.Length == 6 && b.Length == 6 &&
               a[1] == b[1] && a[2] == b[2] && a[3] == b[3] && a[4] == b[4];
    }

    /// <summary>True when the two entries are radios of one device: they
    /// share a distinctive WPS UUID, or their addresses match as one router's
    /// do — or it is the same BSSID, the one radio heard by another adapter.
    /// Differing UUIDs do not veto an address match: nothing stops firmware
    /// from giving each radio a UUID of its own.</summary>
    public static bool SameDevice(NetworkEntry a, NetworkEntry b) =>
        a.Bssid == b.Bssid ||
        (a.WpsUuid == b.WpsUuid && IsDistinctiveUuid(a.WpsUuid)) ||
        SameRouterMac(a.Bssid, b.Bssid);

    /// <summary>The entries that belong to the same device as any selected
    /// one, leaving out the selected entries themselves.</summary>
    public static HashSet<NetworkEntry> Of(
        IReadOnlyCollection<NetworkEntry> selected, IEnumerable<NetworkEntry> all)
    {
        var siblings = new HashSet<NetworkEntry>();
        if (selected.Count == 0) return siblings;

        foreach (var entry in all)
        {
            if (selected.Contains(entry)) continue;
            foreach (var s in selected)
            {
                if (SameDevice(s, entry))
                {
                    siblings.Add(entry);
                    break;
                }
            }
        }
        return siblings;
    }
}
