using System.Text;
using FuelPace.Core.Display;
using FuelPace.Core.Strategy;

namespace FuelPace.App.Overlay;

/// <summary>One v3 review preview: a fixed view and options.</summary>
public sealed record GlancePreview(string Name, GlanceView View, OverlayViewOptions Options, RaceView? Race = null);

/// <summary>
/// The v3 review previews (PRD v3 V3-10, §11.4): the four mocks (screens 9–12) with the V3-3 numbers, plus the edge cases
/// (inactive, saturated bar with every pill, bar off, edit mode, 250 %). tools/FuelPace.Preview writes them as SVG into
/// <c>docs/v3/preview</c>. The mock views are built by hand so those previews do not depend on the builder; <see cref="Inputs"/>
/// holds the V3-3 engine outputs behind the four mocks, and a test checks that the builder makes exactly these views of them.
/// The inactive one comes from the builder (<see cref="InactiveInput"/>), so it shows what the app really draws in the box.
/// </summary>
public static class GlancePreviews
{
    /// <summary>Padding around the overlay in the SVG, over the game-scene backdrop.</summary>
    public const int Padding = 40;

    /// <summary>V3-3: the display settings of the mocks (res 0.5, S 0.20, complement in %, bar and MÉD on).</summary>
    public static GlanceConfig SampleConfig { get; } = GlanceConfig.Default;

    /// <summary>
    /// V3-3: the engine outputs behind <c>vermelho</c>, <c>azul</c>, <c>pit</c> and <c>compacto</c> (res 0.5, MÉD 2.37,
    /// lim 2.23, C 74.0; A = (C − res) / L_rest). The Settings window builds its live preview from <c>azul</c>, so the Layout
    /// options (bar, scale, MÉD) show through the same builder the overlay uses.
    /// </summary>
    public static IReadOnlyDictionary<string, OverlayState> Inputs { get; } = BuildInputs();

    /// <summary>
    /// The engine output behind <c>inativo</c>: in the box during the race of the mocks (C 74.0, stint MÉD 2.37 at
    /// 80.14 s). The inactive path exposes only the fuel, the mean and the pace (PRD v3 §6.5), so the preview is built by
    /// the builder from it rather than by hand.
    /// </summary>
    public static OverlayState InactiveInput { get; } = new()
    {
        State = SignalState.Inactive, FuelL = 74.0, MeanL = 2.37, PaceS = 80.14,
        LapsRemaining = double.NaN, LapProjectionL = double.NaN, LastLapL = double.NaN, TargetL = double.NaN, FeasibleMinL = double.NaN,
        AutonomyLaps = double.NaN, AutonomyMin = double.NaN, FuelVsTimeB = double.NaN,
        LastLapTimeS = double.NaN, MeanLapTimeS = double.NaN, BaselineLapTimeS = double.NaN, Insight = new Insight(InsightKind.None),
    };

    /// <summary>
    /// PRD v3.1 V31-2 and V31-3 (fixture: res 0.5, cap 100, MÉD 2.37, lim 2.23): the engine and planner outputs behind
    /// <c>p1-stint-azul</c> (C 98.0, X = 140), <c>p1-stint-vermelho</c> (after +1: X = 141), <c>p1-stint-box-vermelho</c>
    /// (the box lap, Lr_stint = 1.0, C 3.0) and <c>p2-prova</c> (Lr 300, C 60.0).
    /// </summary>
    public static IReadOnlyDictionary<string, OverlayState> V31Inputs { get; } = BuildV31Inputs();

    /// <summary>The previews; declared after the inputs above, which the static initializers must have set first.</summary>
    public static IReadOnlyList<GlancePreview> All { get; } = Build();

    /// <summary>The three PRD v3.1 previews (V31-12) and the red chip, built by the builders from <see cref="V31Inputs"/>.</summary>
    public static IReadOnlyList<GlancePreview> V31 { get; } = BuildV31();

