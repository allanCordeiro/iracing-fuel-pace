using FuelPace.Core.Baselines;
using FuelPace.Core.Capture;
using FuelPace.Core.Diagnostics;
using FuelPace.Core.Display;
using FuelPace.Core.Laps;
using FuelPace.Core.Race;
using FuelPace.Core.Storage;
using FuelPace.Core.Strategy;
using FuelPace.Core.Telemetry;

namespace FuelPace.Core.Pipeline;

/// <summary>
/// Per-tick wiring: lap detection, stint and leader tracking every frame (60 Hz), strategy every
/// <see cref="StrategyEvery"/>th frame (10 Hz) followed by the v3 <see cref="GlanceViewBuilder"/> (PRD v3 §8.4), capture
/// start/stop and profile persistence. <see cref="Tick"/> runs on the telemetry thread and allocates nothing while no capture
/// starts or stops. <see cref="OnLayout"/>, <see cref="OnSessionContext"/>, <see cref="SetConfig"/>,
/// <see cref="SetGlanceConfig"/>, <see cref="SetStopsConfig"/>, the capture requests and the stint commands may come from
/// any thread; they swap references (or set request flags) the next tick picks up.
/// </summary>
public sealed class TelemetryPipeline : ILapSink
{
    public const int StrategyEvery = 6;
    /// <summary>Strategy runs per <see cref="DiagEvent.StrategyTrace"/> (1 Hz).</summary>
    private const int TraceEvery = 10;
    private const int UnlimitedLaps = 32767;
    private const int NoRequest = 0, StartRequest = 1, StopRequest = 2;
    /// <summary>PRD v3.1 §4.3: the fuel rise on pit road that counts as a refuel.</summary>
    private const float RefuelRiseL = 0.05f;

    private readonly TimeProvider _clock;
    private readonly ProfileStore? _store;
    private readonly BackgroundWorkQueue? _io;
    private readonly DiagLog _log;
    private readonly LapDetector _detector;
    private readonly CaptureSession _capture;
    private readonly StintTracker _stint;
    private readonly LeaderPaceTracker _leader;
    private readonly StintPlanner _planner = new();
    private readonly PitLearner _pitLearner = new();
    private SignalHysteresis _hysteresis;
    private TimedLapsHold _lapsHold;
    // Feedback 2026-11-14: my lap count when the checkered flag came out (session _checkeredSession), or -1 for none yet.
    private int _checkeredSession = -1, _checkeredLap;
    private bool _finishedAtCheckered;

    // Written by any thread, read by the tick.
    private StrategyConfig _requestedCfg;
    /// <summary>A box so the multi-field config is swapped whole (no torn read); a new box per change, none per tick.</summary>
    private GlanceBox _glance;
    private SessionContext? _ctx;
    private VarLayout? _layout;
    private int _request;
    private volatile bool _captureActive;
    private StopsConfig _stopsCfg = new();
    /// <summary>DP5: the net ±1 laps asked since the last strategy run, and a pending "X back to auto" (0/1).</summary>
    private int _stintDelta, _stintAuto;

    // Telemetry thread only.
    private StrategyConfig _cfg;
    private SessionContext? _appliedCtx;
    private SessionContext? _captureCtx;
    private int _captureSessionNum;
    private int _sessionNum;
    private bool _hasSessionNum;
    private long _ticks;
    private int _strategyRuns;
    private double _lastSessionTime;
    private double _lastLapL = double.NaN, _lastLapTimeS = double.NaN;
    private bool _lastLapInvalid;

    private SessionContext? _bopCtx;
    private float _bopPower = float.NaN, _bopWeight = float.NaN;
    private bool _bopMismatch;

    private bool _hasPrevState;
    private SignalState _prevRaw, _prevShown;
    private InsightKind _prevInsight;

    /// <summary>The lap whose half-way <see cref="DiagEvent.LapPlan"/> was already logged.</summary>
    private int _halfLapLogged = -1;

    // PRD v3.1 stops mode, telemetry thread only.
    /// <summary>The plan of the last strategy run: a new mode or X resets the shown state's hysteresis.</summary>
    private PlanMode _planMode;
    private int _planBoxLap = -1;
    /// <summary>DP4: the Lr to the flag, the feasible limit and the "~" of the last run outside INATIVO.</summary>
    private double _outlookLr = double.NaN, _outlookLim = double.NaN;
    private bool _outlookEstimate;
    /// <summary>A line crossing in the car since the last strategy run (any tick), and the lap of the last frame in the car.</summary>
    private bool _crossed, _hasLapInCar;
    private int _lapInCar;
    /// <summary>RefuelledThisStop: the fuel rose more than <see cref="RefuelRiseL"/> on pit road, or the driver came back to
    /// the car; kept until the first line crossing outside INATIVO. <see cref="_stopFuel"/>: the lowest fuel since pit entry
    /// (the fuel on track before it).</summary>
    private bool _refuelled, _outOfCar;
    private float _stopFuel = float.NaN;
    /// <summary>The session state of the last strategy run (-1 none), for the race start.</summary>
    private int _runSessionState = -1;
    /// <summary>The auto-mode config for the flag call in a manual stint mode (page 2 counts to the flag); rebuilt only when
    /// the config changes.</summary>
    private StrategyConfig? _flagCfgFor, _flagCfg;

