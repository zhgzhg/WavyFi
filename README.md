# WavyFi

<img src="docs/icon.png" width="128" alt="WavyFi logo"/>

> *Windows WiFi scanner that also sees WiFi Direct peers — phones, TVs, Miracast.*

WavyFi listens to the airwaves around a Windows machine and turns what it
hears into advice: which channel your own WiFi network should use, which
band is worth moving to, and which security settings need fixing. Along
the way it surfaces a layer most WiFi analyzers ignore entirely — the
**WiFi Direct** devices (phones, TVs, printers, Miracast receivers)
advertising peer-to-peer around you.

![WavyFi main window: network table with channel occupancy graphs, recommendations, WiFi Direct devices and signal history](docs/WavyFiScreenshot.png)

The channel-occupancy view takes its inspiration from inSSIDer, but
WavyFi goes its own way:

- **recommendation-first** — a congestion-scoring engine tells you what
  to *change*, not just what exists;
- **WiFi Direct discovery** side by side with infrastructure networks;
- **multi-adapter scanning** — several radios at once, one row per
  adapter, for comparing reception;
- **persistence of vision** — networks fade instead of blinking out;
  peers are kept for the whole session (their advertising is bursty);
- **a full CLI** (`scan` / `p2p` verbs) with filters, sorting and CSV
  for scripting — same engine, no window;
- C# / WPF with **zero third-party dependencies**.

## Features

- **Nearby networks** — SSID, signal (%, dBm), channel, frequency, band
  (2.4/5/6 GHz), security, BSSID, last-seen age. Your connected network is
  highlighted. Networks persist across scans: entries that drop out fade
  (stale) and are removed after 2 minutes. Auto-refreshes every 5 seconds
  via the Native WiFi API (`wlanapi.dll`).
- **Security detail** — auth (WPA2/WPA3...), cipher (AES-CCMP, TKIP...),
  WPS version parsed from the WPS information element ("-" when absent).
  Right-click the table header to choose visible columns.
- **Rates** — "Max rate" is the theoretical top PHY rate computed from the
  HT/VHT/HE capability elements (MCS ceiling × spatial streams × operating
  width × guard interval); "Legacy rates" lists the a/b/g compatibility
  rates from the beacon's Supported Rates elements (these cap at 54 Mbps
  by design — modern rates are advertised as MCS maps, not rate lists).
- **Vendor identification** — each BSSID (and WiFi Direct peer) is resolved
  to its manufacturer via an embedded IEEE OUI snapshot (see below).
- **Device model (via WPS)** — access points with WPS enabled describe
  themselves in their probe responses; the "WPS manufacturer", "WPS model"
  (model name with the model number in parentheses), "WPS device name" and
  "WPS serial number" columns show that self-description. It rides on the
  normal scan (nothing extra is transmitted, no WPS exchange is started)
  and is remembered once seen, because weak access points answer only some
  scans. Expect free text from the firmware: often the real product
  ("Archer C20"), sometimes a chipset default ("RTL8671"), and serial
  numbers are usually placeholders. Empty when WPS is off.
- **WPS status** — "WPS locked" tells whether an access point has locked
  its WPS PIN. Hidden by default (header right-click): "WPS state"
  (configured or still out-of-box), "WPS setup active" (someone is adding
  a device right now, and how), "WPS methods" (PIN and/or push button),
  "WPS device type", "WPS bands" and "WPS UUID".
- **What an access point reports about itself** — "Chipset" (the WiFi
  chip maker, from maker-specific data in the beacon), "Country",
  "Stations" and "Channel busy (%)" (the AP's own client count and
  channel utilization), "Legacy protection" (slowed down for 802.11b
  devices), "PMF" and "Uptime" (from the beacon timestamp). Hidden by
  default: "Roaming (802.11)" (k/v/r), "Tx power (dBm)", "Beacon interval
  (TU)", "DTIM" and "BSS color". A cell is empty when the access point
  does not report the value, and values that cannot be true are left out
  (a flat 0 % utilization, transmit power beyond any legal limit).
- **Sibling radios** — selecting a network tints the rows of its device's
  other radios (the 5 GHz twin of a 2.4 GHz network, a guest network)
  without selecting them. Radios are matched by the WPS UUID they share
  or, without one, by MAC addresses that differ the way one router's do.
