using FuelPace.Core.Strategy;

namespace FuelPace.Core.Display;

/// <summary>
/// PRD v3 §5: derives the <see cref="GlanceView"/> from the engine's <see cref="OverlayState"/> (whose state already carries
/// the 1.5 s hysteresis) and the display settings. Pure and allocation-free; it never changes a v2.1 formula, it only
/// derives display values on top of the engine's outputs.
/// </summary>
public static class GlanceViewBuilder
{
    const int CountCap = 999;
    const double LapsCap = 999.9;

    public static GlanceView Build(in OverlayState s, in GlanceConfig cfg)
    {
        var state = s.State;
        var mode = state switch
        {
            SignalState.Inactive => GlanceMode.Inactive,
            SignalState.NoBaseline or SignalState.NoTarget => GlanceMode.Compact,
            _ => GlanceMode.Full,
        };
        bool full = mode == GlanceMode.Full;

        double res = cfg.ReserveL, c = s.FuelL, lr = s.LapsRemaining, lim = s.FeasibleMinL;
        double a = R2(s.TargetL);
        // The same reference the engine uses for the colour (v2.1 §7.4): projection, else last lap, else mean; rounded as shown.
        double refL = R2(First(s.LapProjectionL, s.LastLapL, s.MeanL));

        var v = new GlanceView
        {
            Mode = mode,
            Decision = DecisionKind.None,
            DecisionValue = float.NaN,
            ComplementSec = float.NaN,
            BarMarkerQ = GlanceView.BarAbsent,
            BarGhostQ = GlanceView.BarAbsent,
            BarSteps = (byte)Math.Clamp(RoundToInt(cfg.BarScaleL / 0.01), 5, 50),
            LapProj = F(R2(s.LapProjectionL)), LapLast = F(R2(s.LastLapL)), LapAvg = F(R2(s.MeanL)),
            LapLastInvalid = s.LastLapInvalid, LapAvgFromBaseline = s.MeanFromBaseline, ShowAvg = cfg.ShowAvg,
            Fuel = F(R1(c)),
            LapsPossible = float.NaN, LapsRemaining = CeilTenth(lr),
            IsStint = s.IsStintMode, IsEstimate = s.TargetIsEstimate,
            TargetLabel = TargetLabel.None, Target = float.NaN, FeasibleMin = float.NaN,
            MinutesPossible = -1,
            RecValid = (short)s.RecValid, RecTotal = (short)s.RecTotal,
            LastLapTimeS = F(R2(s.LastLapTimeS)), MeanLapTimeS = F(R2(s.MeanLapTimeS)), BaselineLapTimeS = F(R2(s.BaselineLapTimeS)),
            IsStops = false, BoxIn = float.NaN, Box = BoxLevel.None, PlusOneSave = float.NaN,
        };

        // PRD v3.1 §5: in stops mode the planner's MÉD feeds "dá" (DP3), so "dá" and "box em" agree, and the box lap shows.
        bool stops = s.Stops.Mode == PlanMode.Stops;
        double mean = stops && s.Stops.PlanMeanL > 0 ? s.Stops.PlanMeanL : s.MeanL;
        if (stops)
        {
            v.IsStops = true;
            double box = s.Stops.BoxLapsRemaining;
            v.BoxIn = CeilTenth(box);
            v.Box = double.IsNaN(box) || double.IsInfinity(box) ? BoxLevel.None
                : Math.Round(box, 6) <= cfg.BoxRedLaps ? BoxLevel.Red
                : Math.Round(box, 6) <= cfg.BoxAmberLaps ? BoxLevel.Amber : BoxLevel.Neutral;
        }

        // Below the reserve with a known mean the fuel gives 0 laps, which says more than "—"; an unknown mean or fuel stays -1.
        double possible = FloorLaps((c - res) / mean);
        if (mean > 0 && !double.IsNaN(possible) && !double.IsInfinity(possible))
            v.LapsPossible = (float)Math.Clamp(possible, 0, LapsCap);

        if (s.Recording) v.Pills |= StatusPills.Rec;
        if (s.BopMismatch) v.Pills |= StatusPills.BopMismatch;
        if (s.TargetIsEstimate) v.Pills |= StatusPills.Caution;
        if (stops && full) v.Pills |= MapPills(s.Stops.Pills);

        if (!full)
        {
            // Minutes only where the compact layout shows them: in Full they would only cause redraws.
            // (the compact panel keeps the whole laps of the v3: the minutes come from them)
            if (v.LapsPossible >= 0 && s.PaceS > 0 && !double.IsInfinity(s.PaceS))
                v.MinutesPossible = Cap(Math.Round(Math.Floor(v.LapsPossible) * s.PaceS / 60, MidpointRounding.AwayFromZero));
            return v;
        }

        // F1
        bool noRef = double.IsNaN(s.LapProjectionL) && double.IsNaN(s.LastLapL);
        switch (state)
        {
            case SignalState.Red:
                v.Decision = DecisionKind.Economize;
                if (!noRef)
                {
                    double save = R2(NonNegative(refL - a));
                    v.DecisionValue = F(save);
                    // During the 1.5 s hold after Red→Blue the state is still Red but ref <= A: no saving, no complement.
                    if (save > 0)
                    {
                        int pct = refL > 0 ? RoundToInt(100 * save / refL) : 0;
                        v.ComplementPct = (sbyte)-Math.Min(Math.Max(1, pct), 127);
                    }
                    if (save > 0 && cfg.ComplementSeconds && !double.IsNaN(s.FuelVsTimeB))
                    {
                        // |s| < 0.05 would show "+0.0 s", which says nothing: the % complement stays instead
                        double sec = R1(-s.FuelVsTimeB * save);
                        if (sec != 0) v.ComplementSec = F(sec);
                    }
                }
                v.TargetLabel = TargetLabel.Alvo;
                break;
            case SignalState.Blue:
                v.Decision = DecisionKind.Ok;
                if (stops)
                {
                    // feedback 2026-12-22 (D4): "BOX EM 3.4 v", the chip's laps; the spare liters read like the flag's
                    v.DecisionValue = v.BoxIn;
                    v.DecisionIsBoxLaps = true;
                }
                else if (!noRef) v.DecisionValue = F(R1(NonNegative((c - res) - lr * refL)));
                v.TargetLabel = TargetLabel.Ate;
                if (stops) v.PlusOneSave = F(R2(s.Stops.PlusOneSaveL));
                break;
            default: // NotFeasible
                v.Decision = DecisionKind.Pit;
                if (!noRef) v.DecisionValue = F(R1(NonNegative(lr * lim - (c - res))));
                v.TargetLabel = TargetLabel.PitMin;
                v.FeasibleMin = F(R2(lim));
                break;
        }
        // Feedback 2026-12-22 (D4): what to put in at the next stop, page 2's PRÓX: one number for one question.
        ref readonly var o = ref s.Stops.Outlook;
        if (stops && state is (SignalState.Blue or SignalState.Red) && o.Available && o.Stops >= 1 && o.Next != NextFill.None)
        {
            // the outlook's goal for this P (final review 1); a box before the window opens is one stop more (+1 PARADA)
            int goal = o.GoalStops >= 1 ? o.GoalStops : o.Stops;
            if ((s.Stops.Pills & StopsPills.ExtraStop) != 0) goal++;
            v.NoBoxMore = (sbyte)Math.Clamp(goal - 1, 0, 99);
            if (o.Next == NextFill.Liters && !double.IsNaN(o.NextLiters))
            {
                v.NoBox = NoBoxKind.Liters;
                v.NoBoxLiters = RaceViewBuilder.CeilWhole(o.NextLiters, RaceViewBuilder.MaxNeedL);
                v.NoBoxIsEstimate = o.IsEstimate;
            }
            else v.NoBox = NoBoxKind.Full;
        }
        // Near the pit entry Lr_stint -> 0 and usable/Lr explodes (or goes negative below the reserve): that is no target, it draws "—".
        double tgt = c - res <= 0 || double.IsNaN(a) || double.IsInfinity(a) || Math.Abs(a) > 99.99 ? double.NaN : a;
        v.Target = F(tgt);

        // F2: whole hundredths, so a half-cent never lands on the wrong side through floating point.
        v.ShowBar = cfg.ShowBar && state is SignalState.Blue or SignalState.Red;
        if (v.ShowBar && !double.IsNaN(tgt))
        {
            int q = v.BarSteps;
            v.BarMarkerQ = Step(R2(s.LapProjectionL), tgt, q);
            v.BarGhostQ = Step(R2(s.LastLapL), tgt, q);
        }
        return v;
    }

