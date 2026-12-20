# CLAUDE.md — working on WavyFi

WavyFi is a Windows WiFi scanner/advisor (WPF GUI + CLI over one engine).
What it does and how it's laid out: see README.md. This file is only the
operational knowledge for coding sessions.

## Architecture in one line

`src/WavyFi.Core` is the engine (WLAN interop, beacon IE parser, PHY-rate
math, models/stores, advisor, OUI db — **no UI dependencies**);
`src/WavyFi` is the WPF front-end plus the CLI verbs. New pure logic goes
in Core so it stays unit-testable; view logic stays in the app project.

## Build / run / test

```sh
dotnet build                       # whole solution
dotnet test                        # 300+ unit tests (fast, offline)
dotnet run --project src/WavyFi    # GUI
src/WavyFi/bin/Debug/net10.0-windows10.0.19041.0/WavyFi.exe --help  # CLI
dotnet run --project tools/ScanTest  # LIVE scan harness (real adapter)
```

If `dotnet` is not on PATH in Git Bash, use `"/c/Program Files/dotnet/dotnet"`.

## Verification ladder

- Pure logic (parser, rates, advisor, stores, formats) → `dotnet test`.
- Anything touching `WifiScanner`/interop/IE parsing → **also** run
  `tools/ScanTest`: unit tests cannot see real beacons; the harness
  scans with every attached adapter and prints what the engine decoded.
- UI changes → rebuild and relaunch the exe; there is no UI test suite.

## Windows gotchas (each of these has cost time before)

- A running `WavyFi.exe` locks `bin/` — kill it before rebuilding:
  `taskkill //IM WavyFi.exe //F` (doubled slashes: Git Bash/MSYS mangles
  single-slash flags into paths; same for `reg add ... //v //d //f`).
- The exe is a **GUI-subsystem** binary. CLI mode attaches to the parent
  console; cmd/PowerShell print their prompt without waiting (an Enter
  keystroke is injected on exit to redraw it). bash waits normally.
  Piped/redirected output is clean — test CLI output through pipes.
- Empty scan results usually mean Windows **Location permission** is off
  (Settings > Privacy & security > Location), not a code bug.
- Native callbacks (`WlanRegisterNotification`, `TaskCompletionSource`
  continuations) run on non-UI threads: marshal via Dispatcher in the
  app; in console code create the TCS with
  `RunContinuationsAsynchronously` or `WlanCloseHandle` can deadlock.
- User settings live in `HKCU\Software\WavyFi` (window placement, font
  scale, `Language`, `Cols.net`/`Cols.p2p` column layouts) — delete
  values there to test first-run behavior.

## Interface languages

Six languages (en, bg, de, fr, es, zh-CN), one JSON file each in
`src/WavyFi.Core/Resources/Lang/`; `en.json` is the reference.

- No user-visible text in code or XAML: add a key to **all six** files
  and use `Loc.T`/`Loc.F` in code, `{loc:T key}` in XAML. `dotnet test`
  fails when a language misses a key, has an extra one, or its `{0}`
  placeholders differ from the English ones.
- The engine keeps its cell values in English (`"yes"`, `"Open"`,
  `"push button"`); they are translated at display through the
  `"values"` section (`Loc.Value`). A new engine word needs an entry
  there in every file.
- Not translated: standard names (WPA2-Personal, AES-CCMP, 802.11ax),
  units (dBm, MHz, Mbps) and anything the scan found.
- A grid column is identified by `loc:Col.Key`; its header is the text
  `col.<key>` and its tooltip `col.<key>.tip`. Saved column layouts are
  keyed by the **English** header, so renaming an English `col.*` text
  resets that column for existing users.
- `--csv` on the command line is English unless `--lang` is given: its
  headers are a script interface (a test pins the exact strings).
- A language switch must not need a restart: whatever the code words by
  itself is worded again in `MainWindow.ApplyLanguage`.

## Conventions

- Commit only when the user asks; end commit messages with the
  `Co-Authored-By: Claude ...` line established in history.
- Line endings are LF in-repo (`.gitattributes`); MIT licensed.
- **Zero third-party runtime dependencies** — graphs are custom-drawn;
  keep it that way unless the user decides otherwise.
- Product philosophy: advice-first. Features should serve "what should I
  change about my network", not raw-detail completeness; add pro-level
  detail only when asked (this preference is long-established).
- The OUI vendor snapshot (`src/WavyFi.Core/Resources/manuf.gz`) has a
  documented refresh procedure in README.md; don't fetch it more than
  weekly (upstream's request).
