using FuelPace.Core.Telemetry;

namespace FuelPace.Core.Race;

/// <summary>
/// PRD v3.1 §9: learns the profile's <c>pitEntryPct</c> (the LapDistPct where OnPitRoad turns on, at the first stop of the
/// session) and <c>pitLossSec</c> (mean of (in-lap + out-lap) − 2 × the mean lap time over the session's stops). Telemetry
/// thread, every frame, zero allocation.
/// <para>A stop is the lap in progress when OnPitRoad turns on (in-lap, measured from the previous line crossing to the next)
/// plus the lap after it (out-lap). A tow, a reset to the pits (the position jumps), leaving the car or a replay discards
/// it: iRacing moved the car, the driver did not. A stop that never reached the stall (drive-through) gives the entry but no
/// loss.</para>
/// </summary>
public sealed class PitLearner
{
    /// <summary>A step of LapDistPct larger than this between two frames is a teleport (reset), not driving.</summary>
    private const float JumpPct = 0.1f;

    private enum Phase { Idle, InPitLane, WaitOutLap }

    private bool _hasPrev, _prevOnPitRoad, _prevOnTrack;
    private float _prevPct;
    private int _prevLapCompleted;
    private double _lapStartTime = double.NaN; // SessionTime of the last line crossing seen

    private Phase _phase;
    private double _inLapS, _inLapEnd;
    private double _stopLapMeanS;
    private bool _reachedStall;

    private bool _entryLearned;
    private double _lossSum;
    private int _lossCount;

    private bool _pendingEntry, _pendingLoss;
    private double _entryPct, _lossSec;

    /// <param name="lapMeanS">The mean lap time the loss is measured against (s); NaN = unknown.</param>
    public void Update(in TelemetryFrame f, double lapMeanS)
    {
        if (f.IsReplayPlaying) { _hasPrev = false; _phase = Phase.Idle; return; }

        bool crossed = _hasPrev && f.LapCompleted > _prevLapCompleted;
        bool jumped = _hasPrev && WrapDelta(f.LapDistPct, _prevPct) > JumpPct;
        bool moved = f.PlayerCarTowTime > 0 || jumped || !f.IsOnTrack;
        if (moved) { _phase = Phase.Idle; _lapStartTime = double.NaN; } // the lap in progress is not a clean in-lap

        if (_phase != Phase.Idle)
        {
            if (f.OnPitRoad && f.PlayerCarInPitStall) _reachedStall = true;
            if (crossed) OnLineCrossing(in f);
            // pit road turned on again before the out-lap ended: not a clean stop
            else if (_phase == Phase.WaitOutLap && f.OnPitRoad && !_prevOnPitRoad) _phase = Phase.Idle;
        }
        else if (_hasPrev && f.OnPitRoad && !_prevOnPitRoad && _prevOnTrack && !moved)
        {
            Enter(in f, lapMeanS);
        }

        if (crossed) _lapStartTime = f.SessionTime;
        _hasPrev = true;
        _prevOnPitRoad = f.OnPitRoad;
        _prevOnTrack = f.IsOnTrack;
        _prevPct = f.LapDistPct;
        _prevLapCompleted = f.LapCompleted;
    }

    private void Enter(in TelemetryFrame f, double lapMeanS)
    {
        if (!_entryLearned && f.LapDistPct is >= 0f and <= 1f)
        {
            _entryLearned = true;
            _pendingEntry = true;
            _entryPct = f.LapDistPct;
        }
        _stopLapMeanS = lapMeanS;
        _reachedStall = f.PlayerCarInPitStall;
        _inLapS = double.NaN;
        // without the start of this lap the in-lap is unknown: no loss from this stop
        _phase = double.IsNaN(_lapStartTime) ? Phase.Idle : Phase.InPitLane;
    }

    private void OnLineCrossing(in TelemetryFrame f)
    {
        if (_phase == Phase.InPitLane)
        {
            _inLapS = f.SessionTime - _lapStartTime;
            _inLapEnd = f.SessionTime;
            _phase = Phase.WaitOutLap;
            return;
        }
        // end of the out-lap
        _phase = Phase.Idle;
        double outLapS = f.SessionTime - _inLapEnd;
        if (!_reachedStall || !(_stopLapMeanS > 0) || double.IsNaN(_inLapS)) return;
        double loss = _inLapS + outLapS - 2 * _stopLapMeanS;
        if (!double.IsFinite(loss) || loss < 0) return;
        _lossSum += loss;
        _lossCount++;
        _lossSec = _lossSum / _lossCount;
        _pendingLoss = true;
    }

    private static float WrapDelta(float a, float b)
    {
        float d = MathF.Abs(a - b);
        return d > 0.5f ? 1f - d : d;
    }

    /// <summary>True once per new learned value; the pipeline then saves it to the profile on the I/O thread. A null value
    /// is not learned (left as it is in the profile).</summary>
    public bool TryTake(out double? pitEntryPct, out double? pitLossSec)
    {
        pitEntryPct = _pendingEntry ? _entryPct : null;
        pitLossSec = _pendingLoss ? _lossSec : null;
        bool any = _pendingEntry || _pendingLoss;
        _pendingEntry = _pendingLoss = false;
        return any;
    }

    /// <summary>New session or connection: forgets the stop in progress and what was learned this session.</summary>
    public void Reset()
    {
        _hasPrev = _prevOnPitRoad = _prevOnTrack = false;
        _prevPct = 0;
        _prevLapCompleted = 0;
        _lapStartTime = double.NaN;
        _phase = Phase.Idle;
        _inLapS = _inLapEnd = _stopLapMeanS = 0;
        _reachedStall = false;
        _entryLearned = false;
        _lossSum = 0;
        _lossCount = 0;
        _pendingEntry = _pendingLoss = false;
    }
}