    internal static StatusPills MapPills(StopsPills p)
    {
        var r = StatusPills.None;
        if ((p & StopsPills.Window) != 0) r |= StatusPills.Window;
        if ((p & StopsPills.PitCaution) != 0) r |= StatusPills.PitCaution;
        if ((p & StopsPills.ExtraStop) != 0) r |= StatusPills.ExtraStop;
        if ((p & StopsPills.BoxDown) != 0) r |= StatusPills.BoxDown;
        if ((p & StopsPills.Max) != 0) r |= StatusPills.Max;
        return r;
    }

    static sbyte Step(double value, double center, int q)
    {
        if (double.IsNaN(value)) return GlanceView.BarAbsent;
        int d = RoundToInt(value * 100) - RoundToInt(center * 100);
        return (sbyte)Math.Clamp(d, -q, q);
    }

    static double R1(double x) => Round(x, 1);

    static double R2(double x) => Round(x, 2);

    /// <summary>
    /// Half away from zero on the decimal the user would read: the double 2.385 is really 2.38499999…, and Math.Round on it
    /// gives 2.38, but PRD V3-4 wants 2.39. decimal keeps 15 significant digits, so a typed half-cent stays a tie. NaN and
    /// huge values (outside decimal's range) take the plain path; decimal arithmetic does not allocate.
    /// </summary>
    static double Round(double x, int digits) =>
        Math.Abs(x) < 1e9 ? (double)Math.Round((decimal)x, digits, MidpointRounding.AwayFromZero) : Math.Round(x, digits, MidpointRounding.AwayFromZero);

