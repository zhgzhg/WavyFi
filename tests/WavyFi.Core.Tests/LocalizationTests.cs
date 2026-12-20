using System.Text.Json;
using System.Text.RegularExpressions;
using WavyFi.Analysis;
using WavyFi.Localization;
using WavyFi.Models;
using WavyFi.Wlan;

namespace WavyFi.Core.Tests;

/// <summary>Keeps the language files in step with English. These read the
/// catalogues directly (Loc.In) and never switch the shared language, so
/// they can run alongside the tests that expect English output.</summary>
public class LanguageFileTests
{
    public static IEnumerable<object[]> Translations =>
        Loc.Languages.Where(l => l.Code != Loc.DefaultLanguage).Select(l => new object[] { l.Code });

    public static IEnumerable<object[]> AllLanguages =>
        Loc.Languages.Select(l => new object[] { l.Code });

    private static SortedSet<string> Placeholders(string text) =>
        new(Regex.Matches(text, @"\{(\d+)\}").Select(m => m.Groups[1].Value));

    [Fact]
    public void OffersTheSixLanguages_EnglishFirst()
    {
        Assert.Equal(new[] { "en", "bg", "de", "fr", "es", "zh-CN" }, Loc.Languages.Select(l => l.Code));
        Assert.Equal("en", Loc.DefaultLanguage);
        Assert.Equal(Loc.Languages.Count, Loc.Languages.Select(l => l.NativeName).Distinct().Count());
    }

    [Theory]
    [MemberData(nameof(AllLanguages))]
    public void FileLoads_AndReportsItsCode(string code)
    {
        var language = Loc.In(code);
        Assert.Equal(code, language.Code);
        Assert.NotEmpty(language.Texts);
        Assert.NotEmpty(language.Values);
    }

    [Theory]
    [MemberData(nameof(Translations))]
    public void HasExactlyTheEnglishTextKeys(string code)
    {
        var english = Loc.English.Texts.Keys.ToHashSet();
        var translated = Loc.In(code).Texts.Keys.ToHashSet();
        Assert.Empty(english.Except(translated).Order());   // missing
        Assert.Empty(translated.Except(english).Order());   // unknown
    }

    [Theory]
    [MemberData(nameof(Translations))]
    public void HasExactlyTheEnglishVocabulary(string code)
    {
        var english = Loc.English.Values.Keys.ToHashSet();
        var translated = Loc.In(code).Values.Keys.ToHashSet();
        Assert.Empty(english.Except(translated).Order());
        Assert.Empty(translated.Except(english).Order());
    }