    /// <param name="glance">The display settings of the v3 view; by default <see cref="GlanceConfig.Default"/> with the
    /// strategy's reserve.</param>
    public TelemetryPipeline(StrategyConfig cfg, TimeProvider clock, ProfileStore? store, BackgroundWorkQueue? io, DiagLog? log = null,
        GlanceConfig? glance = null)
    {
        _requestedCfg = _cfg = cfg;
        _glance = new GlanceBox(glance ?? GlanceConfig.Default with { ReserveL = cfg.ReserveL });
        _clock = clock;
        _store = store;
        _io = io;
        _log = log ?? DiagLog.Null;
        _detector = new LapDetector(this, _log);
        _capture = new CaptureSession(clock, _log);
        _stint = new StintTracker(cfg.MeanWindow, _log);
        _leader = new LeaderPaceTracker(cfg.MeanWindow, _log);
    }

    /// <summary>Raised on the telemetry thread when a capture stops, with the profile key it belongs to. Subscribers get a
    /// copy (the I/O thread works on the original); an exception they throw is logged and does not stop the save.</summary>
    public event Action<CaptureRecord, string>? CaptureCompleted;

    /// <summary>Raised on the telemetry thread for each lap an active capture records, with the capture's valid and total
    /// counts so far. The lap in progress at the stop is not reported here (it arrives with <see cref="CaptureCompleted"/>).
    /// The lap belongs to the capture: copy what you need, do not keep or change it. An exception a subscriber throws is
    /// logged.</summary>
    public event Action<CapturedLap, int, int>? CaptureLapRecorded;

    /// <summary>Optional observer called on the telemetry thread for every lap the detector emits (including the lap in
    /// progress at <see cref="Flush"/>). Null by default; the call costs nothing when unset.</summary>
    public ILapSink? LapObserver { get; set; }

    public OverlayStatePublisher Overlay { get; } = new();

    public bool CaptureActive => _captureActive;

    /// <summary>Short car name of the session context (decision 3); empty before the first one.</summary>
    public string CarShort => Volatile.Read(ref _ctx)?.CarShort ?? "";

    /// <summary>Short track name of the session context (decision 3); empty before the first one.</summary>
    public string TrackShort => Volatile.Read(ref _ctx)?.TrackShort ?? "";

    /// <summary>The race leader's pace as the strategy sees it. Telemetry thread only (diagnostics and tests).</summary>
    internal LeaderPace Leader => _leader.Current;

    internal TimeProvider Clock => _clock;

    public void OnLayout(VarLayout layout) => Volatile.Write(ref _layout, layout);

    /// <summary>Installs the session info with the profile just loaded for it (null: none on disk).</summary>
    public void OnSessionContext(SessionInfo info, ProfileDocument? profile) => Install(new SessionContext(info, profile, profileLoaded: true));

    /// <summary>
    /// I-4: installs <paramref name="info"/> keeping the profile already in use when it was loaded (or saved) for the same
    /// <see cref="SessionInfo.ProfileKey"/>; the context is left alone when nothing it uses changed. False when the caller
    /// must load the profile and call <see cref="OnSessionContext"/>: no context yet, another key, or the last load failed.
    /// </summary>
    internal bool TryReuseProfile(SessionInfo info)
    {
        while (true)
        {
            var cur = Volatile.Read(ref _ctx);
            if (cur is null || !cur.ProfileLoaded || cur.ProfileKey != info.ProfileKey) return false;
            if (SameInfo(cur.Info, info)) return true;
            var next = new SessionContext(info, cur.Profile, profileLoaded: true);
            if (ReferenceEquals(Interlocked.CompareExchange(ref _ctx, next, cur), cur)) return true;
        }
    }

    /// <summary>I-2b: the profile could not be read (I/O error). Keeps the profile in use for the same key (never replaced by
    /// "no baseline"); otherwise installs the session with none. The next session-info change retries the load.</summary>
    internal void OnSessionContextProfileUnavailable(SessionInfo info)
    {
        while (true)
        {
            var cur = Volatile.Read(ref _ctx);
            bool sameKey = cur is not null && cur.ProfileKey == info.ProfileKey;
            // A profile already in use for this key (e.g. just saved by a capture) stays, and counts as loaded.
            var next = new SessionContext(info, sameKey ? cur!.Profile : null, profileLoaded: sameKey && cur!.ProfileLoaded);
            if (ReferenceEquals(Interlocked.CompareExchange(ref _ctx, next, cur), cur)) return;
        }
    }

    private void Install(SessionContext ctx) => Volatile.Write(ref _ctx, ctx);

    private static bool SameInfo(SessionInfo a, SessionInfo b) =>
        a.Sessions.SequenceEqual(b.Sessions) && a == b with { Sessions = a.Sessions };

    /// <summary>Takes effect on the next tick; a different <see cref="StrategyConfig.MeanWindow"/> only resizes the means (stint and history kept).</summary>
    public void SetConfig(StrategyConfig cfg) => Volatile.Write(ref _requestedCfg, cfg);

    /// <summary>The display settings the next strategy run builds the <see cref="GlanceView"/> with.</summary>
    public GlanceConfig GlanceConfig => Volatile.Read(ref _glance).Value;

    /// <summary>Takes effect on the next strategy run (PRD v3 §8.4); the engine is not affected.</summary>
    public void SetGlanceConfig(in GlanceConfig cfg) => Volatile.Write(ref _glance, new GlanceBox(cfg));

    /// <summary>PRD v3.1 §8: the stops-mode settings the next strategy run uses.</summary>
    public StopsConfig StopsConfig => Volatile.Read(ref _stopsCfg);

    /// <summary>Takes effect on the next strategy run.</summary>
    public void SetStopsConfig(StopsConfig cfg) => Volatile.Write(ref _stopsCfg, cfg);

