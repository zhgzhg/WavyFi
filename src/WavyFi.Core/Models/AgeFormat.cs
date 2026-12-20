using System.Globalization;
using WavyFi.Localization;

namespace WavyFi.Models;

public static class AgeFormat
{
    /// <summary>Compact age: "42s", "1.5m", "2.3h" (invariant decimal point
    /// so the values stay CSV-friendly). The unit letters follow the
    /// interface language.</summary>
    public static string Short(int seconds) => seconds switch
    {
        < 60 => seconds.ToString(CultureInfo.InvariantCulture) + Loc.T("unit.s"),
        < 3600 => (seconds / 60.0).ToString("0.#", CultureInfo.InvariantCulture) + Loc.T("unit.m"),
        _ => (seconds / 3600.0).ToString("0.#", CultureInfo.InvariantCulture) + Loc.T("unit.h"),
    };

    /// <summary>Like <see cref="Short"/>, continuing into days for how long
    /// an access point has been running: "45s", "1.5m", "4.2h", "8.2d".</summary>
    public static string Uptime(long seconds) => seconds switch
    {
        < 86400 => Short((int)Math.Max(seconds, 0)),
        _ => (seconds / 86400.0).ToString("0.#", CultureInfo.InvariantCulture) + Loc.T("unit.d"),
    };
}