    static Dictionary<string, OverlayState> BuildInputs()
    {
        const double N = double.NaN;
        var red = new OverlayState
        {
            State = SignalState.Red, FuelL = 74.0, LapsRemaining = 32, LapProjectionL = 2.38, LastLapL = 2.39, MeanL = 2.37,
            TargetL = 73.5 / 32, FeasibleMinL = 2.23, AutonomyLaps = N, AutonomyMin = N, PaceS = 80.14, FuelVsTimeB = N,
            LastLapTimeS = 79.51, MeanLapTimeS = 80.14, BaselineLapTimeS = 80.12, Insight = new Insight(InsightKind.None),
        };
        var blue = red;
        blue.State = SignalState.Blue;
        blue.LapsRemaining = 30;
        blue.LapProjectionL = 2.36;
        blue.LastLapL = 2.37;
        blue.TargetL = 73.5 / 30;
        var pit = red;
        pit.State = SignalState.NotFeasible;
        pit.LapsRemaining = 34;
        pit.TargetL = 73.5 / 34;
        // no baseline (screen 12): MÉD 2.92 → dá 25 v; 108 s laps → 45 min
        var compact = new OverlayState
        {
            State = SignalState.NoBaseline, FuelL = 74.0, LapsRemaining = N, LapProjectionL = 2.91, LastLapL = 2.91, MeanL = 2.92,
            TargetL = N, FeasibleMinL = N, AutonomyLaps = N, AutonomyMin = N, PaceS = 108, FuelVsTimeB = N,
            LastLapTimeS = N, MeanLapTimeS = N, BaselineLapTimeS = N, Recording = true, RecValid = 4, RecTotal = 9,
            Insight = new Insight(InsightKind.None),
        };
        return new(StringComparer.Ordinal) { ["vermelho"] = red, ["azul"] = blue, ["pit"] = pit, ["compacto"] = compact };
    }

    static Dictionary<string, OverlayState> BuildV31Inputs()
    {
        const double N = double.NaN;
        OverlayState Page(SignalState state, double lr, double plusOne, int x, StopsPills pills) => new()
        {
            State = state, FuelL = 98.0, LapsRemaining = lr, LapProjectionL = 2.37, LastLapL = 2.37, MeanL = 2.37,
            TargetL = 97.5 / lr, FeasibleMinL = 2.23, AutonomyLaps = N, AutonomyMin = N, PaceS = 80.14, FuelVsTimeB = N,
            LastLapTimeS = 79.51, MeanLapTimeS = 80.14, BaselineLapTimeS = 80.12, Recording = true, RecValid = 4, RecTotal = 9,
            Insight = new Insight(InsightKind.None),
            Stops = new StopsState
            {
                Mode = PlanMode.Stops, PlanMeanL = 2.37, BoxLapsRemaining = lr, PlusOneSaveL = plusOne, BoxLap = x,
                BoxLapManual = x != 140, Pills = pills, Outlook = RaceOutlook.None,
            },
        };
        var blue = Page(SignalState.Blue, 41, 2.37 - 97.5 / 42, 140, StopsPills.Window);
        var red = Page(SignalState.Red, 42, N, 141, StopsPills.Window);
        // the box lap: Lr_stint = 1.0 with 3.0 L (2.5 L over the reserve for one lap): the red "BOX esta volta" chip
        var box = Page(SignalState.Blue, 1, N, 140, StopsPills.Window);
        box.FuelL = 3.0;
        box.TargetL = 2.5;
        // feedback 2026-12-19 (Monza, end of lap 77 of 85): 1.8 L spare at the box on lap 83, 5.4 L short of the flag
        var last = Page(SignalState.Blue, 5.98, N, 83, StopsPills.Window);
        last.Recording = false;
        last.FuelL = 23.85;
        last.LapProjectionL = last.LastLapL = last.MeanL = last.Stops.PlanMeanL = 3.60;
        last.FeasibleMinL = 3.48;
        last.TargetL = 23.35 / 5.98;
        // feedback 2026-12-22: page 1 says what to put in, page 2's PRÓX: 5.40 + one lap of margin (3.60) = PÔR 9 L
        last.Stops.Outlook = RaceOutlook.None with
        {
            Available = true, Stops = 1, GoalStops = 1, LapsToFlag = 8, NeedL = 5.40, Next = NextFill.Liters, NextLiters = 9.0,
        };
        last.Stops.GoalStops = 1;
        // feedback 2026-12-22 (Daytona, lap 4 on 36.04 L, 32 laps to go, U 45.5): one stop less is the plan at 2.53 L/lap;
        // the box at the end of lap 17 (14 laps), at 2.63 the red asks to save 0.09; the stop fills and it is the last.
        var meta = Page(SignalState.Red, 14, N, 17, StopsPills.Window);
        meta.Recording = false;
        meta.FuelL = 36.04;
        meta.LapProjectionL = meta.LastLapL = meta.MeanL = meta.Stops.PlanMeanL = 2.63;
        meta.FeasibleMinL = 2.47;
        meta.TargetL = 35.54 / 14;
        meta.Stops.BoxLapManual = false;
        meta.Stops.GoalStops = 1;
        meta.Stops.GoalIsMinusOne = true;
        meta.Stops.PlanFuelL = (35.54 + 45.5) / 32;
        meta.Stops.Outlook = RaceOutlook.None with
        {
            Available = true, Stops = 2, GoalStops = 1, LapsToFlag = 32, NeedL = 48.62, Next = NextFill.Full, MinusOneIsGoal = true,
            MinusOneFeasible = true, MinusOneTargetL = (35.54 + 45.5) / 32,
        };
        var race = new OverlayState
        {
            State = SignalState.NotFeasible, FuelL = 98.0, LapsRemaining = 300, MeanL = 2.37, LapProjectionL = 2.37, LastLapL = 2.37,
            TargetL = N, FeasibleMinL = 2.23, AutonomyLaps = N, AutonomyMin = N, PaceS = 80.14, FuelVsTimeB = N,
            LastLapTimeS = N, MeanLapTimeS = N, BaselineLapTimeS = N, Insight = new Insight(InsightKind.None),
            Stops = new StopsState
            {
                Mode = PlanMode.Stops, PlanMeanL = 2.37, BoxLapsRemaining = 41, PlusOneSaveL = N, BoxLap = 140,
                Outlook = new RaceOutlook
                {
                    LapsToFlag = 300, NeedL = 651.5, StopsExact = 6.548, SpareL = N, MinusOneTargetL = 2.188, MinusOnePct = 7.68,
                    GainS = N, CostS = N, NextLiters = N, PitLossS = 35, NextStopS = 52, NextBoxS = 32, Stops = 7, WindowOpensIn = 7, WindowClosesIn = 25,
                    MinusOneFeasible = false, WindowOpen = false, Available = true, Next = NextFill.Full,
                    Stints = new StintHistory { S0 = 2.37f, S1 = 2.41f, S2 = 2.39f, S3 = float.NaN, Count = 3, LastIsCurrent = true },
                },
            },
        };
        return new(StringComparer.Ordinal)
        {
            ["p1-stint-azul"] = blue, ["p1-stint-vermelho"] = red, ["p1-stint-box-vermelho"] = box,
            ["p1-stint-ultima-parada"] = last, ["p1-stint-meta"] = meta, ["p2-prova"] = race,
        };
    }