    /// <summary>DP5 / PRD v3.1 §7.2: +1 / −1 lap on the box lap X, applied by the next strategy run. Any thread; requests
    /// add up until then.</summary>
    public void RequestStintAdjust(int delta)
    {
        if (delta != 0) Interlocked.Add(ref _stintDelta, delta);
    }

    /// <summary>DP5: X back to the automatic value on the next strategy run; drops the ±1 asked before it. Any thread.</summary>
    public void RequestStintAuto()
    {
        // The delta first: a ±1 asked after this call survives it (the run applies "auto", then the delta).
        Interlocked.Exchange(ref _stintDelta, 0);
        Volatile.Write(ref _stintAuto, 1);
    }

    /// <summary>The profile document of the session context in use (tests).</summary>
    internal ProfileDocument? CurrentProfile => Volatile.Read(ref _ctx)?.Profile;

    /// <summary>The stint commands not yet taken by a strategy run (tests).</summary>
    internal (int Delta, bool Auto) PendingStintRequests => (Volatile.Read(ref _stintDelta), Volatile.Read(ref _stintAuto) != 0);

    /// <summary>Starts a capture on the next tick that has a session context. The last request wins.</summary>
    public void RequestCaptureStart() => Volatile.Write(ref _request, StartRequest);

    /// <summary>Stops the capture on the next tick. The last request wins.</summary>
    public void RequestCaptureStop() => Volatile.Write(ref _request, StopRequest);

    public void Tick(in TelemetryFrame f)
    {
        ApplyConfig();
        var ctx = Volatile.Read(ref _ctx);
        if (!ReferenceEquals(ctx, _appliedCtx))
        {
            _appliedCtx = ctx;
            if (ctx is not null) _detector.SetTrackLength(ctx.TrackLengthM);
        }
        _lastSessionTime = f.SessionTime;

        ApplyCaptureRequest(ctx, in f);
        // Review Focus 1: a capture never spans two profiles or two sessions; it is saved under the one it started in.
        if (_capture.IsActive && ctx is not null
            && ((!ReferenceEquals(ctx, _captureCtx) && ctx.ProfileKey != _captureCtx!.ProfileKey) || f.SessionNum != _captureSessionNum))
            StopCapture(auto: true, f.SessionTime);

        _detector.Update(in f);
        // I-5: practice or qualifying laps (including one the detector closed on this very frame) must not reach the
        // new session's stint, last lap or leader pace.
        if (!_hasSessionNum || f.SessionNum != _sessionNum)
        {
            if (_hasSessionNum)
            {
                // N-2: the previous session's last lap may still wait (≤ 5 s) for its official time; emit it now, while
                // the history is still there to be cleared, so it cannot reach the new stint or last lap later.
                _detector.ResolvePendingNow();
                ResetHistory();
            }
            _sessionNum = f.SessionNum;
            _hasSessionNum = true;
        }
        _stint.Update(in f);
        TrackStop(in f);
        // PRD v3.1 §9 (front E): pit entry and pit loss, learned every frame and saved off the telemetry thread.
        _pitLearner.Update(in f, Positive(_stint.MeanLapS, ctx?.Baseline?.LapMeanS ?? double.NaN));
        if (_pitLearner.TryTake(out var learned)) SaveLearned(ctx, in learned);
        var layout = Volatile.Read(ref _layout);
        if (layout?.HasCarIdx ?? f.HasCarIdx) _leader.Update(in f);

        if (_ticks++ % StrategyEvery == 0) RunStrategy(ctx, layout, in f);
    }

    /// <summary>End of data (end of file or lost connection): an active capture is stopped (and saved), the detector emits
    /// the lap in progress, and the stint, leader history and last lap are cleared so a new connection starts fresh (I-5).</summary>
    public void Flush()
    {
        if (_capture.IsActive)
        {
            bool manual = Interlocked.Exchange(ref _request, NoRequest) == StopRequest;
            StopCapture(auto: !manual, _lastSessionTime);
        }
        _detector.Flush();
        ResetHistory();
        _hasSessionNum = false;
    }

    /// <summary>Forgets what belongs to the previous session or connection: stint, per-car leader history, last lap.</summary>
    private void ResetHistory()
    {
        _stint.Reset();
        _leader.Reset();
        _planner.Reset();
        _pitLearner.Reset();
        _lastLapL = _lastLapTimeS = double.NaN;
        _lastLapInvalid = false;
        _planMode = PlanMode.Race;
        _planBoxLap = -1;
        _outlookLr = _outlookLim = double.NaN;
        _outlookEstimate = false;
        _crossed = _hasLapInCar = _refuelled = _outOfCar = false;
        _stopFuel = float.NaN;
        _runSessionState = -1;
        _halfLapLogged = -1;
    }

    /// <summary>PRD v3.1 §4.3, every frame: the line crossings and the refuel of a stop, seen only with the driver in the
    /// car (outside it the fuel reads 0). Coming back to the car counts as a refuel (Review Focus 1: a driver swap), so X
    /// is chosen again at the next line.</summary>
    private void TrackStop(in TelemetryFrame f)
    {
        if (!f.IsOnTrack || f.IsReplayPlaying)
        {
            _outOfCar = true;
            // DP4 (fix round 1): page 2 must not show, on the return, an Lr from before a driver swap.
            _outlookLr = _outlookLim = double.NaN;
            _outlookEstimate = false;
            return;
        }
        if (_hasLapInCar && f.Lap > _lapInCar) _crossed = true;
        _lapInCar = f.Lap;
        _hasLapInCar = true;
        if (_outOfCar)
        {
            _outOfCar = false;
            _refuelled = true;
        }
        if (f.OnPitRoad || f.PlayerCarInPitStall)
        {
            if (f.FuelLevel - _stopFuel > RefuelRiseL) _refuelled = true;
            if (!(f.FuelLevel >= _stopFuel)) _stopFuel = f.FuelLevel;
        }
        else _stopFuel = f.FuelLevel;
    }

