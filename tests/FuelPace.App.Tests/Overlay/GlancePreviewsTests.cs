using FuelPace.App.Overlay;
using FuelPace.Core.Display;
using FuelPace.Core.Strategy;

namespace FuelPace.App.Tests.Overlay;

/// <summary>PRD v3 V3-10 (generation): the review previews and the files tools/FuelPace.Preview writes.</summary>
public sealed class GlancePreviewsTests
{
    static readonly string[] Expected = ["vermelho", "azul", "pit", "compacto", "inativo", "saturado", "sem-barra", "edicao", "escala-250"];

    static GlancePreview Get(string name) => GlancePreviews.All.Single(p => p.Name == name);

    static string[] Texts(GlancePreview p)
    {
        var d = new DrawList();
        var v = p.View;
        GlanceLayout.Build(in v, p.Options, new FixedMetricsMeasurer(), d);
        var r = new List<string>();
        foreach (var c in d.Commands)
            if (c.Kind == CommandKind.Text) r.Add(new string(d.TextOf(in c)));
        return [.. r];
    }

    [Fact]
    public void Previews_cover_the_mocks_and_the_edge_cases()
    {
        Assert.Equal(Expected, GlancePreviews.All.Select(p => p.Name));
    }

    [Fact]
    public void Previews_use_the_V3_3_numbers()
    {
        var red = Texts(Get("vermelho"));
        foreach (var t in new[] { "ECONOMIZE", "0.08", "−3%", "2.38", "2.39", "2.37", "74.0", " L·31.0 v·falta 32.0", "ALVO", "2.30" })
            Assert.Contains(t, red);
        Assert.Equal((sbyte)8, Get("vermelho").View.BarMarkerQ);
        Assert.Equal((sbyte)9, Get("vermelho").View.BarGhostQ);

        var blue = Texts(Get("azul"));
        foreach (var t in new[] { "OK", "FOLGA", "2.7", "L", "2.36", "2.37", " L·31.0 v·falta 30.0", "ATÉ", "2.45" })
            Assert.Contains(t, blue);
        Assert.Equal((sbyte)-9, Get("azul").View.BarMarkerQ);
        Assert.Equal((sbyte)-8, Get("azul").View.BarGhostQ);

        var pit = Texts(Get("pit"));
        foreach (var t in new[] { "PIT", "FALTAM", "2.3", " L·31.0 v", "falta 34.0", "alvo 2.16 ·", "MÍN", "2.23" })
            Assert.Contains(t, pit);
        Assert.False(Get("pit").View.ShowBar);

        var compact = Get("compacto");
        Assert.Equal(GlanceMode.Compact, compact.View.Mode);
        Assert.Equal(DecisionKind.None, compact.View.Decision);
        foreach (var t in new[] { "74.0", "dá 25 v · 45 min", "2.91", "2.92", "REC 4/9" })
            Assert.Contains(t, Texts(compact));

        var sat = Get("saturado").View;
        Assert.Equal((sbyte)sat.BarSteps, sat.BarMarkerQ);
        Assert.Equal(StatusPills.Rec | StatusPills.BopMismatch | StatusPills.Caution, sat.Pills);
        Assert.Contains("~2.30", Texts(Get("saturado")));
        Assert.False(Get("sem-barra").View.ShowBar);
        Assert.True(Get("edicao").Options.EditMode);
        Assert.Equal(2, Get("edicao").Options.Scale);
        Assert.Equal(2.5, Get("escala-250").Options.Scale);
        Assert.Equal(GlanceMode.Inactive, Get("inativo").View.Mode);
    }

    [Theory] // V3-3 / V3-10: the hand-made mock views are exactly what the builder makes of the V3-3 engine outputs
    [InlineData("vermelho")]
    [InlineData("azul")]
    [InlineData("pit")]
    [InlineData("compacto")]
    public void The_builder_makes_the_mock_views_from_the_V3_3_inputs(string name)
    {
        var input = GlancePreviews.Inputs[name];
        var built = GlanceViewBuilder.Build(in input, GlancePreviews.SampleConfig);
        Assert.Equal(Get(name).View, built);
    }

    [Fact] // B1: the inactive preview is what the app draws in the box, not a hand-made view
    public void The_inactive_preview_is_what_the_engine_and_builder_make()
    {
        var i = new StrategyInput
        {
            SessionTime = 100, FuelL = 74, LapDistPct = 0, LapProjectionL = double.NaN, LastLapL = 2.39, StintMeanL = 2.37,
            StintMeanLapS = 80.14, LastLapTimeS = 79.51, SessionTimeRemain = double.NaN, LeaderPaceS = double.NaN,
            LeaderLapDistPct = double.NaN, EstLapTimeS = double.NaN, IsRaceSession = true, SessionLapsRemainEx = 31,
            Race = RaceKind.Laps, Inactive = true,
        };
        var h = new SignalHysteresis();
        var engine = FuelStrategyEngine.Compute(in i, null, new StrategyConfig(), ref h);
        Assert.Equal(engine, GlancePreviews.InactiveInput);
        var built = GlanceViewBuilder.Build(in engine, GlancePreviews.SampleConfig);
        Assert.Equal(built, Get("inativo").View);
        var texts = Texts(Get("inativo"));
        Assert.Equal(["74.0", "L", "dá 31 v · 41 min"], texts);
    }

