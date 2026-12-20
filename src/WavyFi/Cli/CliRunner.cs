using System.Globalization;
using System.Runtime.InteropServices;
using WavyFi.Analysis;
using WavyFi.Localization;
using WavyFi.Models;
using WavyFi.WifiDirect;
using WavyFi.Wlan;

namespace WavyFi.Cli;

/// <summary>
/// Console mode: WavyFi.exe with any arguments scans from the terminal
/// instead of opening the window. The exe is a GUI-subsystem binary, so it
/// attaches to the parent terminal's console for output. Output that the
/// caller redirected to a file or a pipe keeps going there: see
/// <see cref="AttachToConsole"/>.
/// </summary>
internal static class CliRunner
{
    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int dwProcessId);

    [DllImport("kernel32.dll")]
    private static extern bool AllocConsole();

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetStdHandle(int nStdHandle);

    [DllImport("kernel32.dll")]
    private static extern bool SetStdHandle(int nStdHandle, IntPtr hHandle);

    [DllImport("kernel32.dll")]
    private static extern uint GetFileType(IntPtr hFile);

    [DllImport("kernel32.dll")]
    private static extern bool GetConsoleMode(IntPtr hConsoleHandle, out uint lpMode);

    [DllImport("kernel32.dll")]
    private static extern bool WriteConsoleInput(
        IntPtr hConsoleInput, InputRecord[] lpBuffer, uint nLength, out uint lpNumberOfEventsWritten);

    [StructLayout(LayoutKind.Explicit)]
    private struct InputRecord
    {
        [FieldOffset(0)] public ushort EventType;
        [FieldOffset(4)] public KeyEventRecord KeyEvent;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyEventRecord
    {
        public int KeyDown;
        public ushort RepeatCount;
        public ushort VirtualKeyCode;
        public ushort VirtualScanCode;
        public ushort UnicodeChar;
        public uint ControlKeyState;
    }

    private const int AttachParentProcess = -1;
    private const int StdInputHandle = -10;
    private const int StdOutputHandle = -11;
    private const int StdErrorHandle = -12;
    private const uint FileTypeUnknown = 0;
    private const uint FileTypeChar = 2;

    private static bool _attachedToParent;

    private enum Mode { Scan, P2p }

    private sealed class Options
    {
        public Mode Mode = Mode.Scan;
        public string Adapters = "";      // "", "all", or "0,1"
        public bool ListAdapters;
        public string? Band;              // "2.4", "5", "6"
        public string Search = "";
        public int? MinSignal;
        public bool Csv;
        public bool Advise;
        public int? WatchSeconds;
        public int? TimeoutSeconds;
        public bool Help;
        public bool Version;
        public List<(string Column, bool Desc)> SortSpecs = new();
    }

    /// <summary>Sortable network columns. String keys sort case-insensitively;
    /// band sorts by frequency so 2.4 &lt; 5 &lt; 6.</summary>
    private static readonly Dictionary<string, Func<WifiNetwork, IComparable>> NetworkSortKeys = new()
    {
        ["ssid"] = n => (string.IsNullOrEmpty(n.Ssid) ? "(hidden)" : n.Ssid).ToUpperInvariant(),
        ["bssid"] = n => n.Bssid,
        ["adapter"] = n => n.AdapterIndex,
        ["rssi"] = n => n.Rssi,
        ["signal"] = n => n.SignalPercent,
        ["channel"] = n => n.Channel,
        ["ch"] = n => n.Channel,
        ["width"] = n => n.ChannelWidthMhz,
        ["freq"] = n => n.FrequencyMhz,
        ["band"] = n => n.FrequencyMhz,
        ["standards"] = n => n.Standards,
        ["802.11"] = n => n.Standards,
        ["maxrate"] = n => n.MaxRateMbps,
        ["rate"] = n => n.MaxRateMbps,
        ["security"] = n => n.Security,
        ["cipher"] = n => n.Cipher,
        ["wps"] = n => n.WpsVersion,
        ["vendor"] = n => n.Vendor.ToUpperInvariant(),
        ["connected"] = n => n.IsConnected,
    };

    private static readonly Dictionary<string, Func<WifiDirectPeer, IComparable>> PeerSortKeys = new()
    {
        ["name"] = p => p.Name.ToUpperInvariant(),
        ["rssi"] = p => p.SignalDbm ?? int.MinValue,
        ["type"] = p => p.DeviceType,
        ["paired"] = p => p.IsPaired,
        ["vendor"] = p => p.Vendor.ToUpperInvariant(),
        ["mac"] = p => p.Address,
    };

    /// <summary>Attaches to the terminal that started us, or opens a console
    /// when there is none. Attaching replaces all three standard handles with
    /// the console's own unless the caller passed them explicitly
    /// (STARTF_USESTDHANDLES). cmd does not — it lets the child inherit them
    /// — so there "> file", "2>nul" and "| more" all ended up on the
    /// screen. The handles we were started with are therefore put back
    /// wherever they lead somewhere other than a console. Must run before
    /// anything touches <see cref="Console"/>, which reads the handles once.</summary>
    private static void AttachToConsole()
    {
        int[] ids = { StdInputHandle, StdOutputHandle, StdErrorHandle };
        var given = Array.ConvertAll(ids, GetStdHandle);

        _attachedToParent = AttachConsole(AttachParentProcess);
        if (!_attachedToParent)
            AllocConsole();

        for (int i = 0; i < ids.Length; i++)
        {
            if (IsRedirection(given[i]))
                SetStdHandle(ids[i], given[i]);
        }
    }

    /// <summary>A file, a pipe, or a device such as NUL: anything usable
    /// that is not a console. Asked after attaching, when a console handle
    /// we inherited answers as one.</summary>
    private static bool IsRedirection(IntPtr handle)
    {
        if (handle == IntPtr.Zero || handle == new IntPtr(-1)) return false;
        return GetFileType(handle) switch
        {
            FileTypeUnknown => false,                        // closed or never set
            FileTypeChar => !GetConsoleMode(handle, out _),  // NUL yes, a console no
            _ => true,                                       // disk file or pipe
        };
    }

    public static int Run(string[] args)
    {
        AttachToConsole();
        try
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8; // SSIDs can be non-ASCII
        }
        catch { /* redirected or legacy console — keep its default */ }
        Console.WriteLine();

        try
        {
            return RunCore(args);
        }
        finally
        {
            ReleaseParentPrompt();
        }
    }

    /// <summary>Settles the output language before anything is printed, so
    /// even a complaint about another option comes out in it. Without
    /// --lang the language saved by the window applies — except with --csv,
    /// which stays English so scripts get the same columns and values
    /// whatever the user picked. An explicit --lang translates the CSV too.</summary>
    private static void ApplyLanguageOption(string[] args)
    {
        bool csv = false;
        string? requested = null;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i].Equals("--csv", StringComparison.OrdinalIgnoreCase))
                csv = true;
            else if (args[i].Equals("--lang", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                requested = args[i + 1];
        }

        if (Loc.Resolve(requested) is { } code)
            Loc.SetLanguage(code);
        else if (csv)
            Loc.SetLanguage(Loc.DefaultLanguage);
        // A --lang value that is no language is reported by Parse.
    }

    private static int RunCore(string[] args)
    {
        ApplyLanguageOption(args);

        Options opts;
        try
        {
            opts = Parse(args);
            Validate(opts);
        }
        catch (ArgumentException ex)
        {
            Console.Error.WriteLine($"WavyFi: {ex.Message}");
            Console.Error.WriteLine(Loc.T("cli.usageHint"));
            return 2;
        }

        if (opts.Help)
        {
            PrintUsage();
            return 0;
        }

        if (opts.Version)
        {
            Console.WriteLine($"WavyFi v{AppVersion()} - (c) 2026 zhgzhg - https://github.com/zhgzhg/WavyFi");
            return 0;
        }

        try
        {
            return opts.Mode == Mode.P2p ? RunP2p(opts) : RunScan(opts);
        }
        catch (InvalidOperationException ex)
        {
            // Curated scanner failures (Location denied, adapter gone).
            Console.Error.WriteLine($"WavyFi: {ex.Message}");
            return 1;
        }
    }

    // ----- networks ------------------------------------------------------

    private static int RunScan(Options opts)
    {
        using var scanner = new WifiScanner();
        var adapters = scanner.EnumerateAdapters();
        if (adapters.Count == 0)
        {
            Console.Error.WriteLine("WavyFi: " + Loc.T("cli.noAdapters"));
            return 1;
        }

        if (opts.ListAdapters)
        {
            foreach (var a in adapters)
                Console.WriteLine($"[{a.Index}] {a.Description}");
            return 0;
        }

        List<WlanAdapter> selected;
        if (opts.Adapters is "" or "first")
        {
            selected = new List<WlanAdapter> { adapters[0] };
        }
        else if (opts.Adapters == "all")
        {
            selected = adapters.ToList();
        }
        else
        {
            selected = new List<WlanAdapter>();
            foreach (var part in opts.Adapters.Split(','))
            {
                if (!int.TryParse(part.Trim(), out var index) ||
                    adapters.All(a => a.Index != index))
                {
                    Console.Error.WriteLine("WavyFi: " + Loc.F("cli.unknownAdapter", part.Trim()));
                    return 2;
                }
                selected.Add(adapters.First(a => a.Index == index));
            }
        }
        scanner.SelectAdapters(selected);

        if (!opts.Csv)
        {
            foreach (var a in selected)
                Console.WriteLine(Loc.F("cli.scanningOn", a.Index, a.Description));
        }

        do
        {
            var networks = Sweep(scanner, selected.Count, opts.TimeoutSeconds ?? 6);

            var off = scanner.PoweredOffAdapters;
            if (off.Count > 0 && off.Count == scanner.SelectedAdapters.Count)
            {
                Console.Error.WriteLine("WavyFi: " + Loc.T("cli.wifiOff"));
                if (opts.WatchSeconds is null) return 1;
            }
            else if (off.Count > 0)
            {
                Console.Error.WriteLine("WavyFi: " + Loc.F("cli.radioOff", string.Join(", ", off)));
            }

            var filtered = FilterNetworks(networks, opts);

            if (opts.Csv)
                PrintNetworksCsv(filtered);
            else
                PrintNetworksTable(filtered, multiAdapter: selected.Count > 1);

            if (opts.Advise)
            {
                var now = DateTime.Now;
                Console.WriteLine();
                Console.WriteLine(ChannelAdvisor.BuildReport(
                    networks.Select(n => new NetworkEntry(n, now)).ToList()));
            }

            if (opts.WatchSeconds is int interval)
            {
                Console.WriteLine();
                Thread.Sleep(TimeSpan.FromSeconds(interval));
            }
        } while (opts.WatchSeconds is not null);

        return 0;
    }

    /// <summary>Triggers a sweep and waits until every selected adapter
    /// reports scan completion, or the timeout passes.</summary>
    private static IReadOnlyList<WifiNetwork> Sweep(WifiScanner scanner, int adapterCount, int timeoutSeconds)
    {
        var completed = new HashSet<Guid>();
        var allDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        void OnCompleted(Guid guid)
        {
            lock (completed)
            {
                completed.Add(guid);
                if (completed.Count >= adapterCount)
                    allDone.TrySetResult();
            }
        }

        scanner.ScanCompleted += OnCompleted;
        try
        {
            scanner.TriggerScan();
            allDone.Task.Wait(TimeSpan.FromSeconds(timeoutSeconds));
        }
        finally
        {
            scanner.ScanCompleted -= OnCompleted;
        }
        return scanner.GetNetworks();
    }

    private static List<WifiNetwork> FilterNetworks(IReadOnlyList<WifiNetwork> networks, Options opts)
    {
        var result = networks.Where(n =>
            (opts.Band is null || n.Band.StartsWith(opts.Band, StringComparison.Ordinal)) &&
            (opts.MinSignal is not int min || n.Rssi >= min) &&
            (opts.Search.Length == 0 ||
             n.DisplayName.Contains(opts.Search, StringComparison.OrdinalIgnoreCase) ||
             n.Bssid.Contains(opts.Search, StringComparison.OrdinalIgnoreCase) ||
             n.Vendor.Contains(opts.Search, StringComparison.OrdinalIgnoreCase) ||
             n.Chipset.Contains(opts.Search, StringComparison.OrdinalIgnoreCase) ||
             n.WpsManufacturer.Contains(opts.Search, StringComparison.OrdinalIgnoreCase) ||
             n.WpsModel.Contains(opts.Search, StringComparison.OrdinalIgnoreCase) ||
             n.WpsDeviceName.Contains(opts.Search, StringComparison.OrdinalIgnoreCase) ||
             n.WpsSerialNumber.Contains(opts.Search, StringComparison.OrdinalIgnoreCase) ||
             n.WpsUuid.Contains(opts.Search, StringComparison.OrdinalIgnoreCase)));

        if (opts.SortSpecs.Count == 0)
            return result
                .OrderByDescending(n => n.IsConnected)
                .ThenByDescending(n => n.Rssi)
                .ToList();

        IOrderedEnumerable<WifiNetwork>? ordered = null;
        foreach (var (column, desc) in opts.SortSpecs)
        {
            var key = NetworkSortKeys[column];
            ordered = ordered is null
                ? (desc ? result.OrderByDescending(key) : result.OrderBy(key))
                : (desc ? ordered.ThenByDescending(key) : ordered.ThenBy(key));
        }
        return ordered!.ToList();
    }

    private static void PrintNetworksTable(List<WifiNetwork> networks, bool multiAdapter)
    {
        Console.WriteLine();
        if (networks.Count == 0)
        {
            Console.WriteLine(Loc.T("cli.noNetworks"));
            return;
        }

        // The adapter index sits right against the name, as it always has.
        string adapterHeader = Loc.T("cli.col.adapter") + " ";
        int adapterWidth = multiAdapter ? Math.Max(3, TextWidth.Of(adapterHeader)) : 0;
        var table = new TextTable(
            new(Loc.T("col.ssid"), 28), new("BSSID", 17), new("RSSI", 5, Right: true),
            new(Loc.T("cli.col.channel"), 4, Right: true), new("MHz", 4, Right: true),
            new(Loc.T("cli.col.band"), 4), new("802.11", 12),
            new(Loc.T("cli.col.maxRate"), 9, Right: true),
            new(Loc.T("col.security"), 16), new(Loc.T("col.vendor"), 0));
        table.Fit(8, networks.Select(n => Loc.Value(n.Security)));

        Console.WriteLine(TextWidth.Pad(multiAdapter ? adapterHeader : "", adapterWidth) + table.Header());
        foreach (var n in networks)
        {
            string adapter = multiAdapter ? $"[{n.AdapterIndex}]" : "";
            Console.WriteLine(TextWidth.Pad(adapter, adapterWidth) + table.Row(
                TextWidth.Truncate(n.DisplayName, table.Width(0)), n.Bssid,
                n.Rssi.ToString(CultureInfo.InvariantCulture),
                n.Channel.ToString(CultureInfo.InvariantCulture),
                n.ChannelWidthMhz.ToString(CultureInfo.InvariantCulture),
                n.Band.Replace(" GHz", ""), n.Standards,
                n.MaxRateMbps.ToString("0.#", CultureInfo.InvariantCulture),
                Loc.Value(n.Security),
                Loc.Placeholder(n.Vendor) + (n.IsConnected ? "  " + Loc.T("cli.connected") : "")));
        }
        Console.WriteLine();
        Console.WriteLine(Loc.F("cli.networkCount", networks.Count, Clock()));
    }

    private static string Clock() => DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);

    /// <summary>A fixed-width console table. Columns are measured in
    /// terminal cells, and widen to fit a translated header (or, on
    /// request, translated cell words); the last one is left unpadded.</summary>
    private sealed class TextTable
    {
        public sealed record Column(string Header, int MinWidth, bool Right = false);

        private readonly Column[] _columns;
        private readonly int[] _widths;

        public TextTable(params Column[] columns)
        {
            _columns = columns;
            _widths = columns.Select(c => Math.Max(c.MinWidth, TextWidth.Of(c.Header))).ToArray();
        }

        public int Width(int column) => _widths[column];

        /// <summary>Widens a column to its widest cell, for words whose
        /// length depends on the language.</summary>
        public void Fit(int column, IEnumerable<string> cells)
        {
            foreach (var cell in cells)
                _widths[column] = Math.Max(_widths[column], TextWidth.Of(cell));
        }

        public string Header() => Row(_columns.Select(c => c.Header).ToArray());

        public string Row(params string[] cells)
        {
            var parts = new string[cells.Length];
            for (int i = 0; i < cells.Length; i++)
                parts[i] = i == cells.Length - 1 && !_columns[i].Right
                    ? cells[i]
                    : TextWidth.Pad(cells[i], _widths[i], _columns[i].Right);
            return string.Join(" ", parts);
        }
    }

    private static void PrintNetworksCsv(List<WifiNetwork> networks)
    {
        // The column list lives in CsvFormat.NetworkColumns. Uptime is in
        // seconds here (the window shows compact units). Headers and cell
        // words are English unless --lang was given (see
        // ApplyLanguageOption); in English this is the layout scripts know.
        Console.WriteLine(CsvFormat.Header(CsvFormat.NetworkColumns));
        foreach (var n in networks)
        {
            Console.WriteLine(string.Join(",",
                n.AdapterIndex,
                Csv(n.DisplayName),
                n.Bssid, n.Rssi, n.Channel, n.ChannelWidthMhz, n.CenterChannel,
                n.FrequencyMhz, Csv(n.Band.Replace(" GHz", "")), Csv(n.Standards),
                n.MaxRateMbps.ToString("0.#", CultureInfo.InvariantCulture),
                Csv(Loc.Value(n.Security)), Csv(Loc.Value(n.Cipher)), Csv(n.WpsVersion),
                Csv(Loc.Placeholder(n.Vendor)),
                n.IsConnected ? 1 : 0,
                Csv(n.WpsManufacturer), Csv(n.WpsModel), Csv(n.WpsDeviceName), Csv(n.WpsSerialNumber),
                Csv(Loc.Value(n.WpsState)), Csv(Loc.Value(n.WpsLocked)), Csv(Loc.Value(n.WpsSetup)),
                Csv(Loc.Value(n.WpsMethods)), Csv(Loc.Value(n.WpsDeviceType)), n.WpsBands, n.WpsUuid,
                Csv(Loc.Value(n.Pmf)), Csv(n.Chipset), n.Country, Num(n.Stations), Num(n.ChannelBusyPercent),
                Csv(Loc.Value(n.LegacyProtection)), n.RoamingAids, Num(n.TxPowerDbm), Num(n.UptimeSeconds),
                Num(n.BeaconIntervalTu), Num(n.DtimPeriod),
                n.BssColor switch { null => "", 0 => Csv(Loc.Value("off")), var color => Num(color) }));
        }
    }

    /// <summary>A value the AP did not report is an empty CSV field.</summary>
    private static string Num(long? value) =>
        value?.ToString(CultureInfo.InvariantCulture) ?? "";

    // ----- WiFi Direct peers ---------------------------------------------

    private static int RunP2p(Options opts)
    {
        using var watcher = new WifiDirectWatcher();
        var sweepDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        watcher.SweepCompleted += () => sweepDone.TrySetResult();

        if (!opts.Csv)
            Console.WriteLine(Loc.T("cli.discovering"));

        watcher.Start();

        do
        {
            // First iteration waits for a full discovery sweep (or timeout);
            // in watch mode later iterations just snapshot the live watcher.
            sweepDone.Task.Wait(TimeSpan.FromSeconds(opts.TimeoutSeconds ?? 10));

            var peers = FilterPeers(watcher.GetPeers(), opts);
            if (opts.Csv)
                PrintPeersCsv(peers);
            else
                PrintPeersTable(peers);

            if (opts.WatchSeconds is int interval)
            {
                Console.WriteLine();
                Thread.Sleep(TimeSpan.FromSeconds(interval));
            }
        } while (opts.WatchSeconds is not null);

        return 0;
    }

    private static List<WifiDirectPeer> FilterPeers(IReadOnlyList<WifiDirectPeer> peers, Options opts)
    {
        var result = peers.Where(p =>
            (opts.MinSignal is not int min || (p.SignalDbm is int s && s >= min)) &&
            (opts.Search.Length == 0 ||
             p.Name.Contains(opts.Search, StringComparison.OrdinalIgnoreCase) ||
             p.Address.Contains(opts.Search, StringComparison.OrdinalIgnoreCase) ||
             p.Vendor.Contains(opts.Search, StringComparison.OrdinalIgnoreCase) ||
             p.DeviceType.Contains(opts.Search, StringComparison.OrdinalIgnoreCase) ||
             Loc.Value(p.DeviceType).Contains(opts.Search, StringComparison.OrdinalIgnoreCase)));

        if (opts.SortSpecs.Count == 0)
            return result
                .OrderByDescending(p => p.SignalDbm ?? int.MinValue)
                .ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

        IOrderedEnumerable<WifiDirectPeer>? ordered = null;
        foreach (var (column, desc) in opts.SortSpecs)
        {
            var key = PeerSortKeys[column];
            ordered = ordered is null
                ? (desc ? result.OrderByDescending(key) : result.OrderBy(key))
                : (desc ? ordered.ThenByDescending(key) : ordered.ThenBy(key));
        }
        return ordered!.ToList();
    }

    private static void PrintPeersTable(List<WifiDirectPeer> peers)
    {
        Console.WriteLine();
        if (peers.Count == 0)
        {
            Console.WriteLine(Loc.T("cli.noPeers"));
            return;
        }

        var table = new TextTable(
            new(Loc.T("col.name"), 26), new("RSSI", 5, Right: true), new(Loc.T("col.type"), 18),
            new(Loc.T("col.paired"), 6), new(Loc.T("col.vendor"), 30), new("MAC", 0));
        table.Fit(2, peers.Select(p => Loc.Value(p.DeviceType)));
        Console.WriteLine(table.Header());
        foreach (var p in peers)
        {
            Console.WriteLine(table.Row(
                TextWidth.Truncate(Loc.Placeholder(p.Name), table.Width(0)),
                p.SignalDbm?.ToString(CultureInfo.InvariantCulture) ?? "",
                Loc.Value(p.DeviceType),
                p.IsPaired ? Loc.Value("yes") : "",
                TextWidth.Truncate(Loc.Placeholder(p.Vendor), table.Width(4)),
                p.Address));
        }
        Console.WriteLine();
        Console.WriteLine(Loc.F("cli.peerCount", peers.Count, Clock()));
    }

    private static void PrintPeersCsv(List<WifiDirectPeer> peers)
    {
        Console.WriteLine(CsvFormat.Header(CsvFormat.PeerColumns));
        foreach (var p in peers)
        {
            Console.WriteLine(string.Join(",",
                Csv(Loc.Placeholder(p.Name)), p.SignalDbm?.ToString(CultureInfo.InvariantCulture) ?? "",
                Csv(Loc.Value(p.DeviceType)), p.IsPaired ? 1 : 0, Csv(Loc.Placeholder(p.Vendor)), p.Address));
        }
    }

    // ----- shared ---------------------------------------------------------

    private static string Csv(string value) =>
        value.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0
            ? $"\"{value.Replace("\"", "\"\"")}\""
            : value;

    private static Options Parse(string[] args)
    {
        var opts = new Options();
        for (int i = 0; i < args.Length; i++)
        {
            string Next(string name) =>
                i + 1 < args.Length ? args[++i] : throw new ArgumentException(Loc.F("cli.err.needsValue", name));

            switch (args[i].ToLowerInvariant())
            {
                case "scan" or "--scan":
                    opts.Mode = Mode.Scan;
                    break;
                case "p2p" or "--p2p" or "wifidirect" or "--wifidirect":
                    opts.Mode = Mode.P2p;
                    break;
                case "--adapters":
                    opts.Adapters = Next("--adapters").ToLowerInvariant();
                    break;
                case "--list-adapters":
                    opts.ListAdapters = true;
                    break;
                case "--band":
                    var band = Next("--band").ToLowerInvariant().Replace("ghz", "").Trim();
                    if (band is not ("2.4" or "5" or "6"))
                        throw new ArgumentException(Loc.T("cli.err.band"));
                    opts.Band = band;
                    break;
                case "--search":
                    opts.Search = Next("--search");
                    break;
                case "--min-signal":
                    if (!int.TryParse(Next("--min-signal"), out var signal))
                        throw new ArgumentException(Loc.T("cli.err.minSignal"));
                    opts.MinSignal = signal;
                    break;
                case "--csv":
                    opts.Csv = true;
                    break;
                case "--sort":
                    foreach (var spec in Next("--sort").Split(','))
                    {
                        var pieces = spec.Trim().Split(':');
                        bool desc = pieces.Length > 1 && pieces[1].Equals("desc", StringComparison.OrdinalIgnoreCase);
                        if (pieces.Length > 1 && !desc && !pieces[1].Equals("asc", StringComparison.OrdinalIgnoreCase))
                            throw new ArgumentException(Loc.F("cli.err.sortDirection", pieces[1]));
                        opts.SortSpecs.Add((pieces[0].ToLowerInvariant(), desc));
                    }
                    break;
                case "--advise":
                    opts.Advise = true;
                    break;
                case "--watch":
                    opts.WatchSeconds = 5;
                    if (i + 1 < args.Length && int.TryParse(args[i + 1], out var interval) && interval > 0)
                    {
                        opts.WatchSeconds = interval;
                        i++;
                    }
                    break;
                case "--timeout":
                    if (!int.TryParse(Next("--timeout"), out var timeout) || timeout <= 0)
                        throw new ArgumentException(Loc.T("cli.err.timeout"));
                    opts.TimeoutSeconds = timeout;
                    break;
                case "--lang":
                    // Already applied by ApplyLanguageOption; here only checked.
                    if (Loc.Resolve(Next("--lang")) is null)
                        throw new ArgumentException(Loc.F("cli.err.lang", LanguageCodes()));
                    break;
                case "-h" or "--help" or "-?" or "/?":
                    opts.Help = true;
                    break;
                case "-v" or "--version":
                    opts.Version = true;
                    break;
                default:
                    throw new ArgumentException(Loc.F("cli.err.unknownOption", args[i]));
            }
        }
        return opts;
    }

    private static void Validate(Options opts)
    {
        if (opts.Help || opts.Version) return;

        if (opts.Mode == Mode.P2p)
        {
            if (opts.Band is not null)
                throw new ArgumentException(Loc.T("cli.err.bandP2p"));
            if (opts.Adapters.Length > 0 || opts.ListAdapters)
                throw new ArgumentException(Loc.T("cli.err.adaptersP2p"));
            if (opts.Advise)
                throw new ArgumentException(Loc.T("cli.err.adviseP2p"));
        }

        var sortKeys = opts.Mode == Mode.P2p
            ? PeerSortKeys.Keys
            : NetworkSortKeys.Keys.AsEnumerable();
        foreach (var (column, _) in opts.SortSpecs)
        {
            if (!sortKeys.Contains(column))
                throw new ArgumentException(Loc.F("cli.err.sortColumn",
                    column, opts.Mode == Mode.P2p ? "p2p" : "scan", string.Join(", ", sortKeys)));
        }
    }

    /// <summary>cmd/PowerShell do not wait for GUI-subsystem binaries, so
    /// their prompt is printed before our output — inject one Enter into the
    /// interactive console so the shell redraws it. Never done when stdin is
    /// redirected (scripts/pipes stay clean).</summary>
    private static void ReleaseParentPrompt()
    {
        if (!_attachedToParent) return;
        var stdin = GetStdHandle(StdInputHandle);
        if (stdin == IntPtr.Zero || GetFileType(stdin) != FileTypeChar) return;

        var events = new[]
        {
            new InputRecord
            {
                EventType = 1, // KEY_EVENT
                KeyEvent = new KeyEventRecord
                {
                    KeyDown = 1, RepeatCount = 1,
                    VirtualKeyCode = 0x0D, UnicodeChar = '\r',
                },
            },
            new InputRecord
            {
                EventType = 1,
                KeyEvent = new KeyEventRecord
                {
                    KeyDown = 0, RepeatCount = 1,
                    VirtualKeyCode = 0x0D, UnicodeChar = '\r',
                },
            },
        };
        WriteConsoleInput(stdin, events, (uint)events.Length, out _);
    }

    private static string AppVersion()
    {
        var assembly = System.Reflection.Assembly.GetExecutingAssembly();
        var informational = assembly
            .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>()
            .FirstOrDefault()?.InformationalVersion;
        // Strip a possible "+commit" suffix the SDK appends.
        if (informational is not null)
            return informational.Split('+')[0];
        var v = assembly.GetName().Version;
        return v is null ? "?" : $"{v.Major}.{v.Minor}.{v.Build}";
    }

    private static void PrintUsage()
    {
        const int optionColumn = 27; // where option descriptions start
        const int lineWidth = 79;

        Console.WriteLine($"WavyFi v{AppVersion()} - {Loc.T("help.title")}");
        Console.WriteLine();

        string usage = Loc.T("help.usage") + " ";
        string indent = new(' ', TextWidth.Of(usage));
        string options = $"[{Loc.T("help.options")}]";
        var commands = new (string Command, string Text)[]
        {
            ($"WavyFi.exe scan {options}", Loc.T("help.cmd.scan")),
            ($"WavyFi.exe p2p  {options}", Loc.T("help.cmd.p2p")),
            ("WavyFi.exe --demo", Loc.T("help.cmd.demo")),
        };
        int commandWidth = commands.Max(c => TextWidth.Of(c.Command)) + 6;
        int textWidth = Math.Max(20, lineWidth - TextWidth.Of(usage) - commandWidth);
        for (int i = 0; i < commands.Length; i++)
        {
            // A translated description may need a second line.
            string head = (i == 0 ? usage : indent) + TextWidth.Pad(commands[i].Command, commandWidth);
            foreach (var line in TextWidth.Wrap(commands[i].Text, textWidth))
            {
                Console.WriteLine(head + line);
                head = indent + new string(' ', commandWidth);
            }
        }
        Console.WriteLine(indent + Loc.T("help.cmd.gui"));

        void Section(string key)
        {
            Console.WriteLine();
            Console.WriteLine(Loc.T(key));
        }

        // Option syntax is the same in every language; only the description
        // is translated. A syntax too long for its column gets its own line.
        void Option(string syntax, string description)
        {
            string head = "  " + syntax;
            if (TextWidth.Of(head) + 2 > optionColumn)
            {
                Console.WriteLine(head);
                head = "";
            }
            foreach (var line in TextWidth.Wrap(description, lineWidth - optionColumn))
            {
                Console.WriteLine(TextWidth.Pad(head, optionColumn) + line);
                head = "";
            }
        }

        Section("help.section.scan");
        Option("--adapters all|N[,M...]", Loc.T("help.opt.adapters"));
        Option("--list-adapters", Loc.T("help.opt.listAdapters"));
        Option("--band 2.4|5|6", Loc.T("help.opt.band"));
        Option("--advise", Loc.T("help.opt.advise"));
        Option("--sort COL[:asc|desc][,COL...]",
            "ssid, bssid, adapter, rssi, signal, channel, width, freq, band, standards, " +
            "maxrate, security, cipher, wps, vendor, connected");

        Section("help.section.p2p");
        Option("--sort COL[:asc|desc][,COL...]", "name, rssi, type, paired, vendor, mac");

        Section("help.section.both");
        Option("--search TEXT", Loc.T("help.opt.search"));
        Option("--min-signal DBM", Loc.T("help.opt.minSignal"));
        Option("--csv", Loc.T("help.opt.csv"));
        Option("--watch [SECONDS]", Loc.T("help.opt.watch"));
        Option("--timeout SECONDS", Loc.T("help.opt.timeout"));
        Option("--lang CODE", Loc.F("help.opt.lang", LanguageCodes()));
        Option("-v, --version", Loc.T("help.opt.version"));
        Option("-h, --help", Loc.T("help.opt.help"));

        Section("help.section.examples");
        Console.WriteLine("  WavyFi.exe scan --band 2.4 --min-signal -80 --advise");
        Console.WriteLine("  WavyFi.exe scan --adapters all --csv > networks.csv");
        Console.WriteLine("  WavyFi.exe scan --sort channel:asc,rssi:desc");
        Console.WriteLine("  WavyFi.exe p2p --sort type --watch 10");
        Console.WriteLine("  WavyFi.exe scan --advise --lang de");
    }

    private static string LanguageCodes() => string.Join(", ", Loc.Languages.Select(l => l.Code));

}