    public void OnLapCompleted(in CompletedLap lap)
    {
        int recorded = _capture.TotalCount;
        _capture.OnLapCompleted(in lap);
        if (_capture.IsActive && _capture.TotalCount != recorded && CaptureLapRecorded is { } handlers)
        {
            try { handlers(_capture.LastLap!, _capture.ValidCount, _capture.TotalCount); }
            catch (Exception e) { _log.Exception("capture", e); }
        }
        LapObserver?.OnLapCompleted(in lap);
        if (!lap.Stats.EndObserved) return; // the lap in progress emitted by Flush is not a "last lap"
        _stint.OnLapCompleted(in lap);
        // Feedback 2026-11-28: a lap with a reset (driver swap, tow, out of world) has no meaningful fuel use: "—" in ULT.
        _lastLapL = (lap.Reasons & LapReasons.Reset) != 0 ? double.NaN : lap.FuelUsedL;
        _lastLapInvalid = lap.Reasons != LapReasons.None;
        _lastLapTimeS = lap.TimeS;
    }

    private void ApplyConfig()
    {
        var cfg = Volatile.Read(ref _requestedCfg);
        if (ReferenceEquals(cfg, _cfg)) return;
        if (cfg.MeanWindow != _cfg.MeanWindow)
        {
            // R15: a settings change must not restart the stint (stint-mode laps remaining) or drop lap history.
            _stint.Resize(cfg.MeanWindow);
            _leader.SetMeanWindow(cfg.MeanWindow);
        }
        _cfg = cfg;
    }