    static List<GlancePreview> BuildV31()
    {
        var o = Options();
        var blue = GlancePreviews.V31Inputs["p1-stint-azul"];
        var red = GlancePreviews.V31Inputs["p1-stint-vermelho"];
        var box = GlancePreviews.V31Inputs["p1-stint-box-vermelho"];
        var last = GlancePreviews.V31Inputs["p1-stint-ultima-parada"];
        var meta = GlancePreviews.V31Inputs["p1-stint-meta"];
        var race = GlancePreviews.V31Inputs["p2-prova"];
        return
        [
            new("p1-stint-azul", GlanceViewBuilder.Build(in blue, SampleConfig), o),
            new("p1-stint-vermelho", GlanceViewBuilder.Build(in red, SampleConfig), o),
            new("p1-stint-box-vermelho", GlanceViewBuilder.Build(in box, SampleConfig), o),
            new("p1-stint-ultima-parada", GlanceViewBuilder.Build(in last, SampleConfig), o),
            new("p1-stint-meta", GlanceViewBuilder.Build(in meta, SampleConfig), o),
            new("p2-prova", default, o, RaceViewBuilder.Build(in race)),
        ];
    }

    static List<GlancePreview> Build()
    {
        // V3-3: res 0.5, MÉD 2.37, lim 2.23, C 74.0
        var red = new GlanceView
        {
            Mode = GlanceMode.Full, Decision = DecisionKind.Economize, DecisionValue = 0.08f, ComplementPct = -3, ComplementSec = float.NaN,
            ShowBar = true, BarSteps = 20, BarMarkerQ = 8, BarGhostQ = 9,
            LapProj = 2.38f, LapLast = 2.39f, LapAvg = 2.37f, ShowAvg = true,
            Fuel = 74.0f, LapsPossible = 31, LapsRemaining = 32, TargetLabel = TargetLabel.Alvo, Target = 2.30f, FeasibleMin = float.NaN,
            MinutesPossible = -1, LastLapTimeS = 79.51f, MeanLapTimeS = 80.14f, BaselineLapTimeS = 80.12f,
            BoxIn = float.NaN, PlusOneSave = float.NaN,
        };
        var blue = red with
        {
            Decision = DecisionKind.Ok, DecisionValue = 2.7f, ComplementPct = 0, BarMarkerQ = -9, BarGhostQ = -8,
            LapProj = 2.36f, LapLast = 2.37f, LapsRemaining = 30, TargetLabel = TargetLabel.Ate, Target = 2.45f,
        };
        var pit = red with
        {
            Decision = DecisionKind.Pit, DecisionValue = 2.3f, ComplementPct = 0, ShowBar = false,
            BarMarkerQ = GlanceView.BarAbsent, BarGhostQ = GlanceView.BarAbsent,
            LapsRemaining = 34, TargetLabel = TargetLabel.PitMin, Target = 2.16f, FeasibleMin = 2.23f,
        };
        // no baseline (screen 12): MÉD 2.92 → dá 25 v
        var compact = new GlanceView
        {
            Mode = GlanceMode.Compact, Decision = DecisionKind.None, DecisionValue = float.NaN, ComplementSec = float.NaN, BarSteps = 20,
            BarMarkerQ = GlanceView.BarAbsent, BarGhostQ = GlanceView.BarAbsent,
            LapProj = 2.91f, LapLast = 2.91f, LapAvg = 2.92f, ShowAvg = true,
            Fuel = 74.0f, LapsPossible = 25.1f, LapsRemaining = float.NaN, Target = float.NaN, FeasibleMin = float.NaN, MinutesPossible = 45,
            Pills = StatusPills.Rec, RecValid = 4, RecTotal = 9,
            LastLapTimeS = float.NaN, MeanLapTimeS = float.NaN, BaselineLapTimeS = float.NaN,
            BoxIn = float.NaN, PlusOneSave = float.NaN,
        };
        // in the box (PRD v3 §6.5): from the builder, as the app draws it
        var inactiveInput = InactiveInput;
        var inactive = GlanceViewBuilder.Build(in inactiveInput, SampleConfig);
        // VOLTA 2.50 against ALVO 2.30: +0.20 = the end of the ±0.20 scale; caution freezes the target (estimate)
        var saturated = red with
        {
            DecisionValue = 0.20f, ComplementPct = -8, BarMarkerQ = 20, BarGhostQ = 14, LapProj = 2.50f, LapLast = 2.44f,
            IsEstimate = true, Pills = StatusPills.Rec | StatusPills.BopMismatch | StatusPills.Caution, RecValid = 4, RecTotal = 9,
        };
        var noBar = red with { ShowBar = false };
        var edit = blue with { Pills = StatusPills.Rec, RecValid = 4, RecTotal = 9 };

        var normal = Options();
        return
        [
            new("vermelho", red, normal),
            new("azul", blue, normal),
            new("pit", pit, normal),
            new("compacto", compact, normal),
            new("inativo", inactive, normal),
            new("saturado", saturated, normal),
            new("sem-barra", noBar, normal),
            new("edicao", edit, Options(scale: 2, edit: true)),
            new("escala-250", red, Options(scale: 2.5)),
        ];
    }

