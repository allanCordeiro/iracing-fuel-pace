using FuelPace.Core.Telemetry;

namespace FuelPace.Core.Race;

/// <summary>What <see cref="PitLearner.TryTake"/> hands over: a null value was not learned (left as it is in the profile).
/// The lane loss is the stop's loss minus its time stopped in the stall, the service is the time stopped while not
/// fuelling, and the refuel rate is liters per second while the tank fills (all session means).</summary>
public struct LearnedPit
{
    public double? EntryPct, LossSec, LaneLossSec, ServiceSec, RefuelLps;
}

/// <summary>
/// PRD v3.1 §9: learns the profile's <c>pitEntryPct</c> (the LapDistPct where OnPitRoad turns on, at the first stop of the
/// session) and <c>pitLossSec</c> (mean of (in-lap + out-lap) − 2 × the mean lap time over the session's stops). Telemetry
/// thread, every frame, zero allocation.
/// <para>A stop is the lap in progress when OnPitRoad turns on (in-lap, measured from the previous line crossing to the next)
/// plus the lap after it (out-lap). A tow, a reset to the pits (the position jumps), leaving the car or a replay discards
/// it: iRacing moved the car, the driver did not. A stop that never reached the stall (drive-through) gives the entry but no
/// loss.</para>
/// <para>2026-12-01 (Allan): the stall time splits the loss into the lane (loss − stall) and the service (stall − time
/// fuelling), and the fuel added over the time fuelling gives the refuel rate, so page 2 can predict the next stop from
/// its liters. The rate belongs to the car: any refuel seen in the stall with the driver in the car teaches it, even in a
/// stop whose loss is dropped.</para>
/// </summary>
public sealed class PitLearner
{
    /// <summary>A step of LapDistPct larger than this between two frames is a teleport (reset), not driving.</summary>
    private const float JumpPct = 0.1f;

    /// <summary>Feedback 2026-12-19: how far (laps) the car must be driven off pit road, since it was last placed, before pit
    /// road turning on is an entry. Getting in the car, LapDistPct goes from 0 to the stall and can slip under
    /// <see cref="JumpPct"/>; more than one such step can never be a placement.</summary>
    private const float MinDrivenPct = JumpPct;

    private enum Phase { Idle, InPitLane, WaitOutLap }

    /// <summary>Fuel steps smaller than this (L) are noise, not a refuel.</summary>
    private const float RefuelStepL = 0.0005f;

    /// <summary>A refuel shorter or smaller than these does not teach the rate.</summary>
    private const double MinRefuelL = 1, MinRefuelS = 1;

    private bool _hasPrev, _prevOnPitRoad, _prevOnTrack;
    private float _prevPct, _prevFuel, _drivenPct;
    private double _prevTime;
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

    // the stall: the current stay (start, fuel added, first and last fuelling frames) and this stop's totals
    private bool _inStall;
    private double _stallStart, _refuelL, _refuelFirst = double.NaN, _refuelLast;
    private double _stopStallS, _stopRefuelS;

    // the session's lane / service means and the refuel rate (all the fuel over all the time fuelling)
    private double _laneSum, _serviceSum, _rateL, _rateS;
    private int _splitCount;
    private bool _pendingSplit, _pendingRate;

    /// <param name="lapMeanS">The mean lap time the loss is measured against (s); NaN = unknown.</param>
    public void Update(in TelemetryFrame f, double lapMeanS)
    {
        if (f.IsReplayPlaying) { _hasPrev = false; _inStall = false; _phase = Phase.Idle; return; }

        bool crossed = _hasPrev && f.LapCompleted > _prevLapCompleted;
        bool jumped = _hasPrev && WrapDelta(f.LapDistPct, _prevPct) > JumpPct;
        bool moved = f.PlayerCarTowTime > 0 || jumped || !f.IsOnTrack;
        if (moved) { _phase = Phase.Idle; _lapStartTime = double.NaN; } // the lap in progress is not a clean in-lap
        if (moved) _drivenPct = 0;
        else if (_hasPrev && !f.OnPitRoad && !_prevOnPitRoad && _drivenPct <= MinDrivenPct) _drivenPct += WrapDelta(f.LapDistPct, _prevPct);
        Stall(in f, moved);

        if (_phase != Phase.Idle)
        {
            if (f.OnPitRoad && f.PlayerCarInPitStall) _reachedStall = true;
            if (crossed) OnLineCrossing(in f);
            // pit road turned on again before the out-lap ended: not a clean stop
            else if (_phase == Phase.WaitOutLap && f.OnPitRoad && !_prevOnPitRoad) _phase = Phase.Idle;
        }
        else if (_hasPrev && f.OnPitRoad && !_prevOnPitRoad && _prevOnTrack && !moved && _drivenPct > MinDrivenPct)
        {
            Enter(in f, lapMeanS);
        }

        if (crossed) _lapStartTime = f.SessionTime;
        _hasPrev = true;
        _prevOnPitRoad = f.OnPitRoad;
        _prevOnTrack = f.IsOnTrack;
        _prevPct = f.LapDistPct;
        _prevLapCompleted = f.LapCompleted;
        _prevFuel = f.FuelLevel;
        _prevTime = f.SessionTime;
    }