    [Theory]
    [MemberData(nameof(AllLanguages))]
    public void NoKeyIsWrittenTwice(string code)
    {
        // A repeated key would silently win over the first one when loaded.
        using var stream = typeof(Loc).Assembly.GetManifestResourceStream($"WavyFi.Lang.{code}.json")!;
        using var document = JsonDocument.Parse(stream, new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        });
        foreach (var section in document.RootElement.EnumerateObject())
        {
            var repeated = section.Value.EnumerateObject()
                .GroupBy(p => p.Name).Where(g => g.Count() > 1).Select(g => g.Key);
            Assert.Empty(repeated);
        }
    }

    [Theory]
    [MemberData(nameof(AllLanguages))]
    public void NoTextIsBlank(string code)
    {
        var language = Loc.In(code);
        Assert.Empty(language.Texts.Where(t => string.IsNullOrWhiteSpace(t.Value)).Select(t => t.Key));
        Assert.Empty(language.Values.Where(v => string.IsNullOrWhiteSpace(v.Value)).Select(v => v.Key));
    }

    [Theory]
    [MemberData(nameof(Translations))]
    public void PlaceholdersMatchEnglish(string code)
    {
        var language = Loc.In(code);
        foreach (var (key, english) in Loc.English.Texts)
        {
            var expected = Placeholders(english);
            Assert.True(expected.SetEquals(Placeholders(language.Texts[key])),
                $"{code}: '{key}' must use the placeholders {{{string.Join("},{", expected)}}}");
        }
    }

    [Theory]
    [MemberData(nameof(AllLanguages))]
    public void EveryTextFormatsWithoutError(string code)
    {
        // Catches a stray brace as well as a placeholder beyond the arguments.
        var language = Loc.In(code);
        foreach (var (key, english) in Loc.English.Texts)
        {
            var args = Placeholders(english).Select(_ => (object?)"x").ToArray();
            var exception = Record.Exception(() => language.F(key, args));
            Assert.True(exception is null, $"{code}: '{key}' does not format: {exception?.Message}");
        }
    }

    [Fact]
    public void EnglishVocabularyIsTheEngineWordItself()
    {
        Assert.All(Loc.English.Values, pair => Assert.Equal(pair.Key, pair.Value));
    }

    [Fact]
    public void VocabularyCoversEveryWordTheEngineProduces()
    {
        var words = new List<string>
        {
            // WPS state, lock, setup and methods; PMF; legacy protection; BSS color; pairing.
            "yes", "no", "on", "off", "on (802.11b device present)", "none",
            "configured", "not configured", "push button", "PIN", "NFC", "USB", "Ethernet",
            "label", "display", "keypad", "required", "optional",
            // Security and cipher names that are words rather than standard names.
            "Open", "None", "Group",
            "Access point", "Router", "Switch", "Gateway", "Bridge",
        };
        for (int category = 1; category <= 13; category++)
            words.Add(WpsDeviceType.DescribeCategory(category));

        Assert.DoesNotContain(words, w => !Loc.English.Values.ContainsKey(w));
    }

    [Theory]
    [MemberData(nameof(AllLanguages))]
    public void EveryColumnHasAHeaderAndADescription(string code)
    {
        var texts = Loc.In(code).Texts;
        var headers = texts.Keys.Where(k => k.StartsWith("col.") && !k.EndsWith(".tip")).ToList();
        Assert.Equal(45, headers.Count);
        Assert.DoesNotContain(headers, k => !texts.ContainsKey(k + ".tip"));
    }

    /// <summary>Saved column layouts (HKCU\Software\WavyFi, Cols.net and
    /// Cols.p2p) name columns by their English header, so these must never
    /// change — a rename would silently reset everyone's layout.</summary>
    [Theory]
    [InlineData("ssid", "(E)SSID")]
    [InlineData("bssid", "BSSID")]
    [InlineData("adapter", "Adapter")]
    [InlineData("signal", "Signal (%)")]
    [InlineData("rssi", "RSSI (dBm)")]
    [InlineData("channel", "Ch")]
    [InlineData("width", "Width (MHz)")]
    [InlineData("maxRate", "Max rate (Mbps)")]
    [InlineData("freq", "Freq (MHz)")]
    [InlineData("band", "Band (GHz)")]
    [InlineData("standards", "802.11")]
    [InlineData("generation", "Generation")]
    [InlineData("security", "Security")]
    [InlineData("cipher", "Cipher")]
    [InlineData("pmf", "PMF")]
    [InlineData("wps", "WPS")]
    [InlineData("wpsState", "WPS state")]
    [InlineData("wpsLocked", "WPS locked")]
    [InlineData("wpsSetup", "WPS setup active")]
    [InlineData("wpsMethods", "WPS methods")]
    [InlineData("rates", "Legacy rates (Mbps)")]
    [InlineData("vendor", "Vendor")]
    [InlineData("chipset", "Chipset")]
    [InlineData("wpsManufacturer", "WPS manufacturer")]
    [InlineData("wpsModel", "WPS model")]
    [InlineData("wpsDeviceName", "WPS device name")]
    [InlineData("wpsSerial", "WPS serial number")]
    [InlineData("wpsDeviceType", "WPS device type")]
    [InlineData("wpsBands", "WPS bands")]
    [InlineData("wpsUuid", "WPS UUID")]
    [InlineData("country", "Country")]
    [InlineData("stations", "Stations")]
    [InlineData("channelBusy", "Channel busy (%)")]
    [InlineData("legacyProtection", "Legacy protection")]
    [InlineData("roaming", "Roaming (802.11)")]
    [InlineData("txPower", "Tx power (dBm)")]
    [InlineData("uptime", "Uptime")]
    [InlineData("beaconInterval", "Beacon interval (TU)")]
    [InlineData("dtim", "DTIM")]
    [InlineData("bssColor", "BSS color")]
    [InlineData("lastSeen", "Last seen (s)")]
    [InlineData("name", "Name")]
    [InlineData("type", "Type")]
    [InlineData("paired", "Paired")]
    [InlineData("mac", "MAC")]
    public void EnglishHeaderIsTheSavedLayoutName(string column, string header)
    {
        Assert.Equal(header, Loc.English.T("col." + column));
    }

    [Fact]
    public void EnglishCsvHeadersAreTheOnesScriptsKnow()
    {
        Assert.Equal(
            "Adapter,SSID,BSSID,RSSI (dBm),Channel,Width (MHz),Center,Freq (MHz),Band (GHz),802.11," +
            "Max rate (Mbps),Security,Cipher,WPS,Vendor,Connected,WPS manufacturer,WPS model," +
            "WPS device name,WPS serial number,WPS state,WPS locked,WPS setup active,WPS methods," +
            "WPS device type,WPS bands,WPS UUID,PMF,Chipset,Country,Stations,Channel busy (%)," +
            "Legacy protection,Roaming (802.11),Tx power (dBm),Uptime (s),Beacon interval (TU),DTIM,BSS color",
            CsvFormat.Header(CsvFormat.NetworkColumns, Loc.English));
        Assert.Equal("Name,RSSI (dBm),Type,Paired,Vendor,MAC",
            CsvFormat.Header(CsvFormat.PeerColumns, Loc.English));
    }

    [Theory]
    [MemberData(nameof(AllLanguages))]
    public void CsvHeadersResolveInEveryLanguage(string code)
    {
        var language = Loc.In(code);
        Assert.All(CsvFormat.NetworkColumns.Concat(CsvFormat.PeerColumns),
            key => Assert.True(language.Texts.ContainsKey(key), key));
        Assert.Equal(CsvFormat.NetworkColumns.Count,
            CsvFormat.Header(CsvFormat.NetworkColumns, language).Split(',').Length);
    }

    /// <summary>A tooltip that tells the reader what a cell says has to
    /// quote the word the cell actually shows in that language.</summary>
    [Theory]
    [MemberData(nameof(AllLanguages))]
    public void TooltipsQuoteTheCellWordsOfTheirLanguage(string code)
    {
        var language = Loc.In(code);
        void Quotes(string column, params string[] cellWords)
        {
            string tip = language.T($"col.{column}.tip");
            foreach (var word in cellWords)
                Assert.True(tip.Contains(language.Value(word), StringComparison.OrdinalIgnoreCase),
                    $"{code}: the '{column}' tooltip should mention \"{language.Value(word)}\"");
        }

        Quotes("pmf", "required", "optional", "off");
        Quotes("wpsState", "not configured");
        Quotes("wpsLocked", "yes");
        Quotes("wpsSetup", "push button", "PIN", "NFC");
        Quotes("legacyProtection", "on");
        Quotes("bssColor", "off");
        Assert.Contains(language.T("net.hidden"), language.T("col.ssid.tip"));
    }

    [Fact]
    public void TranslatesAWholeValue_APieceList_AndLeavesTheRestAlone()
    {
        var german = Loc.In("de");
        Assert.Equal("ja", german.Value("yes"));
        Assert.Equal("an (802.11b-Gerät vorhanden)", german.Value("on (802.11b device present)"));
        Assert.Equal("PIN (Etikett, Display), Taste", german.Value("PIN (label, display), push button"));
        Assert.Equal("WPA2-Personal", german.Value("WPA2-Personal"));
        Assert.Equal("AES-CCMP", german.Value("AES-CCMP"));   // not vocabulary: unchanged
        Assert.Equal("", german.Value(""));

        Assert.Equal("WPA3 企业版（192 位）", Loc.In("zh-CN").Value("WPA3-Enterprise 192-bit"));
        Assert.Equal("PIN (label, display), push button", Loc.English.Value("PIN (label, display), push button"));
    }

    [Fact]
    public void OnlyTheStandInNamesAreTranslated()
    {
        var french = Loc.In("fr");
        Assert.Equal("(masqué)", french.Placeholder("(hidden)"));
        Assert.Equal("(fabricant inconnu)", french.Placeholder("(unknown vendor)"));
        Assert.Equal("(sans nom)", french.Placeholder("(unnamed)"));
        Assert.Equal("Router", french.Placeholder("Router"));   // a real network name stays as it is
        Assert.Equal("(hidden)", Loc.English.Placeholder("(hidden)"));
    }

    [Fact]
    public void MissingKeyShowsItself()
    {
        Assert.Equal("no.such.key", Loc.In("bg").T("no.such.key"));
    }

    [Theory]
    [InlineData("en", "en")]
    [InlineData("DE", "de")]
    [InlineData("de-AT", "de")]
    [InlineData("fr_CA", "fr")]
    [InlineData("zh-CN", "zh-CN")]
    [InlineData("zh", "zh-CN")]
    [InlineData("zh-TW", "zh-CN")]
    [InlineData(" bg ", "bg")]
    [InlineData("it", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void ResolvesACodeToASupportedLanguage(string? code, string? expected)
    {
        Assert.Equal(expected, Loc.Resolve(code));
    }
}

public class TextWidthTests
{
    [Theory]
    [InlineData("", 0)]
    [InlineData("Ch", 2)]
    [InlineData("Канал", 5)]
    [InlineData("信道", 4)]
    [InlineData("网络名称（SSID）", 16)]
    [InlineData("Größe", 5)]
    [InlineData("e\u0301", 1)]           // e + combining acute accent
    public void CountsTerminalCells(string text, int cells)
    {
        Assert.Equal(cells, TextWidth.Of(text));
    }

    [Fact]
    public void PadsByCells_NotByCharacters()
    {
        Assert.Equal("信道  ", TextWidth.Pad("信道", 6));
        Assert.Equal("  信道", TextWidth.Pad("信道", 6, right: true));
        Assert.Equal("Ch    ", TextWidth.Pad("Ch", 6));
        Assert.Equal("too long", TextWidth.Pad("too long", 4));   // never cuts
    }

    [Fact]
    public void TruncatesToTheColumn_WithAnEllipsis()
    {
        Assert.Equal("short", TextWidth.Truncate("short", 10));
        Assert.Equal("abcdefghi…", TextWidth.Truncate("abcdefghijkl", 10));
        Assert.Equal("我的无…", TextWidth.Truncate("我的无线网络", 8));
        Assert.True(TextWidth.Of(TextWidth.Truncate("我的无线网络", 7)) <= 7);
    }

    [Fact]
    public void WrapsAtWords_AndBreaksTextWithoutSpaces()
    {
        Assert.Equal(new[] { "hide entries", "weaker than", "this" },
            TextWidth.Wrap("hide entries weaker than this", 12));
        Assert.Equal(new[] { "fits" }, TextWidth.Wrap("fits", 12));

        var chinese = TextWidth.Wrap("隐藏信号弱于此值的条目", 10).ToList();
        Assert.Equal(new[] { "隐藏信号弱", "于此值的条", "目" }, chinese);
        Assert.All(chinese, line => Assert.True(TextWidth.Of(line) <= 10));
    }
}

/// <summary>The language is one setting for the whole process, so the tests
/// that switch it run on their own, after the ones that expect English.</summary>
[CollectionDefinition("Language switching", DisableParallelization = true)]
public class LanguageSwitchingCollection;

[Collection("Language switching")]
public class LanguageSwitchingTests : IDisposable
{
    public void Dispose() => Loc.SetLanguage(Loc.DefaultLanguage);

    private static NetworkEntry Entry(string ssid, string bssid, int channel, int rssi, bool connected = false) =>
        new(new WifiNetwork
        {
            Ssid = ssid,
            Bssid = bssid,
            Channel = channel,
            CenterChannel = channel,
            ChannelWidthMhz = 20,
            Rssi = rssi,
            Band = "2.4 GHz",
            FrequencyMhz = 2407 + channel * 5,
            Security = "Open",
            Cipher = "None",
            IsConnected = connected,
        }, DateTime.Now);

    [Fact]
    public void SwitchingRaisesTheEventOnce_AndOnlyOnAChange()
    {
        int raised = 0;
        void Count() => raised++;
        Loc.LanguageChanged += Count;
        try
        {
            Loc.SetLanguage("de");
            Loc.SetLanguage("de-DE");      // the same language again
            Assert.Equal(1, raised);
            Assert.Equal("de", Loc.Language);

            Loc.SetLanguage("xx");          // unsupported: back to English
            Assert.Equal(2, raised);
            Assert.Equal("en", Loc.Language);
        }
        finally
        {
            Loc.LanguageChanged -= Count;
        }
    }

    [Theory]
    [InlineData("en", "No scan data yet.")]
    [InlineData("bg", "Все още няма данни от сканиране.")]
    [InlineData("de", "Noch keine Scandaten.")]
    [InlineData("fr", "Pas encore de données de scan.")]
    [InlineData("es", "Aún no hay datos de escaneo.")]
    [InlineData("zh-CN", "暂无扫描数据。")]
    public void AdviceFollowsTheLanguage(string code, string expected)
    {
        Loc.SetLanguage(code);
        Assert.Equal(expected, ChannelAdvisor.BuildReport(new List<NetworkEntry>()));
    }

    [Fact]
    public void AdviceTranslatesItsSentencesAndTheCellWordsInThem()
    {
        var networks = new List<NetworkEntry>
        {
            Entry("mine", "AA:00:00:00:00:01", 3, -50, connected: true),
            Entry("other", "BB:00:00:00:00:02", 6, -60),
        };

        Loc.SetLanguage("de");
        var report = ChannelAdvisor.BuildReport(networks);
        Assert.Contains("Ihr Netzwerk: \"mine\" auf Kanal 3 (2.4 GHz), Offen.", report);
        Assert.Contains("Sicherheit ist Offen", report);
        Assert.DoesNotContain("Your network", report);

        Loc.SetLanguage("en");
        Assert.Contains("Your network: \"mine\" on channel 3 (2.4 GHz), Open.", ChannelAdvisor.BuildReport(networks));
    }

    [Fact]
    public void HiddenNetworkNameAndAgeUnitsFollowTheLanguage()
    {
        var hidden = Entry("", "AA:00:00:00:00:01", 1, -50);

        Loc.SetLanguage("fr");
        Assert.Equal("(masqué)", hidden.DisplayName);
        Assert.Equal("42 s", AgeFormat.Short(42));
        Assert.Equal("8.2 j", AgeFormat.Uptime(708480));

        Loc.SetLanguage("zh-CN");
        Assert.Equal("（隐藏网络）", hidden.DisplayName);
        Assert.Equal("1.5分钟", AgeFormat.Short(90));

        Loc.SetLanguage("en");
        Assert.Equal("(hidden)", hidden.DisplayName);
        Assert.Equal("42s", AgeFormat.Short(42));
    }
}