    static OverlayViewOptions Options(double scale = 1, bool edit = false) =>
        new(scale, 0.6, 1, false, edit, false, "Ctrl+Shift+F", 1840, 980);

    /// <summary>The preview as SVG over the game-scene backdrop, with the deterministic test metrics.</summary>
    public static string Svg(GlancePreview p)
    {
        var list = new DrawList();
        var v = p.View;
        if (p.Race is { } r) RaceLayout.Build(in r, p.Options, new FixedMetricsMeasurer(), list);
        else GlanceLayout.Build(in v, p.Options, new FixedMetricsMeasurer(), list);
        return SvgRenderer.Render(list, Padding, true);
    }

    /// <summary>Writes <c>{name}.svg</c> for every preview into <paramref name="dir"/> (created if missing); returns the count.</summary>
    public static int WriteAll(string dir)
    {
        Directory.CreateDirectory(dir);
        foreach (var p in All)
            File.WriteAllText(Path.Combine(dir, p.Name + ".svg"), Svg(p), new UTF8Encoding(false));
        return All.Count;
    }

    /// <summary>Writes the PRD v3.1 previews (<c>p1-stint-azul.svg</c>, <c>p1-stint-vermelho.svg</c>,
    /// <c>p1-stint-box-vermelho.svg</c>, <c>p1-stint-ultima-parada.svg</c>, <c>p1-stint-meta.svg</c>, <c>p2-prova.svg</c>);
    /// returns the count.</summary>
    public static int WriteAllV31(string dir)
    {
        Directory.CreateDirectory(dir);
        foreach (var p in V31)
            File.WriteAllText(Path.Combine(dir, p.Name + ".svg"), Svg(p), new UTF8Encoding(false));
        return V31.Count;
    }
}
