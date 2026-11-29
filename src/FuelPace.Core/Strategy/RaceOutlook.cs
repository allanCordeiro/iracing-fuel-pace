namespace FuelPace.Core.Strategy;

/// <summary>What <see cref="RaceOutlookCalculator"/> reads (PRD v3.1 §6). A NaN double means "unavailable".</summary>
public struct OutlookInput
{
    /// <summary>C, res, U, Lr to the flag, MÉD, the position in the lap, the feasible limit, the fuel-vs-time slope b, the
    /// learned pit loss (s), the splash margin (laps, CFG-V31-04) and the free tank space estimated at the box lap.</summary>
    public double FuelL, ReserveL, UsableTankL, LapsToFlag, MeanL, LapDistPct, FeasibleMinL, FuelVsTimeB,
        PitLossS, SplashMarginLaps, FreeTankAtBoxL;

    public bool IsEstimate;
    public StintHistory Stints;
}

/// <summary>PRD v3.1 §6: Need, P, P_exato, ALVO_{P−1}, the pit window, the next fill and the stint history. Pure and
/// allocation-free. Wave 0 skeleton: nothing available (front A).</summary>
public static class RaceOutlookCalculator
{
    public static RaceOutlook Compute(in OutlookInput i) => RaceOutlook.None;
}