    private void RunStrategy(SessionContext? ctx, VarLayout? layout, in TelemetryFrame f)
    {
        var cfg = _cfg;
        var baseline = ctx?.Baseline;
        var session = ctx?.FindSession(f.SessionNum);
        var leader = _leader.Current;
        int me = layout is null || layout.Has(TelemetryVarId.PlayerCarIdx) ? f.PlayerCarIdx : ctx?.Info.DriverCarIdx ?? -1;
        bool recording = _capture.IsActive;
        ReadOnlySpan<float> profile = ctx is null ? default : ctx.BaselineProfile;

        var input = new StrategyInput
        {
            SessionTime = f.SessionTime,
            FuelL = f.FuelLevel,
            LapDistPct = f.LapDistPct,
            // R13: a lap whose start was not seen has partial fuel use; "—" beats a wrong number.
            LapProjectionL = _detector.CurrentLapHasPit || !_detector.CurrentLapStartObserved
                ? double.NaN
                : FuelProjection.Project(_detector.CurrentLapFuelUsedL, _detector.CurrentLapDistPct, profile),
            LastLapL = _lastLapL,
            LastLapInvalid = _lastLapInvalid,
            LastLapTimeS = _lastLapTimeS,
            StintMeanL = _stint.MeanFuelL,
            StintMeanLapS = _stint.MeanLapS,
            StintLapsDone = _stint.LapsDone,
            StintValidLaps = _stint.ValidLaps,
            PreviousStintMeanL = _stint.PreviousStintMeanL,
            SessionTimeRemain = PlausibleTimeRemain(f.SessionTimeRemain, f.SessionTime, session),
            SessionLapsRemainEx = f.SessionLapsRemainEx,
            LeaderPaceS = leader.PaceS,
            LeaderLapDistPct = leader.LeaderLapDistPct,
            EstLapTimeS = ctx?.Info.EstLapTimeS ?? double.NaN,
            Inactive = ctx is null || f.OnPitRoad || f.PlayerCarInPitStall || !f.IsOnTrack || f.IsReplayPlaying
                || f.SessionState is not (4 or 5),
            IsElectric = layout?.IsElectric ?? false,
            Caution = (f.SessionFlags & LapValidator.CautionMask) != 0,
            IsRaceSession = session is not null && session.Type == "Race",
            LeaderFinished = f.SessionState == 5,
            IFinished = TookTheFlag(in f, leader.LeaderCarIdx >= 0 && leader.LeaderCarIdx == me),
            IAmLeader = leader.LeaderCarIdx >= 0 && leader.LeaderCarIdx == me,
            LeaderCarIdx = leader.LeaderCarIdx,
            BopMismatch = BopMismatch(ctx, in f),
            Recording = recording,
            RecValid = recording ? _capture.ValidCount : 0,
            RecTotal = recording ? _capture.TotalCount : 0,
            Race = RaceOf(session, f.SessionLapsRemainEx),
            // DP1: none for the v3 call and engine call 1; engine call 2 sets it in stops mode.
            LapsRemainingOverride = double.NaN,
        };

        // ---- PRD v3.1 stops mode. DP5: the stint commands are taken here, once per strategy run.
        var stopsCfg = Volatile.Read(ref _stopsCfg);
        TakeStintCommands();
        double cap = TankCapacity(ctx, stopsCfg);
        double usableTank = cap > 0 && cap - cfg.ReserveL > 0 ? cap - cfg.ReserveL : double.NaN;
        double planMean = FirstKnown(_stint.MeanFuelL, _stint.PreviousStintMeanL, baseline?.FuelMeanL ?? double.NaN); // DP3
        bool onPit = f.OnPitRoad || f.PlayerCarInPitStall;
        bool crossed = _crossed;
        _crossed = false;
        var plan = new PlannerInput
        {
            SessionTime = f.SessionTime, FuelL = f.FuelLevel, ReserveL = cfg.ReserveL, LapDistPct = f.LapDistPct,
            PlanMeanL = planMean, UsableTankL = usableTank, PitEntryPct = ctx?.Profile?.PitEntryPct ?? double.NaN,
            Lap = f.Lap, Inactive = input.Inactive, OnPitRoad = onPit, RefuelledThisStop = _refuelled, CrossedLine = crossed,
            RaceStart = input.IsRaceSession && f.SessionState == 4 && _runSessionState is >= 1 and <= 3,
            // DP1: CFG-V31-01 automatic and no manual stint mode
            Enabled = stopsCfg.Auto && cfg.Mode == LapsMode.Auto,
        };
        _runSessionState = f.SessionState;
        // DP4: on pit road with the driver in the car, page 2 (and the last-stint cap) keep the Lr of the last run
        // outside INATIVO; it is forgotten when the driver leaves the car (TrackStop).
        bool driverOnPit = ctx is not null && onPit && f.IsOnTrack && !f.IsReplayPlaying && f.SessionState is 4 or 5;
        var stops = StopsState.None;
        var shownInput = input;
        OverlayState s, flag;

        if (!plan.Enabled)
        {
            // The v3 path: one call, the real hysteresis and lap history (DP2).
            s = FuelStrategyEngine.Compute(in input, baseline, cfg, ref _hysteresis, ref _lapsHold);
            flag = s;
            if (cfg.Mode == LapsMode.Stint)
            {
                // Page 2 counts to the flag, not to the end of the manual stint: an extra call after the shown one, which
                // it leaves untouched (the stint count does not use the lap history).
                var fresh = default(SignalHysteresis);
                flag = FuelStrategyEngine.Compute(in input, baseline, FlagConfig(cfg), ref fresh, ref _lapsHold);
            }
            _planner.Update(in plan, ref stops); // off: race mode, and the commands taken above are dropped
        }
        else
        {
            // DP2 call 1: to the flag, a fresh hysteresis (the raw state) and the real lap history.
            var fresh = default(SignalHysteresis);
            flag = FuelStrategyEngine.Compute(in input, baseline, cfg, ref fresh, ref _lapsHold);
            plan.LapsToFlag = !input.Inactive ? flag.LapsRemaining : driverOnPit ? _outlookLr : double.NaN;
            // Call 2 with the X of the last run, on copies: the planner drops X (V31-7) on the run whose shown state
            // would go NOT FEASIBLE, so stops mode never shows PIT. Lr_stint is capped at the flag, as the planner does.
            double probe = Math.Max(0, StintPlanner.LapsToBox(_planBoxLap, f.Lap, f.LapDistPct, plan.PitEntryPct));
            if (plan.LapsToFlag > 0 && probe > plan.LapsToFlag) probe = plan.LapsToFlag;
            shownInput.LapsRemainingOverride = _planMode == PlanMode.Stops ? probe : double.NaN;
            var hysteresis = _hysteresis;
            var laps = _lapsHold;
            s = FuelStrategyEngine.Compute(in shownInput, baseline, cfg, ref hysteresis, ref laps);

            plan.FlagRawState = flag.State;
            plan.ShownState = s.State;
            plan.FeasibleMinL = KnownLimit(flag.FeasibleMinL, s.FeasibleMinL);
            plan.RefL = FirstKnown(input.LapProjectionL, input.LastLapL, flag.MeanL); // the engine's ref
            _planner.Update(in plan, ref stops);

            if (stops.Mode == _planMode && stops.BoxLap == _planBoxLap)
                _hysteresis = hysteresis;
            else
            {
                // X or the mode moved: call 2 again with the new Lr_stint. A new plan (mode, ±1, auto, the line fixing X,
                // X gone by, V31-7) is a new target, not noise, so its state shows at once; the provisional out-lap value
                // keeps the hysteresis (the v2.1 anti-flicker rule).
                shownInput.LapsRemainingOverride = stops.Mode == PlanMode.Stops ? stops.BoxLapsRemaining : double.NaN;
                if (_planner.NewPlan) _hysteresis = default;
                laps = _lapsHold;
                s = FuelStrategyEngine.Compute(in shownInput, baseline, cfg, ref _hysteresis, ref laps);
            }
        }
        _planMode = stops.Mode;
        _planBoxLap = stops.BoxLap;
        if (crossed && !input.Inactive) _refuelled = false; // the planner fixed X at this crossing

        if (!input.Inactive)
        {
            _outlookLr = flag.LapsRemaining;
            _outlookEstimate = flag.TargetIsEstimate;
            if (!double.IsNaN(flag.FeasibleMinL)) _outlookLim = flag.FeasibleMinL;
        }
        var outlookIn = new OutlookInput
        {
            FuelL = f.FuelLevel, ReserveL = cfg.ReserveL, UsableTankL = usableTank,
            LapsToFlag = !input.Inactive || driverOnPit ? _outlookLr : double.NaN,
            MeanL = planMean, LapDistPct = f.LapDistPct, FeasibleMinL = KnownLimit(flag.FeasibleMinL, _outlookLim),
            FuelVsTimeB = baseline?.FuelVsTime?.B ?? double.NaN,
            PitLossS = ctx?.Profile?.PitLossSec ?? double.NaN, SplashMarginLaps = stopsCfg.SplashMarginLaps,
            PitLaneLossS = ctx?.Profile?.PitLaneLossSec ?? double.NaN, PitServiceS = ctx?.Profile?.PitServiceSec ?? double.NaN,
            RefuelLps = ctx?.Profile?.RefuelRateLps ?? double.NaN,
            // §6.3: the room in the tank at X, at the plan's burn (D5): cap − (C − Lr_stint × c)
            FreeTankAtBoxL = stops.Mode == PlanMode.Stops
                ? cap - Math.Max(0, f.FuelLevel - stops.BoxLapsRemaining * FirstKnown(stops.PlanFuelL, planMean, double.NaN))
                : double.NaN,
            GoalStops = stops.GoalStops, GoalIsMinusOne = stops.GoalIsMinusOne,
            IsEstimate = input.Inactive ? _outlookEstimate : flag.TargetIsEstimate,
            Stints = _stint.History,
        };
        stops.Outlook = RaceOutlookCalculator.Compute(in outlookIn);
        stops.OnPitRoad = f.OnPitRoad;
        stops.Caution = input.Caution;
        stops.InCar = f.IsOnTrack && !f.IsReplayPlaying;
        stops.Pills |= StintPlanner.OutlookPills(in stops, input.Caution);
        s.Stops = stops;

        var view = GlanceViewBuilder.Build(in s, in Volatile.Read(ref _glance).Value);
        var raceView = RaceViewBuilder.Build(in s);
        long versionBefore = Overlay.Version;
        Overlay.Publish(in s, in view, in raceView);
        EmitStrategyDiagnostics(in shownInput, in s, baseline, cfg, versionBefore);
        if (!input.Inactive) EmitLapPlan(in f, in s, in view, cfg, crossed);
    }

