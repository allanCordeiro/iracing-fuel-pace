using FuelPace.Core.Telemetry;

namespace FuelPace.Core.Race;

/// <summary>
/// PRD v3.1 §9: learns the profile's <c>pitEntryPct</c> (the LapDistPct where OnPitRoad turns on, at the first stop) and
/// <c>pitLossSec</c> (mean of (in-lap + out-lap) − 2 × the mean lap time over the recorded stops). Telemetry thread, every
/// frame, zero allocation. Wave 0 skeleton: learns nothing (front E).
/// </summary>
public sealed class PitLearner
{
    /// <param name="lapMeanS">The mean lap time the loss is measured against (s); NaN = unknown.</param>
    public void Update(in TelemetryFrame f, double lapMeanS) { }

    /// <summary>True once per new learned value; the pipeline then saves it to the profile on the I/O thread. A null value
    /// is not learned (left as it is in the profile).</summary>
    public bool TryTake(out double? pitEntryPct, out double? pitLossSec)
    {
        pitEntryPct = pitLossSec = null;
        return false;
    }

    /// <summary>New session or connection: forgets the stop in progress.</summary>
    public void Reset() { }
}
