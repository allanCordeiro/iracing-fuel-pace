using FuelPace.Core.Strategy;

namespace FuelPace.Core.Display;

/// <summary>PRD v3.1 §6: derives the <see cref="RaceView"/> from <see cref="OverlayState.Stops"/>. Pure and allocation-free.
/// Wave 0 skeleton: every number "—" (front B).</summary>
public static class RaceViewBuilder
{
    public static RaceView Build(in OverlayState s) => new()
    {
        Headline = RaceHeadline.None,
        Stops = -1, StopsExact = float.NaN, NeedL = -1, SpareL = float.NaN,
        MinusOneTarget = float.NaN, GainS = -1, CostS = -1,
        WindowOpensIn = -1, WindowClosesIn = -1, Next = NextFill.None, NextLiters = -1,
        Stint0 = float.NaN, Stint1 = float.NaN, Stint2 = float.NaN, Stint3 = float.NaN,
    };
}
