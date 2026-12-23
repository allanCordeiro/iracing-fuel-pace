using System.Globalization;
using FuelPace.App.Recording;
using FuelPace.Core.Diagnostics;
using FuelPace.Core.Display;
using FuelPace.Core.Laps;
using FuelPace.Core.Pipeline;
using FuelPace.Core.Storage;
using FuelPace.Core.Strategy;
using FuelPace.Core.Telemetry;

namespace FuelPace.Replay;

/// <summary>Replays an .ibt file through the Core pipeline and prints what the overlay would have shown.</summary>
public static class ReplayCli
{
    private const string Usage =
        "usage: FuelPace.Replay <file.ibt> [--speed max|1|10] [--capture] [--profiles <dir>] [--stops auto|off]\n" +
        "       FuelPace.Replay trim <in.ibt> --from <sessionTime> --to <sessionTime> --out <file.ibt>\n" +
        "       FuelPace.Replay diag <bundle.zip|folder>   triage summary of a diagnostic bundle\n" +
        "       FuelPace.Replay presentmon <csv-with> <csv-without>   PERF-01 verdict from two PresentMon captures\n" +
        "  --profiles <dir>  profile root (JSON files in <dir>/profiles); default: the app's own (%APPDATA%\\FuelPace), read only\n" +
        "  --capture         records the replay into a profile; without --profiles it goes to a new temporary root\n" +
        "                    (printed), never to the app's real profiles\n" +
        "  --stops auto|off  PRD v3.1 stops mode (CFG-V31-01); default auto, as the app; off prints the v3 output";

    /// <summary>Start of the line naming the temporary root used by <c>--capture</c> without <c>--profiles</c>.</summary>
    public const string TempProfilesPrefix = "profiles (temporary): ";

    public static int Run(string[] args, TextWriter output)
    {
        if (args.Length > 0 && args[0] == "trim") return Trim(args[1..], output);
        if (args.Length > 0 && args[0] == "presentmon") return PresentMonSummary.Run(args[1..], output);
        if (args.Length > 0 && args[0] == "diag") return DiagSummary.Run(args[1..], output);
        if (!TryParse(args, out var path, out var speed, out var capture, out var profilesDir, out var stopsAuto, out var error))
        {
            output.WriteLine(error);
            output.WriteLine(Usage);
            return 2;
        }
        if (!File.Exists(path))
        {
            output.WriteLine($"file not found: {path}");
            return 2;
        }

        // --profiles is the root directory; the JSON files go in its "profiles" subfolder (same layout as %APPDATA%\FuelPace).
        // A capture never writes into the real profiles by default: replaying a file twice would duplicate its laps there.
        if (capture && profilesDir is null)
        {
            profilesDir = Path.Combine(Path.GetTempPath(), "fuelpace-replay-" + Guid.NewGuid().ToString("N"));
            output.WriteLine(TempProfilesPrefix + profilesDir);
        }
        var store = new ProfileStore(profilesDir ?? ProfileStore.DefaultRoot);

        using var io = new BackgroundWorkQueue("replay io");
        // Without --capture the pipeline gets no store: the profiles are only read (by the loop), and the pit values the
        // replay learns (PRD v3.1 §9) are not written into them.
        var pipeline = new TelemetryPipeline(new StrategyConfig(), TimeProvider.System, capture ? store : null, capture ? io : null);
        pipeline.SetStopsConfig(new StopsConfig { Auto = stopsAuto });
        using var source = new IbtTelemetrySource(path, speed);
        var printer = new Printer(pipeline, output);
        pipeline.LapObserver = printer;
        SessionInfo? info = null;
        var tap = new InfoTap(i => { info = i; printer.Header(i); });
        var loop = new TelemetryLoop(source, pipeline, store, inlineSessionInfo: true, tap: tap);

        if (capture) pipeline.RequestCaptureStart();
        while (loop.Step()) printer.AfterStep();
        printer.AfterFlush();

        if (capture && info is not null)
        {
            io.WaitIdle(TimeSpan.FromSeconds(10));
            printer.Summary(store.Load(info.CarPath, info.TrackName));
        }
        return 0;
    }

