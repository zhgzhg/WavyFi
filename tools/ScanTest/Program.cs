using WavyFi.Analysis;
using WavyFi.Models;
using WavyFi.Wlan;

using var scanner = new WifiScanner();
var all = scanner.EnumerateAdapters();
scanner.SelectAdapters(all); // harness exercises every adapter
foreach (var a in all)
    Console.WriteLine($"Adapter [{a.Index}]: {a.Description}");

var stopwatch = System.Diagnostics.Stopwatch.StartNew();
// RunContinuationsAsynchronously is required: otherwise the rest of Main
// (including scanner.Dispose) runs on the native wlanapi callback thread,
// and WlanCloseHandle deadlocks waiting for that callback to return.
var scanDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
scanner.ScanCompleted += _ =>
{
    Console.WriteLine($"Scan-complete notification after {stopwatch.ElapsedMilliseconds} ms");
    scanDone.TrySetResult();
};

scanner.TriggerScan();
if (await Task.WhenAny(scanDone.Task, Task.Delay(8000)) != scanDone.Task)
    Console.WriteLine("No scan-complete notification within 8 s (reading cache anyway)");

var networks = scanner.GetNetworks();
Console.WriteLine($"Found {networks.Count} BSS entries:\n");
foreach (var n in networks)
{
    Console.WriteLine($"[{n.AdapterIndex}] {n.DisplayName,-28} {n.Bssid}  {n.Rssi,4} dBm  ch {n.Channel,3} {n.ChannelWidthMhz,3}MHz@{n.CenterChannel,-3}  {n.Band,-7} {n.Standards,-12} max {n.MaxRateMbps,6:0.#} Mbps  {n.Vendor}{(n.IsConnected ? " [connected]" : "")}");
    // The AP's WPS self-description rides on probe responses only, so it
    // shows for some networks and comes and goes between runs.
    if (n.WpsManufacturer.Length + n.WpsModel.Length + n.WpsDeviceName.Length + n.WpsSerialNumber.Length > 0)
        Console.WriteLine($"      WPS {n.WpsVersion}: manufacturer \"{n.WpsManufacturer}\", model \"{n.WpsModel}\", device name \"{n.WpsDeviceName}\", serial \"{n.WpsSerialNumber}\"");
    if (n.WpsVersion != "-")
        Console.WriteLine($"      WPS status: {n.WpsState}, locked {n.WpsLocked}, setup active {n.WpsSetup}" +
                          Show(", methods ", n.WpsMethods) + Show(", type ", n.WpsDeviceType) +
                          Show(", bands ", n.WpsBands) + Show(", UUID ", n.WpsUuid));
    // Everything else the AP reports about itself; what it leaves out is skipped.
    var details = new[]
    {
        Show("chipset ", n.Chipset), Show("country ", n.Country), Show("stations ", n.Stations),
        Show("channel busy ", n.ChannelBusyPercent, "%"), Show("legacy protection ", n.LegacyProtection),
        Show("PMF ", n.Pmf), Show("roaming ", n.RoamingAids), Show("tx power ", n.TxPowerDbm, " dBm"),
        Show("up ", n.UptimeSeconds is long up ? AgeFormat.Uptime(up) : ""),
        Show("beacon every ", n.BeaconIntervalTu, " TU"), Show("DTIM ", n.DtimPeriod),
        Show("BSS color ", n.BssColor is 0 ? "off" : n.BssColor?.ToString() ?? ""),
    }.Where(d => d.Length > 0);
    Console.WriteLine($"      {string.Join(", ", details)}");
}

static string Show(string label, object? value, string unit = "") =>
    value is null or "" ? "" : $"{label}{value}{unit}";

Console.WriteLine("\n--- Recommendations ---");
var entries = networks.Select(n => new NetworkEntry(n, DateTime.Now)).ToList();
Console.WriteLine(ChannelAdvisor.BuildReport(entries));