- **Filtering** — search box (SSID/BSSID/vendor/chipset/WPS device
  details), band selector, minimum signal slider, and a last-seen slider
  (log scale, 5 s up to 168 h) that hides entries not seen recently
  enough; the tables and graphs all respect the active filters.
- **Signal over time** — select one or more network rows to plot their
  RSSI history as lines (5-minute sliding window, colors match the
  channel graphs). Selected WiFi Direct peers plot as dots: their
  readings arrive in sparse bursts, so dots show exactly what was
  measured instead of faking a continuous line.
- **Channel graphs** — inSSIDer-style occupancy curves per band
  (custom-drawn, no chart library): each network is a bell curve spanning
  its real bonded width (20 up to 320 MHz, from the HT/VHT/HE/EHT
  Operation elements), peaking at its RSSI, colored by BSSID, faded when stale.
  Selected table rows are emphasized. Channel 14 is placed at its true
  2484 MHz position.
- **WiFi Direct devices** — live discovery of advertising P2P peers
  (phones, TVs, Miracast receivers, printers) via `Windows.Devices.WiFiDirect`,
  shown in a compact sortable grid: name, RSSI (when reported), device type,
  pairing state, vendor, MAC, last seen. The search box and minimum-signal
  slider filter this grid too. Peers advertise in bursts, so they are kept
  for the whole session: stale ones fade and their age keeps counting.
- **Recommendations** — congestion-scored best channel for 2.4 GHz
  (among 1/6/11) and 5 GHz (non-DFS, with a DFS hint when quieter),
  overlap analysis for your own network, and security upgrade advice.
