using System.Text.Json.Serialization;
using FuelPace.Core.Baselines;
using FuelPace.Core.Capture;
using FuelPace.Core.Telemetry;

namespace FuelPace.Core.Storage;

public sealed record CarInfo(string Path, string Name, double TankCapacityL, double FuelKgPerL);

public sealed record TrackInfo(string Name, string Display, string Config, double LengthKm);

/// <summary>One car/track profile: every capture plus the baseline derived from the active ones.</summary>
public sealed class ProfileDocument
{
    public int SchemaVersion { get; set; } = 1;
    public required CarInfo Car { get; set; }
    public required TrackInfo Track { get; set; }
    public List<CaptureRecord> Captures { get; set; } = [];
    public Baseline? Baseline { get; set; }

    /// <summary>PRD v3.1 §9: the LapDistPct where OnPitRoad turns on, learned at the first stop; null = not learned (the
    /// planner uses the line). Optional: absent from older profiles and not written while unknown.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? PitEntryPct { get; set; }

    /// <summary>Feedback 2026-12-19: the learning rule behind <see cref="PitEntryPct"/>. Values saved without it may be the pit
    /// stall (see <see cref="CurrentPitEntryRule"/>) and are dropped on load.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? PitEntryRule { get; set; }

    /// <summary>2: the car must have been driven onto pit road, not placed there.</summary>
    public const int CurrentPitEntryRule = 2;

    /// <summary>PRD v3.1 §9: mean (in-lap + out-lap) − 2 × mean lap time over the recorded stops, s; null = not learned.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? PitLossSec { get; set; }

    /// <summary>2026-12-01: the part of the pit loss spent outside the stall (lane, braking, the stall approach), mean over
    /// the stops, s; null = not learned.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? PitLaneLossSec { get; set; }

    /// <summary>2026-12-01: the time stopped in the stall while not fuelling (tyres, the stop itself), mean, s.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? PitServiceSec { get; set; }

    /// <summary>2026-12-01: liters per second while the tank fills in the stall (the car's refuel rate).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? RefuelRateLps { get; set; }

    public static ProfileDocument CreateFor(SessionInfo info) => new()
    {
        Car = new CarInfo(info.CarPath, info.CarScreenName, info.TankCapacityL, info.FuelKgPerL),
        Track = new TrackInfo(info.TrackName, info.TrackDisplayName, info.TrackConfigName, info.TrackLengthKm),
    };
}
