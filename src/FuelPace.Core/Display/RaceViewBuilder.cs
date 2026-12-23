using FuelPace.Core.Strategy;

namespace FuelPace.Core.Display;

/// <summary>
/// PRD v3.1 §6: derives the <see cref="RaceView"/> from <see cref="OverlayState.Stops"/> (the <see cref="RaceOutlook"/>).
/// Pure and allocation-free; rounding goes through <c>decimal</c> so a value on a boundary never lands on the wrong side
/// (PRD V31-R3). Anything that depends on the usable tank is "—" while the outlook is not available (Review Focus 4).
/// </summary>
public static class RaceViewBuilder
{
    const int MaxStops = 99, MaxLaps = 999;
    internal const int MaxNeedL = 9999;
    const double MaxStopsExact = 99.9;

    public static RaceView Build(in OverlayState s)
    {
        ref readonly var o = ref s.Stops.Outlook;
        var v = new RaceView
        {
            Headline = RaceHeadline.None,
            Stops = -1, StopsExact = float.NaN, NeedL = -1, SpareL = float.NaN,
            MinusOneTarget = float.NaN, GainS = -1, CostS = -1,
            WindowOpensIn = -1, WindowClosesIn = -1, Next = NextFill.None, NextLiters = -1, PitLossS = -1, NextStopS = -1, NextBoxS = -1,
            Stint0 = float.NaN, Stint1 = float.NaN, Stint2 = float.NaN, Stint3 = float.NaN,
        };

        // the page 1 status pills that matter on a caution (stops mode only, as there)
        if (s.Stops.Mode == PlanMode.Stops)
            v.Pills = GlanceViewBuilder.MapPills(s.Stops.Pills) & (StatusPills.Window | StatusPills.PitCaution);

        // L4 does not need the tank: the history shows whenever the pipeline has one
        var h = o.Stints;
        v.StintCount = (byte)Math.Min(h.Count, (byte)4);
        v.LastIsCurrent = h.LastIsCurrent && v.StintCount > 0;
        // slots S0..S(Count-1) are the ones in use, oldest first; the rest stay "—"
        if (v.StintCount > 0) v.Stint0 = F(R2(h.S0));
        if (v.StintCount > 1) v.Stint1 = F(R2(h.S1));
        if (v.StintCount > 2) v.Stint2 = F(R2(h.S2));
        if (v.StintCount > 3) v.Stint3 = F(R2(h.S3));

        // the learned pit loss is a profile fact: it does not need the tank either
        if (o.PitLossS > 0 && Seconds(o.PitLossS) > 0) v.PitLossS = Seconds(o.PitLossS);

        if (!o.Available) return v;

        v.IsEstimate = o.IsEstimate;

        // L1
        if (o.Stops >= 0)
        {
            v.Stops = (short)Math.Min(o.Stops, MaxStops);
            v.Headline = o.Stops == 0 ? RaceHeadline.NoStop : RaceHeadline.Stops;
        }
        v.StopsExact = CeilTenth(o.StopsExact, MaxStopsExact);
        v.NeedL = CeilWhole(o.NeedL, MaxNeedL);
        if (o.Stops == 0 && !double.IsNaN(o.SpareL))
            v.SpareL = F(NonNegative(Round(o.SpareL, 1))); // the same rounding as the page 1 FOLGA, so the two agree

        // L2: with at least one stop to take out
        if (o.Stops >= 1 && !double.IsNaN(o.MinusOneTargetL) && !double.IsInfinity(o.MinusOneTargetL))
        {
            v.ShowMinusOne = true;
            v.MinusOneTarget = F(R2(o.MinusOneTargetL));
            // PRD §6.2: the outlook's percent is the saving (MÉD − ALVO) / MÉD; it is shown negative, as the red complement
            v.MinusOnePct = double.IsNaN(o.MinusOnePct) ? (sbyte)0
                : (sbyte)Math.Clamp(-(int)Math.Round(o.MinusOnePct, MidpointRounding.AwayFromZero), -127, 127);
            v.MinusOneFeasible = o.MinusOneFeasible;
            v.MinusOneIsGoal = o.MinusOneIsGoal;
            // "vale a pena?" only with the ✓ and both numbers known
            if (o.MinusOneFeasible && !double.IsNaN(o.GainS) && !double.IsNaN(o.CostS))
            {
                v.GainS = Seconds(o.GainS);
                v.CostS = Seconds(o.CostS);
            }
        }

        // L3
        v.WindowOpen = o.WindowOpen || o.WindowOpensIn == 0 || o.WindowOpensIn < -1;
        v.WindowOpensIn = v.WindowOpen ? (short)0 : o.WindowOpensIn < 0 ? (short)-1 : (short)Math.Min(o.WindowOpensIn, MaxLaps);
        v.WindowClosesIn = o.WindowClosesIn < 0 ? (short)-1 : (short)Math.Min(o.WindowClosesIn, MaxLaps);
        v.Next = o.Next;
        if (o.Next == NextFill.Liters) v.NextLiters = CeilWhole(o.NextLiters, MaxNeedL);
        if (o.NextStopS > 0 && o.NextBoxS >= 0)
        {
            v.NextStopS = Seconds(o.NextStopS);
            v.NextBoxS = Seconds(o.NextBoxS);
        }
        return v;
    }

    static short Seconds(double s) => (short)Math.Clamp(Math.Round(Math.Max(0, s), MidpointRounding.AwayFromZero), 0, 999);

    /// <summary>Up to the next 0.1 (PRD v3.1 §3, as "faltam"), absorbing fp noise; NaN or negative → NaN.</summary>
    static float CeilTenth(double x, double cap) =>
        double.IsNaN(x) || double.IsInfinity(x) || x < 0 ? float.NaN
            : (float)Math.Min((double)(Math.Ceiling((decimal)Math.Round(Math.Min(x, 1e6), 6) * 10) / 10), cap);

    /// <summary>Up to the next whole number, absorbing fp noise; NaN or negative → -1.</summary>
    internal static short CeilWhole(double x, int cap) =>
        double.IsNaN(x) || double.IsInfinity(x) || x < 0 ? (short)-1
            : (short)Math.Min((double)Math.Ceiling((decimal)Math.Round(Math.Min(x, 1e6), 6)), cap);

    static double NonNegative(double x) => x > 0 ? x : 0;

    static double R2(double x) => Round(x, 2);

    static double Round(double x, int digits) =>
        Math.Abs(x) < 1e9 ? (double)Math.Round((decimal)x, digits, MidpointRounding.AwayFromZero) : Math.Round(x, digits, MidpointRounding.AwayFromZero);

    static float F(double x) => double.IsInfinity(x) ? float.NaN : (float)x;
}
