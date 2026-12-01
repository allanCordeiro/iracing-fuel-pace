namespace FuelPace.Core.Strategy;

/// <summary>What <see cref="RaceOutlookCalculator"/> reads (PRD v3.1 §6). A NaN double means "unavailable".</summary>
public struct OutlookInput
{
    /// <summary>C, res, U, Lr to the flag, MÉD, the position in the lap, the feasible limit, the fuel-vs-time slope b, the
    /// learned pit loss (s), the splash margin (laps, CFG-V31-04) and the free tank space estimated at the box lap.</summary>
    public double FuelL, ReserveL, UsableTankL, LapsToFlag, MeanL, LapDistPct, FeasibleMinL, FuelVsTimeB,
        PitLossS, SplashMarginLaps, FreeTankAtBoxL;

    /// <summary>2026-12-01: the learned split of a stop: the lane loss (s), the time stopped not fuelling (s) and the refuel
    /// rate (L/s). NaN = not learned.</summary>
    public double PitLaneLossS, PitServiceS, RefuelLps;

    public bool IsEstimate;
    public StintHistory Stints;
}

/// <summary>PRD v3.1 §6: Need, P, P_exato, ALVO_{P−1}, the pit window, the next fill and the stint history. Pure and
/// allocation-free. The numbers are raw: the <see cref="Display.RaceViewBuilder"/> rounds them for the page.</summary>
public static class RaceOutlookCalculator
{
    public static RaceOutlook Compute(in OutlookInput i)
    {
        var o = RaceOutlook.None;
        o.Stints = i.Stints;
        o.IsEstimate = i.IsEstimate;
        o.PitLossS = i.PitLossS; // a profile fact: shown even when nothing else is known
        double u = i.UsableTankL, lr = i.LapsToFlag, mean = i.MeanL;
        // Review Focus 4 and §6.5: without U, Lr or MÉD every number is "—" (and nothing divides by zero).
        if (!(u > 0) || !(lr > 0) || !(mean > 0) || double.IsNaN(i.FuelL)) return o;

        double usable = i.FuelL - i.ReserveL;
        double burn = lr * mean;
        o.Available = true;
        o.LapsToFlag = lr;
        o.NeedL = Math.Max(0, burn - usable);
        o.StopsExact = o.NeedL / u;
        o.Stops = StopsMath.Ceil(o.StopsExact);

        if (o.Stops == 0)
        {
            // §6.1: SEM PARADA · sobra; no −1 parada, no window, no next fill.
            o.SpareL = usable - burn;
            return o;
        }

        // §6.2: the consumption that drops one stop, its percent of MÉD, and whether it is feasible.
        o.MinusOneTargetL = (usable + (o.Stops - 1) * u) / lr;
        o.MinusOnePct = 100 * (mean - o.MinusOneTargetL) / mean;
        o.MinusOneFeasible = StopsMath.Round2(o.MinusOneTargetL) >= StopsMath.Round2(i.FeasibleMinL);
        if (o.MinusOneFeasible && !double.IsNaN(i.FuelVsTimeB) && !double.IsNaN(i.PitLossS))
        {
            // a stop less saves its lane and service; the fuel goes in anyway in the other stops
            o.GainS = double.IsNaN(i.PitLaneLossS) || double.IsNaN(i.PitServiceS) ? i.PitLossS : i.PitLaneLossS + i.PitServiceS;
            // b is the s/L slope of the lap time on the fuel (negative: less fuel, slower), so the saving costs −b × L.
            o.CostS = -i.FuelVsTimeB * (mean - o.MinusOneTargetL) * lr;
        }

        // §6.3: the window in laps from now: before the opening a stop adds one; the closing is the last lap the tank covers.
        o.WindowOpensIn = StopsMath.Ceil(lr - o.Stops * u / mean);
        o.WindowClosesIn = StopsMath.Floor(usable / mean - (1 - i.LapDistPct)) + 1;
        o.WindowOpen = o.WindowOpensIn <= 0;

        if (o.Stops >= 2)
            o.Next = NextFill.Full;
        else
        {
            // The final splash: what is missing plus the margin, never more than the tank can take at the box lap.
            o.Next = NextFill.Liters;
            o.NextLiters = o.NeedL + i.SplashMarginLaps * mean;
            if (i.FreeTankAtBoxL < o.NextLiters) o.NextLiters = Math.Max(0, i.FreeTankAtBoxL);
        }

        // 2026-12-01: the next stop's time: the service plus the liters over the refuel rate in the stall, the lane on top
        double liters = o.Next == NextFill.Liters ? o.NextLiters : i.FreeTankAtBoxL;
        if (liters >= 0 && i.RefuelLps > 0 && i.PitServiceS >= 0 && i.PitLaneLossS >= 0)
        {
            o.NextBoxS = i.PitServiceS + liters / i.RefuelLps;
            o.NextStopS = i.PitLaneLossS + o.NextBoxS;
        }
        return o;
    }
}

/// <summary>PRD v3.1 V31-R3: the stops-mode comparisons and whole counts never round straight on the double.</summary>
internal static class StopsMath
{
    /// <summary>Floating point slack for the whole counts (a whole tank a hair above stays that tank).</summary>
    public const double Epsilon = 1e-9;

    /// <summary>Half away from zero on the decimal the driver reads (2.385 is really 2.38499… as a double); NaN stays NaN.</summary>
    public static double Round2(double x) =>
        Math.Abs(x) < 1e9 ? (double)Math.Round((decimal)x, 2, MidpointRounding.AwayFromZero) : Math.Round(x, 2, MidpointRounding.AwayFromZero);

    public static int Ceil(double x) => (int)Math.Ceiling(x - Epsilon);

    public static int Floor(double x) => (int)Math.Floor(x + Epsilon);
}