    /// <summary>Feedback 2026-12-19: twice per lap (the line and half-way), what page 1 counts, so a bundle without debug
    /// shows the FOLGA and the plan behind it.</summary>
    private void EmitLapPlan(in TelemetryFrame f, in OverlayState s, in GlanceView view, StrategyConfig cfg, bool crossed)
    {
        bool half = f.LapDistPct >= 0.5f && f.Lap != _halfLapLogged;
        if (half) _halfLapLogged = f.Lap;
        if ((!crossed && !half) || !_log.IsEnabled(DiagLevel.Info)) return;
        // the reference as the panel rounds it, so a blue margin is the FOLGA on screen
        double refL = Math.Round(FirstKnown(s.LapProjectionL, s.LastLapL, s.MeanL), 2, MidpointRounding.AwayFromZero);
        ref readonly var o = ref s.Stops.Outlook;
        _log.Emit(DiagLevel.Info, DiagEvent.LapPlan, f.SessionTime, f.Lap, s.Stops.BoxLap,
            f.FuelLevel, f.FuelLevel - cfg.ReserveL - s.LapsRemaining * refL, o.LapsToFlag, o.Stops > 0 ? -o.NeedL : o.SpareL);
        // feedback 2026-12-22 (D6): the goal, the plan's L/lap and what the NO BOX line says (-1 CHEIO, NaN no line)
        double nextL = view.NoBox switch { NoBoxKind.Liters => view.NoBoxLiters, NoBoxKind.Full => -1, _ => double.NaN };
        _log.Emit(DiagLevel.Info, DiagEvent.LapGoal, f.SessionTime, f.Lap, s.Stops.GoalStops, s.Stops.PlanFuelL, nextL);
    }

    /// <summary>DP5: hands the pending stint commands to the planner ("auto" first, then the net ±1 asked after it).</summary>
    private void TakeStintCommands()
    {
        if (Volatile.Read(ref _stintAuto) != 0 && Interlocked.Exchange(ref _stintAuto, 0) != 0) _planner.BackToAuto();
        if (Volatile.Read(ref _stintDelta) == 0) return;
        int delta = Interlocked.Exchange(ref _stintDelta, 0);
        if (delta != 0) _planner.Adjust(delta);
    }

    /// <summary>PRD v3.1 §4.2: the tank capacity, the manual one of CFG-V31-05 when set; U = cap − res is NaN when it is
    /// unknown or not above the reserve (Review Focus 4: no stops mode, "—" on page 2).</summary>
    private static double TankCapacity(SessionContext? ctx, StopsConfig stops) =>
        double.IsNaN(stops.TankOverrideL) ? ctx?.Info.TankCapacityL ?? double.NaN : stops.TankOverrideL;

    private static double KnownLimit(double a, double b) => double.IsNaN(a) ? b : a;

    /// <summary>The config of the flag call in a manual stint mode: the same, counting the laps automatically.</summary>
    private StrategyConfig FlagConfig(StrategyConfig cfg)
    {
        if (!ReferenceEquals(cfg, _flagCfgFor))
        {
            _flagCfg = cfg with { Mode = LapsMode.Auto };
            _flagCfgFor = cfg;
        }
        return _flagCfg!;
    }

    /// <summary>PRD v3.1 §9 (front E): the learned pit values go to the profile on the I/O thread, and the saved document
    /// replaces the one in use (as a saved capture does), so the planner sees them without a reload. The session info is
    /// passed so a first-ever session at a track creates its profile. Rare (once per stop), so the closure (in
    /// <see cref="EnqueueLearned"/>) is fine; a value learned before the session info arrived is dropped.</summary>
    private void SaveLearned(SessionContext? ctx, in LearnedPit learned)
    {
        if (ctx is null || _store is not { } store || _io is not { } io) return;
        EnqueueLearned(store, io, ctx.Info, ctx.ProfileKey, learned);
    }

