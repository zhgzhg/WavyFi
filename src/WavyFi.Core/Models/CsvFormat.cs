using WavyFi.Localization;

namespace WavyFi.Models;

public static class CsvFormat
{
    /// <summary>RFC-4180-style field escaping: quote when the value contains
    /// a comma, quote or newline; double embedded quotes.</summary>
    public static string Escape(string value) =>
        value.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0
            ? $"\"{value.Replace("\"", "\"\"")}\""
            : value;

    /// <summary>The columns of the command line's network CSV, as text
    /// keys. Columns are only ever added at the end, so scripts reading the
    /// earlier ones by position keep working; in English the header line is
    /// the one such scripts already know.</summary>
    public static IReadOnlyList<string> NetworkColumns { get; } = new[]
    {
        "col.adapter", "csv.ssid", "col.bssid", "col.rssi", "csv.channel", "col.width", "csv.center",
        "col.freq", "col.band", "col.standards", "col.maxRate", "col.security", "col.cipher", "col.wps",
        "col.vendor", "csv.connected", "col.wpsManufacturer", "col.wpsModel", "col.wpsDeviceName",
        "col.wpsSerial", "col.wpsState", "col.wpsLocked", "col.wpsSetup", "col.wpsMethods",
        "col.wpsDeviceType", "col.wpsBands", "col.wpsUuid", "col.pmf", "col.chipset", "col.country",
        "col.stations", "col.channelBusy", "col.legacyProtection", "col.roaming", "col.txPower",
        "csv.uptime", "col.beaconInterval", "col.dtim", "col.bssColor",
    };

    /// <summary>The columns of the command line's WiFi Direct CSV.</summary>
    public static IReadOnlyList<string> PeerColumns { get; } = new[]
    {
        "col.name", "col.rssi", "col.type", "col.paired", "col.vendor", "col.mac",
    };

    /// <summary>A CSV header line for the given text keys, in the current
    /// language unless another one is named.</summary>
    public static string Header(IEnumerable<string> keys, Catalogue? language = null)
    {
        language ??= Loc.Current;
        return string.Join(",", keys.Select(key => Escape(language.T(key))));
    }
}
