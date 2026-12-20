using System.Text;
using WavyFi.Localization;
using WavyFi.Models;

namespace WavyFi.Analysis;

/// <summary>
/// Scores channel congestion from scan results and produces plain-language
/// recommendations for the user's own network.
/// </summary>
public static class ChannelAdvisor
{
    // Non-overlapping 2.4 GHz channels — the only sensible choices there.
    private static readonly int[] Preferred24 = { 1, 6, 11 };

    // Common 20/40 MHz anchor channels; non-DFS listed first on purpose.
    private static readonly int[] NonDfs5 = { 36, 40, 44, 48, 149, 153, 157, 161, 165 };
    private static readonly int[] Dfs5 = { 52, 56, 60, 64, 100, 104, 108, 112, 116, 120, 124, 128, 132, 136, 140, 144 };

    public static string BuildReport(IReadOnlyList<NetworkEntry> networks)
    {
        if (networks.Count == 0)
            return Loc.T("advice.noData");

        // With several adapters selected the same AP appears once per adapter;
        // congestion must count each physical AP once (strongest reading wins).
        networks = networks
            .GroupBy(n => n.Bssid)
            .Select(g => g.OrderByDescending(n => n.IsConnected).ThenByDescending(n => n.Rssi).First())
            .ToList();

        var sb = new StringBuilder();
        var own = networks.FirstOrDefault(n => n.IsConnected);

        var band24 = networks.Where(n => n.Band == "2.4 GHz").ToList();
        var band5 = networks.Where(n => n.Band == "5 GHz").ToList();
        var band6 = networks.Where(n => n.Band == "6 GHz").ToList();

        sb.AppendLine(Loc.F("advice.environment", band24.Count, band5.Count, band6.Count));
        sb.AppendLine();

        // --- 2.4 GHz ---
        if (band24.Count > 0)
        {
            var best24 = Preferred24
                .OrderBy(ch => Congestion24(band24, ch, own))
                .First();
            sb.AppendLine(Loc.F("advice.best24", best24));
        }

        // --- 5 GHz ---
        if (band5.Count > 0 || band24.Count > 0)
        {
            var best5 = NonDfs5
                .OrderBy(ch => Congestion5(band5, ch, own))
                .First();
            var quietDfs = Dfs5
                .OrderBy(ch => Congestion5(band5, ch, own))
                .First();
            sb.AppendLine(Loc.F("advice.best5", best5));
            if (Congestion5(band5, quietDfs, own) < Congestion5(band5, best5, own))
                sb.AppendLine("       " + Loc.F("advice.dfs", quietDfs)); // aligned under "5 GHz: "
        }

        // --- 6 GHz ---
        if (band6.Count > 0)
            sb.AppendLine(Loc.T("advice.band6"));

        sb.AppendLine();

        // --- Advice about the user's own network ---
        if (own is not null)
        {
            sb.AppendLine(Loc.F("advice.own", own.DisplayName, own.Channel, own.Band, Loc.Value(own.Security)));

            var competitors = networks.Count(n =>
                !IsOwnRouter(n, own) && n.Band == own.Band && ChannelsOverlap(own, n));
            if (competitors > 0)
                sb.AppendLine("  - " + Loc.F("advice.overlap", competitors));
            else
                sb.AppendLine("  - " + Loc.T("advice.noOverlap"));

            if (own.Band == "2.4 GHz" && band5.Count < band24.Count)
                sb.AppendLine("  - " + Loc.T("advice.crowded24"));

            if (own.Security is "Open" or "WEP" or "WPA-Personal")
                sb.AppendLine("  - " + Loc.F("advice.weakSecurity", Loc.Value(own.Security)));

            if (own.Cipher.Contains("TKIP") || own.Cipher.Contains("WEP"))
                sb.AppendLine("  - " + Loc.F("advice.weakCipher", Loc.Value(own.Cipher)));

            if (own.WpsVersion != "-")
                sb.AppendLine("  - " + Loc.F("advice.wps", own.WpsVersion));
        }
        else
        {
            sb.AppendLine(Loc.T("advice.notConnected"));
        }

        return sb.ToString().TrimEnd();
    }

    /// <summary>Weight neighbors by both spectral overlap (using their real
    /// bonded width) and signal strength. A network's energy reaches about
    /// width/10 channel numbers each side of its bonded center.</summary>
    private static double Congestion24(IEnumerable<NetworkEntry> nets, int channel, NetworkEntry? own)
    {
        double score = 0;
        foreach (var n in nets)
        {
            if (own is not null && IsOwnRouter(n, own)) continue;
            double reach = n.ChannelWidthMhz / 10.0 + 3; // their half-width + our half-width
            double overlap = Math.Max(0, 1.0 - Math.Abs(n.CenterChannel - channel) / reach);
            score += overlap * SignalWeight(n.Rssi);
        }
        return score;
    }

    /// <summary>5 GHz: competing when the candidate 20 MHz channel falls
    /// inside the neighbor's bonded span (plus its own half-width).</summary>
    private static double Congestion5(IEnumerable<NetworkEntry> nets, int channel, NetworkEntry? own)
    {
        double score = 0;
        foreach (var n in nets)
        {
            if (own is not null && IsOwnRouter(n, own)) continue;
            if (Math.Abs(n.CenterChannel - channel) <= n.ChannelWidthMhz / 10.0 + 2)
                score += SignalWeight(n.Rssi);
        }
        return score;
    }

    /// <summary>The connected radio itself, or another radio / virtual BSSID
    /// of the same router going by its MAC address (see
    /// <see cref="ApSiblings.SameRouterMac"/>).</summary>
    private static bool IsOwnRouter(NetworkEntry n, NetworkEntry own) =>
        n.Bssid == own.Bssid || ApSiblings.SameRouterMac(n.Bssid, own.Bssid);

    private static bool ChannelsOverlap(NetworkEntry a, NetworkEntry b) =>
        Math.Abs(a.CenterChannel - b.CenterChannel) <
        (a.ChannelWidthMhz + b.ChannelWidthMhz) / 10.0;

    /// <summary>A -50 dBm neighbor matters far more than a -90 dBm one.</summary>
    private static double SignalWeight(int rssi) =>
        Math.Clamp(rssi + 95, 0, 60) / 60.0;
}