- **Six interface languages** — English, Bulgarian, German, French,
  Spanish and Simplified Chinese, switched on the fly from the dropdown
  next to the font buttons (see [Languages](#languages)).
- **Dark and light theme** — a three-position switch: dark, light, or
  whichever of the two Windows uses for apps (see [Themes](#themes)).

## Build, run, test

Requires the .NET 10 SDK on Windows 10 19041+.

```
dotnet build                     # whole solution
dotnet run --project src/WavyFi  # the GUI
dotnet test                      # unit tests (parser, rates, advisor, ...)
```

If the network list is empty, enable Location access in
*Windows Settings > Privacy & security > Location* — Windows gates
WiFi scan results behind it.

## CLI mode

Running the exe with any arguments scans from the terminal instead of
opening the window (output attaches to the parent console; redirection
and piping work):

```
WavyFi.exe scan [options]    scan for WiFi networks (default verb)
WavyFi.exe p2p  [options]    list advertising WiFi Direct peers
WavyFi.exe --demo            GUI with synthetic showcase data (the screenshot above)

  --adapters all|N[,M...]  (scan) adapters to use (default: the first one)
  --list-adapters          (scan) list adapters with their indexes and exit
  --band 2.4|5|6           (scan) only show this band
  --advise                 (scan) append channel recommendations
  --search TEXT            substring filter: name/BSSID/MAC/vendor, and for
                           networks chipset and WPS device details
  --min-signal DBM         hide entries weaker than this (e.g. -75)
  --csv                    CSV output instead of a table; in English unless
                           --lang is given
  --sort COL[:asc|desc][,COL...]
                           sort by column(s), e.g. channel:asc,rssi:desc
  --watch [SECONDS]        keep scanning every SECONDS (default 5)
  --timeout SECONDS        max wait per sweep (default: 6 scan, 10 p2p)
  --lang CODE              output language: en, bg, de, fr, es, zh-CN
                           (default: the one chosen in the window)
  -v, --version            print the program version
  -h, --help               usage help
```

Examples: `WavyFi.exe scan --band 2.4 --min-signal -80 --advise`,
`WavyFi.exe scan --adapters all --csv > networks.csv`,
`WavyFi.exe p2p --sort type --watch 10`,
`WavyFi.exe scan --advise --lang de`.

Note: the exe is a GUI-subsystem binary, so cmd/PowerShell print their
prompt without waiting for it; WavyFi nudges the shell to redraw the
prompt when the output is done (interactive consoles only — piped and
redirected output is untouched).

## Usage

- **Scanning toggle** — starts/stops the 5-second scan loop. Turning it
  on clears previously accumulated data (fresh session). While it's on,
  the adapter dropdown is locked; pause to switch adapters.
- **Adapters dropdown** — multi-select with checkboxes; defaults to the
  first adapter found. With several selected, every network appears once
  per adapter that hears it (compare reception between radios); the
  hidden "Adapter" column shows [index] + name, and graph labels carry
  the [index] suffix. Re-enumerated each time it opens, so USB adapters
  plugged in later appear; vanished adapters are dropped automatically.
- **Table** — click a row to select (plain click on a selected row
  unselects; empty space clears the selection). Selected networks are
  plotted in the signal-over-time graph and emphasized in the channel
  graphs; rows of the same device's other radios get a dim tint.
  Right-click the header for the column chooser; hover a header
  for a description of the column. Right-click a cell for copy options
  (cell / rows / whole filtered table as CSV); Ctrl+C copies selected rows.
- **Filters** — search matches name, BSSID, vendor, chipset and the WPS
  device details (UUID included); band and minimum
  signal narrow the table and graphs (recommendations always use all data).
- **Persistence** — networks that drop out of a scan fade (stale) and are
  removed after 2 minutes unseen; "Last seen" shows the age. WiFi Direct
  peers fade too but are kept for the whole session (their advertising is
  bursty, so absence rarely means the device left).
- **WiFi Direct grid** — sortable like the network table (RSSI sorts
  numerically); right-click a row for copy options; header right-click
  opens its own column chooser. Peers with no signal reading are hidden
  only while the minimum-signal slider is raised.

## Themes

The switch to the left of the font buttons has three positions: **Dark**,
**Automatic** and **Light**. Automatic takes the theme Windows uses for
apps (Settings > Personalization > Colors) and follows it when that
setting changes. The switch applies at once, title bar and graphs
included, and its position is remembered. A first start is dark.

A theme is one file of named colors, `src/WavyFi/Themes/Dark.xaml` or
`Light.xaml`; both define the same names, by the job a color does
(`Theme.Surface`, `Theme.TextMuted`, `Theme.Row.Connected`, …). To change
a color, edit it there. Nothing else in the app writes a color: the
styles, the window and the graphs all refer to the names, and
`dotnet test` fails on a literal color, on a name only one theme has, and
on text or graph lines too faint to read on their background.

Each network keeps its own hue on the graphs in both themes; the light
theme draws it darker, so a line and its label stay readable on white.

## Languages

The dropdown to the right of the font buttons switches the interface
between English, Български, Deutsch, Français, Español and 简体中文. The
change applies at once — no restart, and the scan data, selection and
filters stay as they are — and the choice is remembered for the next
start. A first start is always in English, whatever language Windows is
set to.

- Translated: every label, tooltip, menu, status and error message, the
  recommendations, and the plain words in table cells ("yes", "not
  configured", "push button", "Router").
- Never translated: what the scan found (network names, vendors, WPS
  texts), names of standards (WPA2-Personal, AES-CCMP, 802.11ax, DFS)
  and units (dBm, MHz, Mbps).
- Copies and exports made from the window follow the language on screen.
- The command line uses the language chosen in the window; `--lang CODE`
  overrides it for one run. `--csv` output is the exception: it stays in
  English, so scripts keep working whatever the window is set to, unless
  `--lang` is given explicitly.
- Columns wide enough for their English header grow when a translated
  header is longer, and saved column layouts are shared by all languages.

Each language is one JSON file in `src/WavyFi.Core/Resources/Lang/`
(`en.json` is the reference). To add or correct a translation, edit the
file — `dotnet test` checks that every language has exactly the English
keys and placeholders. A new language also needs one line in
`Loc.Languages` (`src/WavyFi.Core/Localization/Loc.cs`).

Credit: the Simplified Chinese wording builds on the translation by
**cleafw** in the fork <https://github.com/cleafw/WavyFi>. The Bulgarian,
German, French and Spanish texts, and the Chinese texts for features
newer than that fork, have not been reviewed by native speakers yet —
corrections are welcome.

## Known limitations

- WiFi Direct discovery uses whatever radio Windows chooses for it, so
  peers cannot be attributed to a specific adapter.
- No monitor-mode capture — everything comes from standard scans, which
  is all the advice engine needs.
- Scan sweeps take the radio 2-5 s (DFS/6 GHz channels are listened to
  passively). The app refreshes as soon as the driver signals scan
  completion (`WlanRegisterNotification`), in addition to the 5 s timer.
- WiFi 7 (802.11be) is fully handled: widths (up to 320 MHz) from the EHT
  Operation element, max rates (MCS 12/13, 4096-QAM) from the EHT
  Capabilities MCS map.
- WiFi 8 (802.11bn) is not detected yet: the draft's element IDs are
  assigned in the IEEE ANA database, which is not publicly stable —
  hardcoding a guess could misparse other elements. A `bn` AP will show
  its WiFi 7 capabilities until the IDs are published (revisit once
  Wireshark's dissector carries them).
- "Your own network" grouping (excluding your router's other radios from
  congestion advice) uses a MAC heuristic — mesh nodes with unrelated
  MACs still count as neighbors.
- Sibling tinting falls back on the same MAC heuristic when radios share
  no WPS UUID, so two units off one production run can be tinted as
  related, and radios with unrelated MACs are not.
- The per-AP details (stations, channel busy, uptime, transmit power...)
  are the access point's own claims, read from its beacon; many access
  points leave some out, and a few report them carelessly.

## OUI vendor database

The Vendor column (and WiFi Direct device details) resolve MAC prefixes
against an embedded copy of the **Wireshark `manuf` file** — the IEEE
Registration Authority's OUI registry as curated and published by the
Wireshark project:

- Canonical source: <https://www.wireshark.org/download/automated/data/manuf>
- Credit: OUI data © IEEE Registration Authority; compiled and maintained
  by the Wireshark project. Upstream regenerates it weekly — per their
  request, do not fetch it more often than that.

The snapshot lives at `src/WavyFi.Core/Resources/manuf.gz` (embedded
resource, last updated 2026-12-19). To refresh it:

```sh
curl -sL https://www.wireshark.org/download/automated/data/manuf -o src/WavyFi.Core/Resources/manuf
gzip -9 -f src/WavyFi.Core/Resources/manuf   # produces manuf.gz
dotnet build                                 # re-embeds the resource
```

Only plain 24-bit OUI rows are used (the rarer /28 and /36 sub-allocations
are skipped). Locally administered MACs — randomized or virtual BSSIDs —
never appear in the registry and are shown as "(unknown vendor)".

## Layout

| Path | Purpose |
|---|---|
| `src/WavyFi.Core/` | The engine — no UI dependencies |
| `src/WavyFi.Core/Wlan/` | Native WiFi API bindings, scanner, beacon IE parser, PHY-rate math |
| `src/WavyFi.Core/WifiDirect/` | `DeviceWatcher`-based WiFi Direct peer discovery |
| `src/WavyFi.Core/Analysis/` | Channel congestion scoring and recommendation text |
| `src/WavyFi.Core/Models/` | Data models, persistent network/peer stores, formatters |
| `src/WavyFi.Core/Data/` | Loader for the embedded OUI (MAC prefix → vendor) database |
| `src/WavyFi.Core/Localization/` | Language catalogue (`Loc`) and terminal text-width helpers |
| `src/WavyFi.Core/Resources/Lang/` | One JSON file of interface texts per language |
| `src/WavyFi.Core/Theming/` | Theme choice, color contrast math, per-network graph colors |
| `src/WavyFi/` | WPF front-end and the CLI mode |
| `src/WavyFi/Localization/` | XAML bindings that follow the language (`{loc:T key}`, column keys) |
| `src/WavyFi/Controls/` | Custom-drawn channel occupancy and signal-over-time graphs |
| `src/WavyFi/Cli/` | The `scan` / `p2p` console verbs |
| `src/WavyFi/Themes/` | The two themes (`Dark.xaml`, `Light.xaml`: named colors) and the control styles that use them (`Controls.xaml`) |
| `src/WavyFi/Ui/` | Grid header dressing, theme switching (`ThemeManager`) |
| `src/WavyFi/Settings/` | Registry persistence of window/columns/font/language/theme preferences |
| `tests/WavyFi.Core.Tests/` | Unit tests (synthetic-beacon parser tests, rates, advisor, stores, language files, themes) |
| `tools/ScanTest/` | Console harness for live-testing the scanner without the UI |
| `tools/IconGen/` | Regenerates the icon: `dotnet run --project tools/IconGen -- src/WavyFi/Resources/WavyFi.ico` |

## License

MIT — see [LICENSE](LICENSE). The embedded OUI registry snapshot is
credited above.