    static int RoundToInt(double x) => (int)Math.Round(x, MidpointRounding.AwayFromZero);

    /// <summary>NaN passes through as NaN (the "—" convention); infinities cannot be shown either.</summary>
    static float F(double x) => double.IsInfinity(x) ? float.NaN : (float)x;

    static double NonNegative(double x) => x > 0 ? x : 0;

    /// <summary>PRD v3.1 §3: up to 0.1 (laps "faltam" and "box em", liters "FIM: FALTAM"), absorbing floating-point noise (31.0000000001 is 31.0, not
    /// 31.1); NaN or negative = NaN ("—"), capped at 999.9. The decimal path stays exact at the boundary.</summary>
    static float CeilTenth(double laps) =>
        double.IsNaN(laps) || double.IsInfinity(laps) || laps < 0 ? float.NaN
            : (float)Math.Min((double)(Math.Ceiling((decimal)Math.Round(Math.Min(laps, 1e6), 6) * 10) / 10), LapsCap);

    /// <summary>PRD v3.1 §3: laps down to 0.1 ("dá"), with the same noise tolerance (30.999999999999996 is 31.0). NaN stays NaN.</summary>
    static double FloorLaps(double laps) =>
        double.IsNaN(laps) || double.IsInfinity(laps) ? laps
            : (double)(Math.Floor((decimal)Math.Round(Math.Clamp(laps, -1e6, 1e6), 6) * 10) / 10);

    static short Cap(double x) => double.IsNaN(x) || x < 0 ? (short)-1 : (short)Math.Min(x, CountCap);

    static double First(double a, double b, double c) => !double.IsNaN(a) ? a : !double.IsNaN(b) ? b : c;
}