    [Fact]
    public void The_V3_3_inputs_are_the_mock_numbers()
    {
        Assert.Equal(new GlanceConfig(0.5, 0.20, false, true, true), GlancePreviews.SampleConfig);
        Assert.Equal(["azul", "compacto", "pit", "vermelho"], GlancePreviews.Inputs.Keys.Order(StringComparer.Ordinal));
        foreach (var (name, s) in GlancePreviews.Inputs)
        {
            Assert.Equal(74.0, s.FuelL);
            if (name == "compacto") continue;
            Assert.Equal((2.37, 2.23), (s.MeanL, s.FeasibleMinL));
            Assert.Equal(73.5 / s.LapsRemaining, s.TargetL, 12); // A = (C − res) / L_rest
        }
    }

    [Fact]
    public void Preview_writes_one_svg_per_preview()
    {
        string dir = Path.Combine(Path.GetTempPath(), "fuelpace-glance-" + Guid.NewGuid().ToString("N"));
        try
        {
            int n = GlancePreviews.WriteAll(dir);
            Assert.Equal(Expected.Length, n);
            var files = Directory.GetFiles(dir).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToArray();
            Assert.Equal(Expected.Select(e => e + ".svg").Order(StringComparer.Ordinal), files);
            foreach (var f in Directory.GetFiles(dir))
            {
                string svg = File.ReadAllText(f);
                Assert.StartsWith("<svg", svg);
                Assert.Contains("#3A4552", svg); // the game-scene backdrop
            }
            Assert.Contains("ECONOMIZE", File.ReadAllText(Path.Combine(dir, "vermelho.svg")));
            Assert.Contains("<polygon points=", File.ReadAllText(Path.Combine(dir, "saturado.svg")).Split("<g ")[1]);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Committed_previews_match_the_generator()
    {
        string repo = AppContext.BaseDirectory;
        while (repo.Length > 0 && !File.Exists(Path.Combine(repo, "FuelPace.sln"))) repo = Path.GetDirectoryName(repo) ?? "";
        Assert.NotEqual("", repo);
        string dir = Path.Combine(repo, "docs", "v3", "preview");
        foreach (var name in Expected)
        {
            string committed = File.ReadAllText(Path.Combine(dir, name + ".svg")).ReplaceLineEndings("\n");
            Assert.Equal(GlancePreviews.Svg(Get(name)), committed);
        }
    }

    // ---- PRD v3.1 V31-12: the three stops-mode previews ----

    static readonly string[] ExpectedV31 = ["p1-stint-azul", "p1-stint-vermelho", "p1-stint-box-vermelho", "p1-stint-ultima-parada", "p1-stint-meta", "p2-prova"];

    static GlancePreview GetV31(string name) => GlancePreviews.V31.Single(p => p.Name == name);

    static string[] V31Texts(GlancePreview p)
    {
        var d = new DrawList();
        if (p.Race is { } r) RaceLayout.Build(in r, p.Options, new FixedMetricsMeasurer(), d);
        else { var v = p.View; GlanceLayout.Build(in v, p.Options, new FixedMetricsMeasurer(), d); }
        var list = new List<string>();
        foreach (var c in d.Commands)
            if (c.Kind == CommandKind.Text) list.Add(new string(d.TextOf(in c)));
        return [.. list];
    }

    [Fact]
    public void V31_previews_are_the_three_of_the_spec_and_the_red_chip()
    {
        Assert.Equal(ExpectedV31, GlancePreviews.V31.Select(p => p.Name));
    }

    [Fact]
    public void V31_2_blue_preview_has_the_page_one_numbers()
    {
        var p = GetV31("p1-stint-azul");
        var v = p.View;
        Assert.Equal((true, 41.1f, 41.0f, BoxLevel.Neutral), (v.IsStops, v.LapsPossible, v.BoxIn, v.Box));
        Assert.Equal((DecisionKind.Ok, 41.0f, 2.38f, 0.05f), (v.Decision, v.DecisionValue, v.Target, v.PlusOneSave));
        var t = V31Texts(p);
        foreach (var s in new[] { "OK", "BOX EM", "41.0", "v", "+1 v −0.05", "98.0", " L · ", "BOX", " em 41.0", "ATÉ", "2.38", "JANELA", "REC 4/9" })
            Assert.Contains(s, t);
    }

    [Fact] // feedback 2026-12-19 / 2026-12-22: the Monza numbers, end of lap 77 of 85: what to put in at the last stop
    public void The_last_stop_preview_says_what_to_put_in()
    {
        var t = V31Texts(GetV31("p1-stint-ultima-parada"));
        foreach (var s in new[] { "OK", "BOX EM", "6.0", "v", "NO BOX: PÔR 9 L · ÚLTIMA PARADA", "BOX", " em 6.0" })
            Assert.Contains(s, t);
        Assert.DoesNotContain("FOLGA", t);
    }

    [Fact] // feedback 2026-12-22: Daytona, lap 4: one stop less is the plan; red, the box at the end of lap 17, and it fills
    public void The_goal_preview_saves_for_one_stop_less()
    {
        var p = GetV31("p1-stint-meta");
        Assert.Equal(DecisionKind.Economize, p.View.Decision);
        var t = V31Texts(p);
        foreach (var s in new[] { "ECONOMIZE", "0.09", "NO BOX: CHEIO · ÚLTIMA PARADA", "BOX", " em 14.0" })
            Assert.Contains(s, t);
    }

    [Fact]
    public void V31_2_red_preview_is_after_plus_one()
    {
        var p = GetV31("p1-stint-vermelho");
        var v = p.View;
        Assert.Equal((DecisionKind.Economize, 0.05f, (sbyte)-2, 2.32f), (v.Decision, v.DecisionValue, v.ComplementPct, v.Target));
        Assert.Equal((sbyte)5, v.BarMarkerQ);
        Assert.Equal(42.0f, v.BoxIn);
        var t = V31Texts(p);
        foreach (var s in new[] { "ECONOMIZE", "0.05", "−2%", " em 42.0", "ALVO", "2.32" })
            Assert.Contains(s, t);
        Assert.DoesNotContain(t, x => x.StartsWith("+1 v"));
    }

    [Fact] // PRD v3.1 §5.1 (integration): the last lap of the stint, Lr_stint = 1.0, shows the red chip without "em"
    public void V31_red_box_chip_preview_is_the_box_lap()
    {
        var p = GetV31("p1-stint-box-vermelho");
        var v = p.View;
        Assert.Equal((true, 1.0f, BoxLevel.Red), (v.IsStops, v.BoxIn, v.Box));
        var t = V31Texts(p);
        Assert.Contains("BOX esta volta", t);
        Assert.DoesNotContain(t, x => x.StartsWith(" em "));
    }

    [Fact]
    public void V31_3_page_two_preview_has_the_race_numbers()
    {
        var p = GetV31("p2-prova");
        var r = p.Race!.Value;
        Assert.Equal((RaceHeadline.Stops, (short)7, 6.6f, (short)652), (r.Headline, r.Stops, r.StopsExact, r.NeedL));
        var t = V31Texts(p);
        foreach (var s in new[] { "PARADAS", "7", "(6.6)", "faltam 652 L", "−1 PARADA", "2.19", "−8%", "✗", "7–25 v", "CHEIO", "2.37 · 2.41 · 2.39*", "P2" })
            Assert.Contains(s, t);
    }

    [Fact]
    public void V31_inputs_make_the_views()
    {
        var blue = GlancePreviews.V31Inputs["p1-stint-azul"];
        Assert.Equal(98.0, blue.FuelL);
        Assert.Equal(GetV31("p1-stint-azul").View, GlanceViewBuilder.Build(in blue, GlancePreviews.SampleConfig));
        var red = GlancePreviews.V31Inputs["p1-stint-vermelho"];
        Assert.Equal(GetV31("p1-stint-vermelho").View, GlanceViewBuilder.Build(in red, GlancePreviews.SampleConfig));
        var race = GlancePreviews.V31Inputs["p2-prova"];
        Assert.Equal(GetV31("p2-prova").Race, RaceViewBuilder.Build(in race));
    }

    [Fact]
    public void V31_previews_are_written_without_error()
    {
        string dir = Path.Combine(Path.GetTempPath(), "fuelpace-v31-" + Guid.NewGuid().ToString("N"));
        try
        {
            int n = GlancePreviews.WriteAllV31(dir);
            Assert.Equal(ExpectedV31.Length, n);
            var files = Directory.GetFiles(dir).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToArray();
            Assert.Equal(ExpectedV31.Select(e => e + ".svg").Order(StringComparer.Ordinal), files);
            foreach (var f in Directory.GetFiles(dir))
            {
                string svg = File.ReadAllText(f);
                Assert.StartsWith("<svg", svg);
                Assert.Contains("#3A4552", svg);
            }
            Assert.Contains("PARADAS", File.ReadAllText(Path.Combine(dir, "p2-prova.svg")));
            Assert.Contains("BOX", File.ReadAllText(Path.Combine(dir, "p1-stint-azul.svg")));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Committed_V31_previews_match_the_generator()
    {
        string repo = AppContext.BaseDirectory;
        while (repo.Length > 0 && !File.Exists(Path.Combine(repo, "FuelPace.sln"))) repo = Path.GetDirectoryName(repo) ?? "";
        Assert.NotEqual("", repo);
        string dir = Path.Combine(repo, "docs", "v3.1", "preview");
        foreach (var name in ExpectedV31)
        {
            string committed = File.ReadAllText(Path.Combine(dir, name + ".svg")).ReplaceLineEndings("\n");
            Assert.Equal(GlancePreviews.Svg(GetV31(name)), committed);
        }
    }
}