    /// <summary>Times the stay in the stall and the fuel added during it; a stay ends when the car leaves the stall (kept)
    /// or is moved / left by the driver (dropped: a driver swap's tank is not a refuel).</summary>
    private void Stall(in TelemetryFrame f, bool moved)
    {
        bool inStall = f.PlayerCarInPitStall && f.IsOnTrack && !moved;
        if (_inStall && inStall)
        {
            if (f.FuelLevel > _prevFuel + RefuelStepL)
            {
                if (double.IsNaN(_refuelFirst)) _refuelFirst = _prevTime;
                _refuelLast = f.SessionTime;
                _refuelL += f.FuelLevel - _prevFuel;
            }
            return;
        }
        if (_inStall && !moved && f.IsOnTrack) EndStall(f.SessionTime);
        _inStall = inStall;
        if (inStall)
        {
            _stallStart = f.SessionTime;
            _refuelL = 0;
            _refuelFirst = double.NaN;
        }
    }

    private void EndStall(double now)
    {
        double refuelS = double.IsNaN(_refuelFirst) ? 0 : _refuelLast - _refuelFirst;
        if (_refuelL >= MinRefuelL && refuelS >= MinRefuelS)
        {
            _rateL += _refuelL;
            _rateS += refuelS;
            _pendingRate = true;
        }
        _stopStallS += now - _stallStart;
        _stopRefuelS += refuelS;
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
        _stopStallS = _stopRefuelS = 0;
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

        double lane = loss - _stopStallS, service = _stopStallS - _stopRefuelS;
        if (_stopStallS > 0 && lane >= 0 && service >= 0)
        {
            _laneSum += lane;
            _serviceSum += service;
            _splitCount++;
            _pendingSplit = true;
        }
    }

    private static float WrapDelta(float a, float b)
    {
        float d = MathF.Abs(a - b);
        return d > 0.5f ? 1f - d : d;
    }

    /// <summary>True once per new learned value; the pipeline then saves it to the profile on the I/O thread. A null value
    /// is not learned (left as it is in the profile).</summary>
    public bool TryTake(out LearnedPit learned)
    {
        learned = default;
        if (_pendingEntry) learned.EntryPct = _entryPct;
        if (_pendingLoss) learned.LossSec = _lossSec;
        if (_pendingSplit)
        {
            learned.LaneLossSec = _laneSum / _splitCount;
            learned.ServiceSec = _serviceSum / _splitCount;
        }
        if (_pendingRate) learned.RefuelLps = _rateL / _rateS;
        bool any = _pendingEntry || _pendingLoss || _pendingSplit || _pendingRate;
        _pendingEntry = _pendingLoss = _pendingSplit = _pendingRate = false;
        return any;
    }

    /// <summary>New session or connection: forgets the stop in progress and what was learned this session.</summary>
    public void Reset()
    {
        _hasPrev = _prevOnPitRoad = _prevOnTrack = false;
        _prevPct = _drivenPct = 0;
        _prevLapCompleted = 0;
        _lapStartTime = double.NaN;
        _phase = Phase.Idle;
        _inLapS = _inLapEnd = _stopLapMeanS = 0;
        _reachedStall = false;
        _entryLearned = false;
        _lossSum = 0;
        _lossCount = 0;
        _pendingEntry = _pendingLoss = false;
        _prevFuel = 0;
        _prevTime = 0;
        _inStall = false;
        _stallStart = _refuelL = _refuelLast = 0;
        _refuelFirst = double.NaN;
        _stopStallS = _stopRefuelS = 0;
        _laneSum = _serviceSum = _rateL = _rateS = 0;
        _splitCount = 0;
        _pendingSplit = _pendingRate = false;
    }
}