    private static int Trim(string[] args, TextWriter output)
    {
        string? input = null, outPath = null;
        double? from = null, to = null;
        string? error = null;
        for (int i = 0; i < args.Length && error is null; i++)
        {
            switch (args[i])
            {
                case "--from" or "--to" when i + 1 >= args.Length: error = args[i] + " needs a value"; break;
                case "--from":
                    if (double.TryParse(args[++i], NumberStyles.Float, CultureInfo.InvariantCulture, out var f)) from = f;
                    else error = "invalid --from value: " + args[i];
                    break;
                case "--to":
                    if (double.TryParse(args[++i], NumberStyles.Float, CultureInfo.InvariantCulture, out var t)) to = t;
                    else error = "invalid --to value: " + args[i];
                    break;
                case "--out":
                    if (++i >= args.Length) error = "--out needs a file"; else outPath = args[i];
                    break;
                default:
                    if (args[i].StartsWith("--", StringComparison.Ordinal)) error = "unknown option: " + args[i];
                    else if (input is not null) error = "unexpected argument: " + args[i];
                    else input = args[i];
                    break;
            }
        }
        if (error is null && (input is null || from is null || to is null || outPath is null))
            error = "trim needs <in.ibt> --from <st> --to <st> --out <file>";
        if (error is not null)
        {
            output.WriteLine(error);
            output.WriteLine(Usage);
            return 2;
        }
        if (!File.Exists(input)) { output.WriteLine($"file not found: {input}"); return 2; }
        try
        {
            IbtTrimmer.Trim(input!, outPath!, from!.Value, to!.Value);
        }
        catch (ArgumentException ex)
        {
            output.WriteLine(ex.Message);
            return 2;
        }
        output.WriteLine($"trimmed {from.Value.ToString("F3", CultureInfo.InvariantCulture)}..{to.Value.ToString("F3", CultureInfo.InvariantCulture)} s -> {outPath}");
        return 0;
    }