    /// <summary>Its own method: a lambda that captures parameters makes the compiler allocate the closure on entry, so
    /// in <see cref="SaveLearned"/> it would allocate before the null checks, on every learned stop without a store.</summary>
    private void EnqueueLearned(ProfileStore store, BackgroundWorkQueue io, SessionInfo info, string key, LearnedPit learned)
    {
        if (!io.Enqueue(() =>
            {
                if (store.UpdateLearned(info, in learned) is { } doc) InstallSavedProfile(key, doc);
            }))
            _log.Text(DiagLevel.Error, "storage", "learned pit values not saved: I/O queue disposed");
    }

    /// <summary>
    /// Feedback 2026-11-14: the race clock read 0 for ~2 s at the green flag. The clock cannot have run longer than the session
    /// has, so a remainder below <c>length − SessionTime</c> (1 s of slack) is unavailable rather than "the last lap".
    /// </summary>
    private static double PlausibleTimeRemain(double remainS, double sessionTime, SessionDef? s) =>
        s?.TimeS is double length && remainS < length - sessionTime - 1 ? double.NaN : remainS;

    /// <summary>
    /// Feedback 2026-11-14: true once I crossed the line after the checkered flag came out (or I took it as the leader); the
    /// "rest of the lap" after the flag then belongs to the cool-down lap. Reset when the flag is gone or the session changes.
    /// </summary>
    private bool TookTheFlag(in TelemetryFrame f, bool iAmLeader)
    {
        if (f.SessionState != 5)
        {
            _checkeredSession = -1;
            return false;
        }
        if (_checkeredSession != f.SessionNum)
        {
            _checkeredSession = f.SessionNum;
            _checkeredLap = f.LapCompleted;
            _finishedAtCheckered = iAmLeader;
        }
        return _finishedAtCheckered || f.LapCompleted > _checkeredLap;
    }

    /// <summary>Decision 10: laps when the session has a lap count and the sim reports a finite remainder; else time; else unlimited.</summary>
    private static RaceKind RaceOf(SessionDef? s, int lapsRemainEx) =>
        s is null ? RaceKind.Unlimited
        : s.Laps.HasValue && lapsRemainEx < UnlimitedLaps ? RaceKind.Laps
        : s.TimeS.HasValue ? RaceKind.Time
        : RaceKind.Unlimited;

    /// <summary>True when the baseline has conditions and none matches this session's BoP; cached until the inputs change.</summary>
    private bool BopMismatch(SessionContext? ctx, in TelemetryFrame f)
    {
        if (ctx is null || ctx.Conditions.Length == 0) return false;
        if (!ReferenceEquals(ctx, _bopCtx) || !_bopPower.Equals(f.PlayerCarPowerAdjust) || !_bopWeight.Equals(f.PlayerCarWeightPenalty))
        {
            _bopCtx = ctx;
            _bopPower = f.PlayerCarPowerAdjust;
            _bopWeight = f.PlayerCarWeightPenalty;
            bool matched = false;
            foreach (var c in ctx.Conditions)
                if (c.Matches(f.PlayerCarPowerAdjust, f.PlayerCarWeightPenalty, ctx.Info.TankCapacityL)) { matched = true; break; }
            _bopMismatch = !matched;
        }
        return _bopMismatch;
    }

    private void EmitStrategyDiagnostics(in StrategyInput input, in OverlayState s, Baseline? baseline, StrategyConfig cfg, long versionBefore)
    {
        double refL = FirstKnown(s.LapProjectionL, s.LastLapL, s.MeanL);

        if (_log.IsEnabled(DiagLevel.Info))
        {
            // The engine only returns the displayed state; a fresh hysteresis gives the raw one.
            var fresh = default(SignalHysteresis);
            var laps = _lapsHold; // a copy: the same lap count as the shown state, without touching the history
            var raw = FuelStrategyEngine.Compute(in input, baseline, cfg, ref fresh, ref laps).State;
            if (!_hasPrevState || raw != _prevRaw || s.State != _prevShown)
                _log.Emit(DiagLevel.Info, DiagEvent.StateChanged, input.SessionTime, (int)raw, (int)s.State,
                    s.TargetL, refL, s.LapsRemaining, s.FeasibleMinL);
            _prevRaw = raw;
        }

        if (!_hasPrevState || s.Insight.Kind != _prevInsight)
            _log.Emit(DiagLevel.Debug, DiagEvent.InsightChanged, input.SessionTime, (int)s.Insight.Kind, 0,
                s.Insight.A, s.Insight.B, s.Insight.C);

        if (Overlay.Version != versionBefore)
            _log.Emit(DiagLevel.Debug, DiagEvent.OverlayVersion, input.SessionTime, (int)s.State, (int)s.Insight.Kind,
                s.FuelL, s.TargetL, s.LapsRemaining, refL);

        if (_strategyRuns++ % TraceEvery == 0 && _log.IsEnabled(DiagLevel.Trace))
        {
            int flags = (input.Inactive ? 1 : 0) | (input.Caution ? 2 : 0) | (input.IAmLeader ? 4 : 0) | (input.BopMismatch ? 8 : 0);
            double myPace = Positive(input.StintMeanLapS, Positive(baseline?.LapMeanS ?? double.NaN, input.EstLapTimeS));
            _log.Emit(DiagLevel.Trace, DiagEvent.StrategyTrace, input.SessionTime, (int)input.Race, flags,
                input.LapProjectionL, input.LastLapL, input.StintMeanL, myPace);
        }

        _hasPrevState = true;
        _prevShown = s.State;
        _prevInsight = s.Insight.Kind;
    }

