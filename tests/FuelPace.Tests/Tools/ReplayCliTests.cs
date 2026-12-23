using FuelPace.Core.Storage;
using FuelPace.Core.Telemetry;
using FuelPace.Replay;

namespace FuelPace.Tests.Tools;

public class ReplayCliTests
{
    [Fact]
    public void Prints_laps_and_summary_for_synthetic_file()
    {
        var path = Fixtures.TempPath(".ibt");
        var profiles = Fixtures.TempPath(".d");
        try
        {
            SyntheticRace.WriteIbt(path, 5, withCarIdx: false);
            var sw = new StringWriter();
            int code = ReplayCli.Run([path, "--capture", "--profiles", profiles], sw);
            var text = sw.ToString();
            Assert.True(code == 0, text);
            Assert.Contains("lap 2", text);
            Assert.Contains("✓", text);
            Assert.Contains("ALVO", text);
            Assert.Contains("Baseline", text);
            Assert.NotEmpty(Directory.GetFiles(Path.Combine(profiles, "profiles"), "*.json"));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Trim_subcommand_writes_the_requested_window()
    {
        var input = Fixtures.TempPath(".ibt");
        var output = Fixtures.TempPath(".ibt");
        try
        {
            SyntheticRace.WriteIbt(input, 3, withCarIdx: true);
            var sw = new StringWriter();
            Assert.True(ReplayCli.Run(["trim", input, "--from", "10", "--to", "20.5", "--out", output], sw) == 0, sw.ToString());
            using var src = new IbtTelemetrySource(output);
            var f = new TelemetryFrame();
            int n = 0;
            while (src.TryRead(ref f) == ReadResult.Frame) { Assert.InRange(f.SessionTime, 10, 20.5); n++; }
            Assert.InRange(n, 600, 640);
        }
        finally { File.Delete(input); File.Delete(output); }
    }

    [Fact]
    public void Trim_subcommand_rejects_missing_options()
    {
        var sw = new StringWriter();
        Assert.Equal(2, ReplayCli.Run(["trim", "x.ibt", "--from", "1"], sw));
        Assert.Contains("usage:", sw.ToString());
    }

    [Fact]
    public void Capture_without_profiles_writes_to_a_temporary_root_and_prints_it()
    {
        var path = Fixtures.TempPath(".ibt");
        string? root = null;
        try
        {
            SyntheticRace.WriteIbt(path, 5, withCarIdx: false);
            var sw = new StringWriter();
            Assert.Equal(0, ReplayCli.Run([path, "--capture"], sw));
            var line = sw.ToString().Split('\n').Select(l => l.TrimEnd('\r'))
                .Single(l => l.StartsWith(ReplayCli.TempProfilesPrefix, StringComparison.Ordinal));
            root = line[ReplayCli.TempProfilesPrefix.Length..];
            Assert.StartsWith(Path.GetFullPath(Path.GetTempPath()), Path.GetFullPath(root));
            Assert.NotEqual(Path.GetFullPath(ProfileStore.DefaultRoot), Path.GetFullPath(root));
            Assert.NotEmpty(Directory.GetFiles(Path.Combine(root, "profiles"), "*.json"));
        }
        finally
        {
            File.Delete(path);
            if (root is not null && Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Marks_invalid_laps_with_reasons()
    {
        var path = Fixtures.TempPath(".ibt");
        try
        {
            SyntheticRace.WriteIbt(path, 6, withCarIdx: true);
            var sw = new StringWriter();
            Assert.Equal(0, ReplayCli.Run([path], sw));
            Assert.Contains("✗ incident", sw.ToString());
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Missing_file_returns_2()
    {
        var sw = new StringWriter();
        Assert.Equal(2, ReplayCli.Run([Path.Combine(Path.GetTempPath(), "nope-" + Guid.NewGuid().ToString("N") + ".ibt")], sw));
    }

    [Theory]
    [InlineData("--speed", "7")]
    [InlineData("--bogus")]
    [InlineData("--profiles")]
    [InlineData("--stops")]
    [InlineData("--stops", "maybe")]
    public void Invalid_arguments_return_2(params string[] extra)
    {
        var path = Fixtures.TempPath(".ibt");
        try
        {
            SyntheticRace.WriteIbt(path, 2, withCarIdx: false);
            Assert.Equal(2, ReplayCli.Run([path, .. extra], new StringWriter()));
        }
        finally { File.Delete(path); }
    }

    /// <summary>The synthetic one-hour race (180 laps of 2.4 L, an 80 L tank) with its baseline profile under
    /// <paramref name="profiles"/>: it cannot reach the flag without stopping, so stops mode turns on after a lap.</summary>
    static string SyntheticWithProfile(string path, string profiles, int laps)
    {
        SyntheticRace.WriteIbt(path, laps, withCarIdx: true);
        new ProfileStore(profiles).Save(SyntheticRace.Profile(SessionInfoParser.Parse(SyntheticRace.Yaml)));
        return path;
    }

    [Fact] // PRD v3.1 (integration): --stops off is the v3 output; auto (the app default) prints the planner's line
    public void Stops_mode_line_only_with_stops_auto()
    {
        var path = Fixtures.TempPath(".ibt");
        var profiles = Fixtures.TempPath(".d");
        try
        {
            SyntheticWithProfile(path, profiles, 4);
            var off = new StringWriter();
            Assert.Equal(0, ReplayCli.Run([path, "--profiles", profiles, "--stops", "off"], off));
            Assert.DoesNotContain("PARADAS", off.ToString());
            Assert.Contains("[PIT]", off.ToString()); // the v3 answer for a race that needs stops

            var auto = new StringWriter();
            Assert.Equal(0, ReplayCli.Run([path, "--profiles", profiles], auto));
            Assert.Contains("  PARADAS ", auto.ToString());
            Assert.Contains("box em ", auto.ToString());
            // feedback 2026-12-22 (D6): the goal, the plan's L/lap and the NO BOX line
            var line = auto.ToString().Split('\n').First(l => l.StartsWith("  PARADAS "));
            Assert.Contains("  meta ", line);
            Assert.Contains("  c ", line);
            Assert.Contains("  NO BOX ", line);
        }
        finally
        {
            File.Delete(path);
            if (Directory.Exists(profiles)) Directory.Delete(profiles, recursive: true);
        }
    }

    [Fact] // the usage promises a read-only replay without --capture: the pit values learned on lap 5 are not written
    public void Replay_without_capture_does_not_write_learned_pit_values()
    {
        var path = Fixtures.TempPath(".ibt");
        var profiles = Fixtures.TempPath(".d");
        try
        {
            SyntheticWithProfile(path, profiles, 7);
            var file = Assert.Single(Directory.GetFiles(Path.Combine(profiles, "profiles"), "*.json"));
            string before = File.ReadAllText(file);
            var sw = new StringWriter();
            Assert.Equal(0, ReplayCli.Run([path, "--profiles", profiles], sw));
            Assert.Equal(before, File.ReadAllText(file));
            Assert.Single(Directory.GetFiles(Path.Combine(profiles, "profiles"), "*.json"));
        }
        finally
        {
            File.Delete(path);
            if (Directory.Exists(profiles)) Directory.Delete(profiles, recursive: true);
        }
    }

    [Fact]
    public void No_arguments_returns_2() => Assert.Equal(2, ReplayCli.Run([], new StringWriter()));

    [Fact]
    public void Zolder_fixture_with_capture()
    {
        var path = Fixtures.RequireZolder();
        var profiles = Fixtures.TempPath(".d");
        var sw = new StringWriter();
        Assert.Equal(0, ReplayCli.Run([path, "--capture", "--profiles", profiles], sw));
        var text = sw.ToString();
        Assert.Contains("lap 16", text);
        Assert.Contains("Baseline", text);
    }
}
