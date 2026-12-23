namespace FuelPace.Core.Strategy;

/// <summary>PRD v3.1 §8: what the strategy thread needs of the stops-mode settings (CFG-V31-01, 04, 05, 06).</summary>
public sealed record StopsConfig
{
    /// <summary>CFG-V31-01: stops mode turns itself on (true) or never (false: the v3 behaviour).</summary>
    public bool Auto { get; init; } = true;

    /// <summary>CFG-V31-04: the final splash's margin, in laps.</summary>
    public double SplashMarginLaps { get; init; } = 1;

    /// <summary>CFG-V31-05: the manual tank capacity in liters; NaN = from the session YAML.</summary>
    public double TankOverrideL { get; init; } = double.NaN;

    /// <summary>CFG-V31-06: the BOX chip's amber and red limits, in laps.</summary>
    public double BoxAmberLaps { get; init; } = 3;
    public double BoxRedLaps { get; init; } = 1;
}