    private void ApplyCaptureRequest(SessionContext? ctx, in TelemetryFrame f)
    {
        if (Volatile.Read(ref _request) == NoRequest) return;
        int req = Interlocked.Exchange(ref _request, NoRequest);
        if (req == StartRequest && !_capture.IsActive)
        {
            if (ctx is null)
            {
                // No session info yet: keep the request for a later tick unless a newer one arrived.
                Interlocked.CompareExchange(ref _request, StartRequest, NoRequest);
                return;
            }
            StartCapture(ctx, in f);
        }
        else if (req == StopRequest && _capture.IsActive)
            StopCapture(auto: false, f.SessionTime);
    }

    private void StartCapture(SessionContext ctx, in TelemetryFrame f)
    {
        var conditions = new CaptureConditions(f.TrackTempCrew, f.AirTemp, f.TrackWetness,
            f.PlayerCarPowerAdjust, f.PlayerCarWeightPenalty, ctx.Info.TankCapacityL);
        _capture.Start(f.SessionTime, ctx.ProfileKey, ctx.FindSession(f.SessionNum)?.Type ?? "", conditions);
        _captureCtx = ctx;
        _captureSessionNum = f.SessionNum;
        _captureActive = true;
        _log.Emit(DiagLevel.Info, DiagEvent.CaptureStarted, f.SessionTime, f.Lap);
    }

    private void StopCapture(bool auto, double sessionTime)
    {
        // A lap that already ended but still waits for its official time must reach the capture complete.
        _detector.ResolvePendingNow();
        bool hasInProgress = _detector.TrySnapshotInProgress(out var inProgress);
        var rec = _capture.Stop(hasInProgress, in inProgress);
        var ctx = _captureCtx!;
        _captureCtx = null;
        _captureActive = false;

        int valid = 0;
        foreach (var l in rec.Laps)
            if (l.Valid) valid++;
        _log.Emit(DiagLevel.Info, DiagEvent.CaptureStopped, sessionTime, valid, rec.Laps.Count, auto ? 1 : 0);

        if (CaptureCompleted is { } handlers)
        {
            try { handlers(rec.Clone(), ctx.ProfileKey); }
            catch (Exception e) { _log.Exception("capture", e); }
        }

        if (_store is { } store && _io is { } io)
        {
            if (!io.Enqueue(() => SaveCapture(store, ctx, rec)))
                _log.Text(DiagLevel.Error, "capture", "capture not saved: I/O queue disposed");
        }
    }

    /// <summary>I/O thread: append the capture to the profile it started in, save, and use the result if that profile is
    /// still current. <see cref="ProfileStore.AppendCapture"/> never throws; when the profile cannot be read or written the
    /// capture is kept in a pending file next to it, merged by the next save of that profile.</summary>
    private void SaveCapture(ProfileStore store, SessionContext ctx, CaptureRecord rec)
    {
        var doc = store.AppendCapture(ctx.Info, rec, _clock.GetUtcNow());
        if (doc is not null) InstallSavedProfile(ctx.ProfileKey, doc);
    }

    /// <summary>I/O thread: OnSessionContext with a document just saved for <paramref name="profileKey"/> (a capture, or the
    /// learned pit values of PRD v3.1 §9), unless the session moved to another profile meanwhile.</summary>
    internal void InstallSavedProfile(string profileKey, ProfileDocument doc)
    {
        while (true)
        {
            var cur = Volatile.Read(ref _ctx);
            if (cur is null || cur.ProfileKey != profileKey) return;
            if (ReferenceEquals(Interlocked.CompareExchange(ref _ctx, new SessionContext(cur.Info, doc, profileLoaded: true), cur), cur)) return;
        }
    }

    private sealed class GlanceBox(GlanceConfig value)
    {
        public readonly GlanceConfig Value = value;
    }

    private static double Positive(double x, double fallback) => x > 0 ? x : fallback;

    private static double FirstKnown(double a, double b, double c) => !double.IsNaN(a) ? a : !double.IsNaN(b) ? b : c;

    /// <summary>Immutable snapshot of what the tick needs from the session info and the profile.</summary>
    private sealed class SessionContext
    {
        public SessionContext(SessionInfo info, ProfileDocument? profile, bool profileLoaded)
        {
            Info = info;
            Profile = profile;
            ProfileLoaded = profileLoaded;
            Baseline = profile?.Baseline;
            BaselineProfile = Baseline?.FuelProfile ?? [];
            Conditions = Baseline?.Conditions is { } c ? [.. c] : [];
            Sessions = [.. info.Sessions];
            ProfileKey = info.ProfileKey;
            TrackLengthM = info.TrackLengthKm * 1000;
            CarShort = string.IsNullOrEmpty(info.CarScreenNameShort) ? info.CarScreenName : info.CarScreenNameShort;
            TrackShort = string.IsNullOrEmpty(info.TrackDisplayShortName)
                ? info.TrackDisplayName
                : string.IsNullOrEmpty(info.TrackConfigName) ? info.TrackDisplayShortName : info.TrackDisplayShortName + " " + info.TrackConfigName;
        }

        public SessionInfo Info { get; }
        /// <summary>The document the baseline came from; reused while the profile key does not change (I-4).</summary>
        public ProfileDocument? Profile { get; }
        /// <summary>False when the profile could not be read: the next session-info change retries the load.</summary>
        public bool ProfileLoaded { get; }
        public Baseline? Baseline { get; }
        public float[] BaselineProfile { get; }
        public BopSignature[] Conditions { get; }
        public SessionDef[] Sessions { get; }
        public string ProfileKey { get; }
        public double TrackLengthM { get; }
        public string CarShort { get; }
        public string TrackShort { get; }

        public SessionDef? FindSession(int num)
        {
            foreach (var s in Sessions)
                if (s.Num == num) return s;
            return null;
        }
    }
}
