using FuelPace.App.Host;
using FuelPace.App.Settings;
using FuelPace.Core.Strategy;

namespace FuelPace.App.Tests.Settings;

public sealed class SettingsStoreTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "fuelpace-settings-" + Guid.NewGuid().ToString("N"));

    public SettingsStoreTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    string SettingsPath => Path.Combine(_dir, "settings.json");

    [Fact]
    public void Missing_file_gives_defaults()
    {
        var s = new SettingsStore(_dir).Load();
        Assert.Equal(1.0, s.Overlay.Scale);
        Assert.Equal(0.6, s.Overlay.BackgroundOpacity);
        Assert.Equal(1.0, s.Overlay.ContentOpacity);
        Assert.True(s.Overlay.ShowDeltaBar);
        Assert.Equal(0.20, s.Overlay.DeltaBarScaleLpl);
        Assert.Equal(RedComplement.Pct, s.Overlay.RedComplement);
        Assert.True(s.Overlay.ShowAvgInSupport);
        Assert.Equal(3, s.SchemaVersion);
        Assert.False(s.Overlay.ShowPaceLine);
        Assert.True(s.Overlay.AutoHide);
        Assert.Equal("Ctrl+Shift+F", s.Hotkeys.ToggleEdit);
        Assert.Equal("Ctrl+Shift+H", s.Hotkeys.ToggleVisible);
        Assert.Equal("Ctrl+Shift+M", s.Hotkeys.DebugMark);
        Assert.Equal(0.5, s.Strategy.ReserveL);
        Assert.Equal(RenderBackend.Auto, s.Overlay.RenderBackend);
    }

    [Fact]
    public void Round_trip_preserves_values()
    {
        var original = new AppSettings
        {
            Overlay = new OverlaySettings
            {
                MonitorDeviceName = @"\\.\DISPLAY2", OffsetX = 12, OffsetY = 34, Scale = 1.5, BackgroundOpacity = 0.25,
                ContentOpacity = 0.8, ShowPaceLine = true, AutoHide = false,
                RenderBackend = RenderBackend.Layered, ShowDeltaBar = false, DeltaBarScaleLpl = 0.35,
                RedComplement = RedComplement.Seconds, ShowAvgInSupport = false,
            },
            Strategy = new StrategyConfig { ReserveL = 1.2, MeanWindow = 8, MaxSavingFraction = 0.04, ExtraLaps = 1, Mode = LapsMode.Stint, StintLaps = 30, PracticeLapsFromTime = false },
            Hotkeys = new HotkeySettings { ToggleEdit = "Alt+F9", ToggleVisible = "Ctrl+Alt+H", DebugMark = "Ctrl+Shift+1" },
            Debug = new DebugSettings { Enabled = true, RecordTelemetry = false, MaxRecordingsGB = 4 },
            StartWithWindows = true,
        };
        var store = new SettingsStore(_dir);
        store.Save(original);
        Assert.Equal(original, new SettingsStore(_dir).Load());
    }

    [Fact]
    public void Normalize_clamps_ranges()
    {
        var hi = new AppSettings { Overlay = new OverlaySettings { Scale = 3, BackgroundOpacity = 2, ContentOpacity = 5 } }.Normalize();
        Assert.Equal(2.5, hi.Overlay.Scale);
        Assert.Equal(1.0, hi.Overlay.BackgroundOpacity);
        Assert.Equal(1.0, hi.Overlay.ContentOpacity);
        var lo = new AppSettings { Overlay = new OverlaySettings { Scale = 0.1, BackgroundOpacity = -1, ContentOpacity = 0.1 } }.Normalize();
        Assert.Equal(0.5, lo.Overlay.Scale);
        Assert.Equal(0.0, lo.Overlay.BackgroundOpacity);
        Assert.Equal(0.3, lo.Overlay.ContentOpacity);
    }

    [Fact]
    public void Invalid_hotkey_falls_back_to_default()
    {
        var s = new AppSettings { Hotkeys = new HotkeySettings { ToggleEdit = "F", ToggleVisible = "garbage", DebugMark = "Alt+F9" } }.Normalize();
        Assert.Equal("Ctrl+Shift+F", s.Hotkeys.ToggleEdit);
        Assert.Equal("Ctrl+Shift+H", s.Hotkeys.ToggleVisible);
        Assert.Equal("Alt+F9", s.Hotkeys.DebugMark);
    }

    [Fact]
    public void Invalid_hotkey_in_file_falls_back_on_load()
    {
        File.WriteAllText(SettingsPath, """{"hotkeys":{"toggleEdit":"nope"}}""");
        Assert.Equal("Ctrl+Shift+F", new SettingsStore(_dir).Load().Hotkeys.ToggleEdit);
    }

    [Fact]
    public void Corrupt_settings_are_quarantined()
    {
        File.WriteAllText(SettingsPath, "{ not json");
        var s = new SettingsStore(_dir).Load();
        Assert.Equal(new AppSettings().Normalize(), s);
        Assert.False(File.Exists(SettingsPath));
        Assert.True(File.Exists(SettingsPath + ".corrupt"));
    }

    [Fact]
    public void Json_null_object_is_quarantined()
    {
        File.WriteAllText(SettingsPath, "null");
        Assert.Equal(new AppSettings().Normalize(), new SettingsStore(_dir).Load());
        Assert.True(File.Exists(SettingsPath + ".corrupt"));
    }

    [Fact]
    public void Locked_file_gives_defaults_and_is_not_quarantined()
    {
        // FileShare.None makes the reader's open fail with IOException (a sharing violation on Windows, an flock
        // conflict on Unix), like an antivirus holding the file at startup.
        File.WriteAllText(SettingsPath, """{"overlay":{"scale":2}}""");
        var store = new SettingsStore(_dir);
        using (new FileStream(SettingsPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Equal(new AppSettings().Normalize(), store.Load());
            Assert.True(store.LastLoadWasFallback);
        }
        Assert.False(File.Exists(SettingsPath + ".corrupt"));
        Assert.Equal(2.0, store.Load().Overlay.Scale);
        Assert.False(store.LastLoadWasFallback);
    }

    [Fact]
    public void Only_an_unreadable_file_counts_as_a_fallback_load()
    {
        var store = new SettingsStore(_dir);
        store.Load(); // missing
        Assert.False(store.LastLoadWasFallback);
        File.WriteAllText(SettingsPath, "{ not json");
        store.Load(); // corrupt: quarantined, nothing of the user's is left to protect
        Assert.False(store.LastLoadWasFallback);
    }

    [Fact]
    public void Unreadable_path_gives_defaults_and_is_not_quarantined()
    {
        // Opening a directory as a file throws UnauthorizedAccessException on every OS.
        Directory.CreateDirectory(SettingsPath);
        var store = new SettingsStore(_dir);
        Assert.Equal(new AppSettings().Normalize(), store.Load());
        Assert.True(store.LastLoadWasFallback);
        Assert.True(Directory.Exists(SettingsPath));
        Assert.False(File.Exists(SettingsPath + ".corrupt"));
        Assert.False(Directory.Exists(SettingsPath + ".corrupt"));
    }

    [Theory] // a typo in one enum must not wipe the user's position and scale (the guide tells them to hand-edit renderBackend)
    [InlineData("\"layerd\"")]
    [InlineData("42")]
    [InlineData("true")]
    [InlineData("{}")]
    public void A_bad_enum_value_falls_back_for_that_property_only(string backend)
    {
        File.WriteAllText(SettingsPath, """{"overlay":{"scale":1.7,"offsetX":321,"renderBackend":""" + backend + """},"strategy":{"mode":"nope","reserveL":1.5}}""");
        var store = new SettingsStore(_dir);
        var s = store.Load();
        Assert.False(File.Exists(SettingsPath + ".corrupt"));
        Assert.True(File.Exists(SettingsPath));
        Assert.Equal(1.7, s.Overlay.Scale);
        Assert.Equal(321, s.Overlay.OffsetX);
        Assert.Equal(RenderBackend.Auto, s.Overlay.RenderBackend);
        Assert.Equal(LapsMode.Auto, s.Strategy.Mode);
        Assert.Equal(1.5, s.Strategy.ReserveL);
    }

    [Theory]
    [InlineData("\"layered\"", RenderBackend.Layered)]
    [InlineData("\"Layered\"", RenderBackend.Layered)]
    [InlineData("\"COMPOSITION\"", RenderBackend.Composition)]
    [InlineData("\"auto\"", RenderBackend.Auto)]
    public void Enum_values_are_read_ignoring_case(string backend, RenderBackend expected)
    {
        File.WriteAllText(SettingsPath, """{"overlay":{"renderBackend":""" + backend + "}}");
        Assert.Equal(expected, new SettingsStore(_dir).Load().Overlay.RenderBackend);
    }

    [Fact]
    public void Enums_are_still_written_in_camel_case()
    {
        var store = new SettingsStore(_dir);
        store.Save(new AppSettings { Overlay = new OverlaySettings { RenderBackend = RenderBackend.Layered } });
        Assert.Contains("\"renderBackend\": \"layered\"", File.ReadAllText(SettingsPath));
        Assert.Contains("\"mode\": \"auto\"", File.ReadAllText(SettingsPath));
    }

    [Fact]
    public void Out_of_range_strategy_value_is_clamped_not_fatal()
    {
        File.WriteAllText(SettingsPath, """{"strategy":{"meanWindow":99,"reserveL":-3}}""");
        var s = new SettingsStore(_dir).Load();
        Assert.Equal(16, s.Strategy.MeanWindow);
        Assert.Equal(0.0, s.Strategy.ReserveL);
        Assert.False(File.Exists(SettingsPath + ".corrupt"));
    }

    [Fact]
    public void Partial_file_keeps_defaults_for_missing_fields()
    {
        File.WriteAllText(SettingsPath, """{"overlay":{"scale":2}}""");
        var s = new SettingsStore(_dir).Load();
        Assert.Equal(2.0, s.Overlay.Scale);
        Assert.Equal(0.6, s.Overlay.BackgroundOpacity);
        Assert.Equal(5, s.Strategy.MeanWindow);
    }

    [Fact]
    public void Json_uses_camel_case_and_string_enums()
    {
        new SettingsStore(_dir).Save(new AppSettings());
        var text = File.ReadAllText(SettingsPath);
        Assert.Contains("\"renderBackend\": \"auto\"", text);
        Assert.Contains("\"mode\": \"auto\"", text);
        Assert.Contains("\"schemaVersion\": 3", text);
        Assert.Contains("\"meanWindow\": 5", text);
    }

    [Fact]
    public void Save_creates_missing_directory()
    {
        var nested = Path.Combine(_dir, "a", "b");
        new SettingsStore(nested).Save(new AppSettings());
        Assert.True(File.Exists(Path.Combine(nested, "settings.json")));
    }

    // ---- PRD v3 §9 / V3-9: schema 2 and the migration

    static string RepoFile(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FuelPace.sln"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return Path.Combine([dir.FullName, .. parts]);
    }

    [Fact] // V3-9
    public void V3_9_real_v1_file_migrates_to_v2_preserving_the_pilots_settings()
    {
        File.Copy(RepoFile("tests", "fixtures", "settings", "v1-real.json"), SettingsPath);
        var store = new SettingsStore(_dir);
        var s = store.Load();

        Assert.Equal(1, store.LastLoadMigratedFrom);
        Assert.False(store.LastLoadWasCorrupt);
        Assert.False(store.LastLoadWasFallback);
        Assert.Equal(3, s.SchemaVersion);
        Assert.Equal(@"\\.\DISPLAY1", s.Overlay.MonitorDeviceName);
        Assert.Equal(1804, s.Overlay.OffsetX);
        Assert.Equal(900, s.Overlay.OffsetY);
        Assert.Equal(1.66, s.Overlay.Scale);
        Assert.Equal(0.6, s.Overlay.BackgroundOpacity);
        Assert.Equal(1.0, s.Overlay.ContentOpacity);
        Assert.False(s.Overlay.AutoHide);
        Assert.False(s.Overlay.ShowPaceLine);
        Assert.Equal(new StrategyConfig(), s.Strategy);
        Assert.Equal("Ctrl+Shift+F", s.Hotkeys.ToggleEdit);
        Assert.Equal("Ctrl+Shift+H", s.Hotkeys.ToggleVisible);
        Assert.Equal("Ctrl+Shift+M", s.Hotkeys.DebugMark);
        Assert.True(s.Overlay.ShowDeltaBar);
        Assert.Equal(0.20, s.Overlay.DeltaBarScaleLpl);
        Assert.Equal(RedComplement.Pct, s.Overlay.RedComplement);
        Assert.True(s.Overlay.ShowAvgInSupport);

        var text = File.ReadAllText(SettingsPath);
        Assert.Contains("\"schemaVersion\": 3", text);
        Assert.Contains("\"showDeltaBar\": true", text);
        Assert.Contains("\"deltaBarScaleLpl\": 0.2", text);
        Assert.Contains("\"redComplement\": \"pct\"", text);
        Assert.Contains("\"showAvgInSupport\": true", text);
        Assert.DoesNotContain("showInsightLine", text);
        Assert.False(File.Exists(SettingsPath + ".corrupt"));
        Assert.Equal(s, new SettingsStore(_dir).Load()); // the rewritten file reads back the same, with no new migration
    }

    [Fact]
    public void A_v2_file_is_not_migrated_or_rewritten()
    {
        var store = new SettingsStore(_dir);
        store.Save(new AppSettings { Overlay = new OverlaySettings { Scale = 1.3 } });
        var before = File.GetLastWriteTimeUtc(SettingsPath);
        File.SetLastWriteTimeUtc(SettingsPath, before.AddMinutes(-5));
        var stamp = File.GetLastWriteTimeUtc(SettingsPath);
        Assert.Equal(1.3, store.Load().Overlay.Scale);
        Assert.Null(store.LastLoadMigratedFrom);
        Assert.Equal(stamp, File.GetLastWriteTimeUtc(SettingsPath));
    }

    [Theory] // no schemaVersion at all is a v1 (the app always wrote one, but a hand-made file may not have it)
    [InlineData("""{"overlay":{"scale":1.4}}""")]
    [InlineData("""{"schemaVersion":0,"overlay":{"scale":1.4}}""")]
    public void A_file_without_a_usable_schema_version_is_migrated(string json)
    {
        File.WriteAllText(SettingsPath, json);
        var store = new SettingsStore(_dir);
        Assert.Equal(1.4, store.Load().Overlay.Scale);
        Assert.NotNull(store.LastLoadMigratedFrom);
        Assert.Contains("\"schemaVersion\": 3", File.ReadAllText(SettingsPath));
    }

    [Fact]
    public void A_newer_schema_is_read_as_is_and_never_rewritten()
    {
        const string json = """{"schemaVersion":4,"overlay":{"scale":1.4,"futureField":7},"future":{"x":1}}""";
        File.WriteAllText(SettingsPath, json);
        var store = new SettingsStore(_dir);
        var s = store.Load();
        Assert.Equal(1.4, s.Overlay.Scale);
        Assert.Equal(4, s.SchemaVersion);
        Assert.Null(store.LastLoadMigratedFrom);
        Assert.Equal(json, File.ReadAllText(SettingsPath));
    }

    [Fact]
    public void A_file_that_could_not_be_read_is_never_written_over()
    {
        File.WriteAllText(SettingsPath, """{"schemaVersion":1,"overlay":{"scale":2}}""");
        var store = new SettingsStore(_dir);
        using (new FileStream(SettingsPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            store.Load(retryLocked: false);
            Assert.True(store.LastLoadWasFallback);
            Assert.Null(store.LastLoadMigratedFrom);
        }
        Assert.Contains("\"schemaVersion\":1", File.ReadAllText(SettingsPath));
    }

    [Fact]
    public void Corruption_is_reported_and_migration_status_is_reset_on_every_load()
    {
        var store = new SettingsStore(_dir);
        File.WriteAllText(SettingsPath, "{ not json");
        store.Load();
        Assert.True(store.LastLoadWasCorrupt);
        Assert.Null(store.LastLoadMigratedFrom);
        Assert.True(File.Exists(SettingsPath + ".corrupt"));
        store.Load(); // now missing
        Assert.False(store.LastLoadWasCorrupt);
    }

    [Fact]
    public void A_showInsightLine_in_an_old_file_is_ignored()
    {
        File.WriteAllText(SettingsPath, """{"schemaVersion":2,"overlay":{"showInsightLine":false,"scale":1.2}}""");
        Assert.Equal(1.2, new SettingsStore(_dir).Load().Overlay.Scale);
        Assert.False(File.Exists(SettingsPath + ".corrupt"));
    }

    [Theory]
    [InlineData(0.01, 0.05)]
    [InlineData(0.9, 0.50)]
    [InlineData(0.2349, 0.23)]
    [InlineData(double.NaN, 0.20)]
    [InlineData(double.PositiveInfinity, 0.50)]
    public void Delta_bar_scale_is_clamped_and_rounded_to_hundredths(double input, double expected)
        => Assert.Equal(expected, new OverlaySettings { DeltaBarScaleLpl = input }.Normalize().DeltaBarScaleLpl);

    [Theory]
    [InlineData("\"seconds\"", RedComplement.Seconds)]
    [InlineData("\"Pct\"", RedComplement.Pct)]
    [InlineData("\"percent\"", RedComplement.Pct)]
    [InlineData("3", RedComplement.Pct)]
    public void Red_complement_is_read_leniently_and_undefined_becomes_pct(string json, RedComplement expected)
    {
        File.WriteAllText(SettingsPath, """{"schemaVersion":2,"overlay":{"redComplement":""" + json + "}}");
        Assert.Equal(expected, new SettingsStore(_dir).Load().Overlay.RedComplement);
    }

    [Fact]
    public void A_failed_migration_write_keeps_the_original_file_and_returns_the_migrated_settings()
    {
        var original = File.ReadAllBytes(RepoFile("tests", "fixtures", "settings", "v1-real.json"));
        File.WriteAllBytes(SettingsPath, original);
        // A directory where the atomic write puts its temp file: the write fails with UnauthorizedAccessException on Linux and Windows alike.
        Directory.CreateDirectory(SettingsPath + ".tmp");
        var store = new SettingsStore(_dir);

        var s = store.Load();

        Assert.Equal(3, s.SchemaVersion);
        Assert.Equal(1, store.LastLoadMigratedFrom);
        Assert.Equal(1804, s.Overlay.OffsetX);
        Assert.Equal(1.66, s.Overlay.Scale);
        Assert.True(s.Overlay.ShowDeltaBar);
        Assert.Equal(original, File.ReadAllBytes(SettingsPath));
        Assert.False(File.Exists(SettingsPath + ".corrupt"));
    }

    // ---- PRD v3.1 §8 (Wave 0 contract: defaults, round trip; front D owns the ranges and the v2 → v3 migration)

    [Fact]
    public void V31_defaults()
    {
        var s = new SettingsStore(_dir).Load();
        Assert.Equal(new StopsSettings(), s.Stops);
        Assert.Equal((StopsMode.Auto, true, true, 1.0), (s.Stops.Mode, s.Stops.AutoPageOnPit, s.Stops.AutoPageOnCaution, s.Stops.SplashMarginLaps));
        Assert.Equal((TankMode.Auto, 100.0, 3.0, 1.0), (s.Stops.Tank, s.Stops.TankManualL, s.Stops.BoxAmberLaps, s.Stops.BoxRedLaps));
        Assert.Empty(s.WheelButtons);
        // Ctrl+Shift+Up/Down parse since front D
        Assert.Equal(("Ctrl+Shift+P", "Ctrl+Shift+Up", "Ctrl+Shift+Down", "Ctrl+Shift+0"),
            (s.Hotkeys.TogglePage, s.Hotkeys.StintPlus, s.Hotkeys.StintMinus, s.Hotkeys.StintAuto));
        Assert.Equal(new StopsConfig(), s.ToStopsConfig());
        Assert.Equal((3.0, 1.0), (s.ToGlanceConfig().BoxAmberLaps, s.ToGlanceConfig().BoxRedLaps));
    }

    [Fact]
    public void V31_settings_round_trip_with_value_equality()
    {
        var store = new SettingsStore(_dir);
        var dev = new Guid("6f1d2b61-d5a0-11cf-bfc7-444553540000");
        var s = new AppSettings
        {
            Stops = new StopsSettings { Mode = StopsMode.Off, Tank = TankMode.Manual, TankManualL = 120, BoxAmberLaps = 4 },
            WheelButtons = [new WheelBindingSettings { Command = OverlayCommand.StintPlus, Device = dev, Button = 7 }],
            Hotkeys = new HotkeySettings { TogglePage = "Ctrl+Alt+P" },
        };
        store.Save(s);
        var text = File.ReadAllText(SettingsPath);
        Assert.Contains("\"mode\": \"off\"", text);
        Assert.Contains("\"tank\": \"manual\"", text);
        Assert.Contains("\"command\": \"stintPlus\"", text);
        var back = store.Load();
        Assert.Null(store.LastLoadMigratedFrom);
        Assert.Equal(s.Normalize(), back);
        Assert.Equal(new StopsConfig { Auto = false, TankOverrideL = 120, BoxAmberLaps = 4 }, back.ToStopsConfig());
        Assert.NotEqual(back, back with { WheelButtons = [] });
    }

    [Fact]
    public void A_v2_file_loads_with_the_v31_defaults()
    {
        File.WriteAllText(SettingsPath, """{"schemaVersion":2,"overlay":{"scale":1.2},"hotkeys":{"toggleEdit":"Ctrl+Alt+E"}}""");
        var store = new SettingsStore(_dir);
        var s = store.Load();
        Assert.Equal(1.2, s.Overlay.Scale);
        Assert.Equal("Ctrl+Alt+E", s.Hotkeys.ToggleEdit);
        Assert.Equal(HotkeySettings.DefaultStintPlus, s.Hotkeys.StintPlus);
        Assert.Equal(new StopsSettings(), s.Stops);
        Assert.Equal(2, store.LastLoadMigratedFrom);
        Assert.Equal(3, s.SchemaVersion);
    }

    [Fact]
    public void Null_v31_sections_in_a_hand_edited_file_read_as_defaults()
    {
        File.WriteAllText(SettingsPath, """{"schemaVersion":3,"stops":null,"wheelButtons":[null,{"command":"nonsense","button":2}],"hotkeys":{"stintPlus":null}}""");
        var s = new SettingsStore(_dir).Load();
        Assert.Equal(new StopsSettings(), s.Stops);
        Assert.Equal(HotkeySettings.DefaultStintPlus, s.Hotkeys.StintPlus);
        Assert.Empty(s.WheelButtons); // the undefined command (and the null item) are dropped
        Assert.False(File.Exists(SettingsPath + ".corrupt"));
    }

    // ---- Front D: V31-11 (the real v2 file), the ranges, the mapping and the wheel bindings

    [Fact] // V31-11
    public void V31_11_v2_file_migrates_preserving_everything()
    {
        File.Copy(RepoFile("tests", "fixtures", "settings", "v2-real.json"), SettingsPath);
        var original = File.ReadAllText(SettingsPath);
        var store = new SettingsStore(_dir);
        var s = store.Load();

        Assert.Equal(2, store.LastLoadMigratedFrom);
        Assert.False(store.LastLoadWasCorrupt);
        Assert.False(store.LastLoadWasFallback);
        Assert.Equal(3, s.SchemaVersion);
        // every v2 value is still there
        Assert.Equal(@"\\.\DISPLAY1", s.Overlay.MonitorDeviceName);
        Assert.Equal((1603, 1237, 1.66), (s.Overlay.OffsetX, s.Overlay.OffsetY, s.Overlay.Scale));
        Assert.Equal((0.6, 1.0, false, false), (s.Overlay.BackgroundOpacity, s.Overlay.ContentOpacity, s.Overlay.ShowPaceLine, s.Overlay.AutoHide));
        Assert.Equal(RenderBackend.Auto, s.Overlay.RenderBackend);
        Assert.Equal((true, 0.2, RedComplement.Pct, true),
            (s.Overlay.ShowDeltaBar, s.Overlay.DeltaBarScaleLpl, s.Overlay.RedComplement, s.Overlay.ShowAvgInSupport));
        Assert.Equal(new StrategyConfig(), s.Strategy);
        Assert.Equal(("Ctrl+Shift+F", "Ctrl+Shift+H", "Ctrl+Shift+M"), (s.Hotkeys.ToggleEdit, s.Hotkeys.ToggleVisible, s.Hotkeys.DebugMark));
        Assert.Equal(new DebugSettings(), s.Debug);
        Assert.False(s.StartWithWindows);
        // the new sections hold the defaults
        Assert.Equal(new StopsSettings(), s.Stops);
        Assert.Empty(s.WheelButtons);
        Assert.Equal(("Ctrl+Shift+P", "Ctrl+Shift+Up", "Ctrl+Shift+Down", "Ctrl+Shift+0"),
            (s.Hotkeys.TogglePage, s.Hotkeys.StintPlus, s.Hotkeys.StintMinus, s.Hotkeys.StintAuto));

        // the old file is kept as .bak, byte for byte, and the new one is version 3 and reads back the same
        Assert.Equal(original, File.ReadAllText(SettingsPath + ".bak"));
        Assert.Contains("\"schemaVersion\": 3", File.ReadAllText(SettingsPath));
        Assert.False(File.Exists(SettingsPath + ".corrupt"));
        var again = new SettingsStore(_dir);
        Assert.Equal(s, again.Load());
        Assert.Null(again.LastLoadMigratedFrom);
    }

    [Fact]
    public void A_v1_file_also_gets_a_bak_copy_and_a_current_file_gets_none()
    {
        File.Copy(RepoFile("tests", "fixtures", "settings", "v1-real.json"), SettingsPath);
        new SettingsStore(_dir).Load();
        Assert.True(File.Exists(SettingsPath + ".bak"));
        File.Delete(SettingsPath + ".bak");
        new SettingsStore(_dir).Load(); // now version 3: nothing to migrate
        Assert.False(File.Exists(SettingsPath + ".bak"));
    }

    [Fact]
    public void A_newer_schema_file_is_not_migrated_and_gets_no_bak()
    {
        File.WriteAllText(SettingsPath, """{"schemaVersion":4,"overlay":{"scale":1.2}}""");
        var before = File.ReadAllText(SettingsPath);
        var store = new SettingsStore(_dir);
        store.Load();
        Assert.Null(store.LastLoadMigratedFrom);
        Assert.False(File.Exists(SettingsPath + ".bak"));
        Assert.Equal(before, File.ReadAllText(SettingsPath));
    }

    [Fact]
    public void Stops_settings_are_normalized()
    {
        static StopsSettings N(StopsSettings s) => new AppSettings { Stops = s }.Normalize().Stops;

        // margin 0..5
        Assert.Equal(0, N(new() { SplashMarginLaps = -2 }).SplashMarginLaps);
        Assert.Equal(5, N(new() { SplashMarginLaps = 9 }).SplashMarginLaps);
        Assert.Equal(1.5, N(new() { SplashMarginLaps = 1.5 }).SplashMarginLaps);
        Assert.Equal(1, N(new() { SplashMarginLaps = double.NaN }).SplashMarginLaps);
        // manual tank 1..500
        Assert.Equal(1, N(new() { TankManualL = 0 }).TankManualL);
        Assert.Equal(500, N(new() { TankManualL = 900 }).TankManualL);
        Assert.Equal(100, N(new() { TankManualL = double.NaN }).TankManualL);
        // BOX limits 0.5..10, amber above red
        var lim = N(new() { BoxAmberLaps = 50, BoxRedLaps = 0 });
        Assert.Equal((10.0, 0.5), (lim.BoxAmberLaps, lim.BoxRedLaps));
        lim = N(new() { BoxAmberLaps = 2, BoxRedLaps = 4 });
        Assert.True(lim.BoxAmberLaps > lim.BoxRedLaps);
        Assert.Equal(4, lim.BoxRedLaps);
        lim = N(new() { BoxAmberLaps = 2, BoxRedLaps = 2 });
        Assert.True(lim.BoxAmberLaps > lim.BoxRedLaps);
        lim = N(new() { BoxAmberLaps = 10, BoxRedLaps = 10 });
        Assert.Equal((10.0, 9.5), (lim.BoxAmberLaps, lim.BoxRedLaps));
        lim = N(new() { BoxAmberLaps = double.NaN, BoxRedLaps = double.NaN });
        Assert.Equal((3.0, 1.0), (lim.BoxAmberLaps, lim.BoxRedLaps));
        Assert.Equal(lim, N(lim)); // idempotent
        // an enum that is not a name (a typo in the file) falls back to the default
        Assert.Equal(StopsMode.Auto, N(new() { Mode = (StopsMode)42 }).Mode);
        Assert.Equal(TankMode.Auto, N(new() { Tank = (TankMode)(-1) }).Tank);
        // the booleans and the valid values are kept
        var kept = N(new() { Mode = StopsMode.Off, Tank = TankMode.Manual, AutoPageOnPit = false, AutoPageOnCaution = false });
        Assert.Equal((StopsMode.Off, TankMode.Manual, false, false), (kept.Mode, kept.Tank, kept.AutoPageOnPit, kept.AutoPageOnCaution));
    }

    [Fact]
    public void Stops_settings_from_a_hand_edited_file_are_normalized_on_load()
    {
        File.WriteAllText(SettingsPath, """{"schemaVersion":3,"stops":{"mode":"sideways","tank":"manual","tankManualL":9999,"splashMarginLaps":-1,"boxAmberLaps":0.1,"boxRedLaps":99}}""");
        var s = new SettingsStore(_dir).Load();
        Assert.Equal(StopsMode.Auto, s.Stops.Mode);
        Assert.Equal((TankMode.Manual, 500.0, 0.0), (s.Stops.Tank, s.Stops.TankManualL, s.Stops.SplashMarginLaps));
        Assert.True(s.Stops.BoxAmberLaps > s.Stops.BoxRedLaps);
        Assert.InRange(s.Stops.BoxRedLaps, 0.5, 10);
        Assert.InRange(s.Stops.BoxAmberLaps, 0.5, 10);
    }

    [Fact]
    public void Normalize_does_not_alias_the_previous_stops_or_bindings()
    {
        var dev = Guid.NewGuid();
        var a = new AppSettings { WheelButtons = [new WheelBindingSettings { Command = OverlayCommand.TogglePage, Device = dev, Button = 1 }] };
        var b = a.Normalize();
        Assert.NotSame(a.Stops, b.Stops);
        Assert.NotSame(a.WheelButtons[0], b.WheelButtons[0]);
        b.Stops.SplashMarginLaps = 4;
        b.WheelButtons[0].Button = 9;
        Assert.Equal(1, a.Stops.SplashMarginLaps);
        Assert.Equal(1, a.WheelButtons[0].Button);
    }

    [Fact]
    public void ToStopsConfig_maps_every_field()
    {
        var s = new AppSettings
        {
            Stops = new StopsSettings
            {
                Mode = StopsMode.Off, AutoPageOnPit = false, AutoPageOnCaution = false, SplashMarginLaps = 2.5,
                Tank = TankMode.Manual, TankManualL = 87.5, BoxAmberLaps = 4.5, BoxRedLaps = 2,
            },
        };
        var c = s.ToStopsConfig();
        Assert.False(c.Auto);
        Assert.Equal(2.5, c.SplashMarginLaps);
        Assert.Equal(87.5, c.TankOverrideL);
        Assert.Equal((4.5, 2.0), (c.BoxAmberLaps, c.BoxRedLaps));
        var g = s.ToGlanceConfig();
        Assert.Equal((4.5, 2.0), (g.BoxAmberLaps, g.BoxRedLaps));

        // automatic tank: the manual value is not used; mode on is Auto
        var auto = (s with { Stops = s.Stops with { Mode = StopsMode.Auto, Tank = TankMode.Auto } }).ToStopsConfig();
        Assert.True(auto.Auto);
        Assert.True(double.IsNaN(auto.TankOverrideL));
    }

    [Fact]
    public void Wheel_bindings_round_trip()
    {
        var store = new SettingsStore(_dir);
        var d1 = new Guid("6f1d2b61-d5a0-11cf-bfc7-444553540000");
        var d2 = new Guid("11111111-2222-3333-4444-555555555555");
        var s = new AppSettings
        {
            WheelButtons =
            [
                new WheelBindingSettings { Command = OverlayCommand.TogglePage, Device = d1, Button = 3 },
                new WheelBindingSettings { Command = OverlayCommand.StintAuto, Device = d2, Button = 0 },
            ],
        };
        store.Save(s);
        var back = store.Load();
        Assert.Equal(2, back.WheelButtons.Count);
        Assert.Equal((OverlayCommand.TogglePage, d1, 3), (back.WheelButtons[0].Command, back.WheelButtons[0].Device, back.WheelButtons[0].Button));
        Assert.Equal((OverlayCommand.StintAuto, d2, 0), (back.WheelButtons[1].Command, back.WheelButtons[1].Device, back.WheelButtons[1].Button));
        Assert.Equal(s, back);
        Assert.Contains("\"command\": \"togglePage\"", File.ReadAllText(SettingsPath));
    }

    [Fact]
    public void Wheel_bindings_keep_one_per_command_and_drop_the_unusable()
    {
        var d = Guid.NewGuid();
        var s = new AppSettings
        {
            WheelButtons =
            [
                new WheelBindingSettings { Command = OverlayCommand.StintPlus, Device = d, Button = 1 },
                new WheelBindingSettings { Command = OverlayCommand.StintPlus, Device = d, Button = 2 }, // the later one wins
                new WheelBindingSettings { Command = OverlayCommand.None, Device = d, Button = 3 },
                new WheelBindingSettings { Command = (OverlayCommand)255, Device = d, Button = 3 },
                new WheelBindingSettings { Command = OverlayCommand.StintMinus, Device = d, Button = -1 },
                new WheelBindingSettings { Command = OverlayCommand.StintAuto, Device = Guid.Empty, Button = 4 },
                new WheelBindingSettings { Command = OverlayCommand.TogglePage, Device = d, Button = 5 },
            ],
        };
        var n = s.Normalize().WheelButtons;
        Assert.Equal([(OverlayCommand.StintPlus, 2), (OverlayCommand.TogglePage, 5)], n.Select(b => (b.Command, b.Button)).ToArray());
    }
}