    private static bool TryParse(string[] args, out string path, out ReplaySpeed speed, out bool capture, out string? profiles,
        out bool stopsAuto, out string error)
    {
        path = "";
        speed = ReplaySpeed.Max;
        capture = false;
        profiles = null;
        stopsAuto = true;
        error = "";
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--capture":
                    capture = true;
                    break;
                case "--speed":
                    if (++i >= args.Length) { error = "--speed needs a value"; return false; }
                    switch (args[i])
                    {
                        case "max": speed = ReplaySpeed.Max; break;
                        case "1": speed = ReplaySpeed.X1; break;
                        case "10": speed = ReplaySpeed.X10; break;
                        default: error = $"invalid --speed value: {args[i]}"; return false;
                    }
                    break;
                case "--profiles":
                    if (++i >= args.Length) { error = "--profiles needs a directory"; return false; }
                    profiles = args[i];
                    break;
                case "--stops":
                    if (++i >= args.Length) { error = "--stops needs a value"; return false; }
                    switch (args[i])
                    {
                        case "auto": stopsAuto = true; break;
                        case "off": stopsAuto = false; break;
                        default: error = $"invalid --stops value: {args[i]}"; return false;
                    }
                    break;
                default:
                    if (args[i].StartsWith("--", StringComparison.Ordinal)) { error = $"unknown option: {args[i]}"; return false; }
                    if (path.Length > 0) { error = $"unexpected argument: {args[i]}"; return false; }
                    path = args[i];
                    break;
            }
        }
        if (path.Length == 0) { error = "missing .ibt file"; return false; }
        return true;
    }

    private sealed class InfoTap(Action<SessionInfo> onInfo) : IFrameTap
    {
        public void OnFrame(in TelemetryFrame f) { }
        public void OnSessionInfo(string yaml, int version, SessionInfo info) => onInfo(info);
        public void OnSourceEnded() { }
    }

    private sealed class Printer(TelemetryPipeline pipeline, TextWriter w) : ILapSink
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private int _overlayIn; // steps left until the strategy (10 Hz) has seen the lap just completed

        public void Header(SessionInfo i)
        {
            w.WriteLine($"car:   {i.CarScreenName} ({i.CarPath})");
            w.WriteLine($"track: {i.TrackDisplayName}{(i.TrackConfigName.Length > 0 ? " " + i.TrackConfigName : "")} ({i.TrackLengthKm.ToString("F3", Inv)} km)");
            foreach (var s in i.Sessions)
                w.WriteLine($"session {s.Num}: {s.Type}  laps={s.Laps?.ToString(Inv) ?? "-"}  time={(s.TimeS is { } t ? t.ToString("F0", Inv) + " s" : "-")}");
        }

        public void OnLapCompleted(in CompletedLap lap)
        {
            string time = double.IsNaN(lap.TimeS) ? "—" : lap.TimeS.ToString("F3", Inv);
            string mark = lap.Reasons == LapReasons.None ? "✓" : "✗ " + string.Join(',', LapReasonCodes.ToCodes(lap.Reasons));
            w.WriteLine($"lap {lap.LapNumber}  {time} s  {lap.FuelUsedL.ToString("F3", Inv)} L  {mark}");
            _overlayIn = TelemetryPipeline.StrategyEvery + 1;
        }

        public void AfterStep()
        {
            if (_overlayIn > 0 && --_overlayIn == 0) Overlay();
        }

        public void AfterFlush()
        {
            if (_overlayIn > 0) { _overlayIn = 0; Overlay(); }
        }

        private delegate int Fmt(double v, Span<char> dest);

        private static string N(Fmt f, double v)
        {
            Span<char> buf = stackalloc char[64];
            return new string(buf[..f(v, buf)]);
        }

        private void Overlay()
        {
            var s = pipeline.Overlay.Read();
            string Liters(double v) => N(OverlayText.Liters, v);
            string PerLap(double v) => N(OverlayText.PerLap, v);

            w.WriteLine($"  COMB  {Liters(s.FuelL)} L   {N(OverlayText.Laps, s.AutonomyLaps)} v · {N(OverlayText.Minutes, s.AutonomyMin)}min");
            w.WriteLine($"  VOLTA {PerLap(s.LapProjectionL)}   ÚLT {PerLap(s.LastLapL)}   MÉD {PerLap(s.MeanL)}  L/v");
            string seal = s.State switch
            {
                SignalState.Blue => "[NO ALVO]",
                SignalState.Red => "[ACIMA]",
                SignalState.NotFeasible => "[PIT]",
                SignalState.NoBaseline => "[SEM BASELINE]",
                SignalState.NoTarget => "[SEM LIMITE]",
                _ => "[INATIVO]",
            };
            string target = s.State == SignalState.NotFeasible
                ? $"NÃO FACTÍVEL  alvo {PerLap(s.TargetL)} · mín possível {PerLap(s.FeasibleMinL)}"
                : $"ALVO  {(s.TargetIsEstimate ? "~" : "")}{PerLap(s.TargetL)} L/v  faltam {N(OverlayText.Laps, s.LapsRemaining)} v";
            w.WriteLine($"  {target} {seal}");
            // The v3 decision block (PRD v3 §5.1), as the overlay builds it.
            var v = pipeline.Overlay.ReadView();
            if (v.Decision != DecisionKind.None)
            {
                Span<char> buf = stackalloc char[16];
                string value = new(buf[..NumberFormat.Fixed(v.DecisionValue, v.Decision == DecisionKind.Economize ? 2 : 1, buf)]);
                string line = v.Decision switch
                {
                    DecisionKind.Economize => $"ECONOMIZE {value} L/v",
                    DecisionKind.Ok when v.DecisionIsBoxLaps => $"OK  BOX EM {value} v",
                    DecisionKind.Ok => $"OK  folga {value} L",
                    _ => $"PIT  faltam {value} L",
                };
                if (v.ComplementPct != 0) line += " " + new string(buf[..NumberFormat.Percent(v.ComplementPct, buf)]);
                w.WriteLine($"  {line}");
            }
            // PRD v3.1: the planner's box lap and page 2's stops, only in stops mode (so --stops off prints the v3 lines).
            var st = s.Stops;
            if (st.Mode == PlanMode.Stops)
            {
                var o = st.Outlook;
                string stops = o.Available && o.Stops >= 0 ? $"{o.Stops} ({o.StopsExact.ToString("F2", Inv)})" : "—";
                string manual = st.BoxLapManual ? " manual" : "";
                // feedback 2026-12-22 (D6): the goal, the plan's L/lap and page 1's NO BOX line
                string goal = st.GoalStops >= 0 ? st.GoalStops.ToString(Inv) : "—";
                string noBox = v.NoBox switch
                {
                    NoBoxKind.Liters => $"PÔR {(v.NoBoxIsEstimate ? "~" : "")}{v.NoBoxLiters.ToString("F0", Inv)} L",
                    NoBoxKind.Full => "CHEIO",
                    _ => "—",
                };
                w.WriteLine($"  PARADAS {stops}  box em {N(OverlayText.Laps, st.BoxLapsRemaining)} v (X {st.BoxLap}{manual})  MÉD plano {PerLap(st.PlanMeanL)}"
                    + $"  meta {goal}  c {PerLap(st.PlanFuelL)}  NO BOX {noBox}");
            }
        }

        public void Summary(ProfileDocument? doc)
        {
            w.WriteLine();
            if (doc?.Baseline is not { } b)
            {
                w.WriteLine("Baseline: none (no valid laps captured)");
                return;
            }
            w.WriteLine($"Baseline: {b.ValidLaps} valid laps, confidence {b.Confidence}");
            w.WriteLine($"  fuel  mean {b.FuelMeanL.ToString("F3", Inv)} L  median {b.FuelMedianL.ToString("F3", Inv)}  std {b.FuelStdL.ToString("F3", Inv)}  min {b.FuelMinL.ToString("F3", Inv)}");
            w.WriteLine($"  lap   mean {b.LapMeanS.ToString("F3", Inv)} s  best {b.LapBestS.ToString("F3", Inv)}  std {b.LapStdS.ToString("F3", Inv)}");
            w.WriteLine($"  full throttle {b.FullThrottleMeanPct.ToString("F1", Inv)} %  autonomy {b.AutonomyLaps.ToString("F1", Inv)} laps / {b.AutonomyMin.ToString("F0", Inv)} min");
        }
    }
}
