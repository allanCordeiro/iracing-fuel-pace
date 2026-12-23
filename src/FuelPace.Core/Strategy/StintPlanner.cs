namespace FuelPace.Core.Strategy;

/// <summary>What the <see cref="StintPlanner"/> reads each strategy run (PRD v3.1 §4). A NaN double means "unavailable".</summary>
public struct PlannerInput
{
    /// <summary>C, res, the box-lap position, DP3's MÉD, the feasible limit, U (usable full tank), the learned pit entry
    /// (NaN = the line, §9) and the reference L/lap of the colour.</summary>
    public double SessionTime, FuelL, ReserveL, LapDistPct, PlanMeanL, FeasibleMinL, UsableTankL, PitEntryPct, RefL;

    /// <summary>LapAtual.</summary>
    public int Lap;

    /// <summary>DP2: the raw state with L_rest to the flag (engine call 1) and the displayed state of engine call 2.</summary>
    public SignalState FlagRawState, ShownState;

    /// <summary>Enabled: CFG-V31-01 automatic and no manual stint mode. RefuelledThisStop: the fuel rose more than 0.05 L
    /// on pit road (or the driver came back to the car), kept set until the first line crossing outside INATIVO.
    /// CrossedLine: this run saw the start/finish line. RaceStart: the green flag of a race (PRD §4.3 "na largada"); it
    /// cannot move X today: before the green the engine is INATIVO, so the planner is still in race mode and only enters
    /// stops mode, choosing X, one lap later (V31-5). Kept for the contract and for a future mode kept across the start.</summary>
    public bool Enabled, Inactive, OnPitRoad, RefuelledThisStop, CrossedLine, RaceStart;

    /// <summary>Lr to the flag (engine call 1; on pit road DP4's last one). Lr_stint never exceeds it (the user's decision,
    /// fix round 1: in the last stint "box em" ≤ "faltam"). NaN or ≤ 0 = unknown: no cap.</summary>
    public double LapsToFlag;
}

/// <summary>
/// PRD v3.1 §4.1 and §4.3: chooses race or stops mode (one-lap hysteresis), the box lap X and the Lr_stint the engine gets
/// in stops mode. Strategy thread, zero allocation.
/// <para>
/// X is chosen automatically on entering stops mode, at the first line crossing after a pit exit with a refuel (or after the
/// driver was out of the car, which the pipeline reports the same way) and at the race start. On the out-lap before that
/// crossing it follows the automatic value (the pipeline keeps <see cref="PlannerInput.RefuelledThisStop"/> set until the
/// crossing), so the X of the stint before never survives the stop. Feedback 2026-12-22 (D2): an automatic X is chosen
/// again at every line crossing outside INATIVO, so it follows the fuel actually burnt; a manual X (±1) stays until auto or
/// a refuelled stop. Mid-lap it only moves by ±1 / auto (§7.2), by V31-7's drop when the shown state goes NOT FEASIBLE, or
/// when it went by without a stop (it cannot stay behind the car). While INATIVO (pit road, out of the car) X does not
/// move and the commands are dropped.
/// </para>
/// <para><see cref="Update"/>'s <see cref="PlannerInput.ShownState"/> must be the displayed state with the X of the previous
/// run (the pipeline probes engine call 2 before the planner), so the drop happens on the run that would show PIT.</para>
/// </summary>
public sealed class StintPlanner
{
    /// <summary>DP7: how long the MÁX pill stays, in session seconds.</summary>
    public const double MaxPillS = 2;

    /// <summary>D3: the goal of one stop less drops at the crossing a lap after it went out of reach; a crossing is seen
    /// up to this much past the line, so the next one may be a hair less than a lap later.</summary>
    private const double GoalLineSlackLaps = 0.1;

    /// <summary>The last <see cref="Update"/> changed the plan for a reason the driver should see at once: the mode, a
    /// ±1 or auto, the line fixing X after a refuelled stop, a line moving an automatic X (D2), X gone by, or V31-7's drop. The provisional out-lap value is
    /// not one (the pipeline then keeps the shown state's hysteresis, the anti-flicker rule).</summary>
    public bool NewPlan { get; private set; }

    private PlanMode _mode;
    private int _x = -1;
    private bool _manual, _boxDown;
    /// <summary>The driver moved X by ±1 on the out-lap of a refuelled stop: neither the provisional value nor the line
    /// that ends the out-lap takes it back (only auto does).</summary>
    private bool _outLapManual;
    private double _maxUntil = double.NegativeInfinity;
    /// <summary>The lap position (Lap + LapDistPct) where the flag state first asked for the other mode.</summary>
    private bool _hasPending;
    private double _pendingSince;
    private int _cmdDelta;
    private bool _cmdAuto;
    /// <summary>D3: the goal is P − 1 (<see cref="_minusOneFuel"/> is its c); the goal in stops (-1 = unknown); the lap
    /// position where ALVO_{P−1} first fell below the limit (the goal drops one full lap later).</summary>
    private bool _minusOne, _goalDropPending;
    private int _goal = -1;
    private double _minusOneFuel = double.NaN, _goalDropSince;

    /// <summary>New session or connection: race mode, no X, no pending command.</summary>
    public void Reset()
    {
        ToRace();
        _hasPending = false;
        _cmdDelta = 0;
        _cmdAuto = false;
    }

    /// <summary>+1 / −1 lap on X (§7.2), applied on the next <see cref="Update"/> (and dropped there when it cannot apply).</summary>
    public void Adjust(int delta) => _cmdDelta += delta;

    /// <summary>X back to the automatic value on the next <see cref="Update"/>; drops the ±1 asked before it.</summary>
    public void BackToAuto()
    {
        _cmdAuto = true;
        _cmdDelta = 0;
    }

    /// <summary>Writes the mode, X, Lr_stint, the "+1 v" saving and the MÁX / BOX ↓ pills; <see cref="StopsState.Outlook"/>,
    /// <see cref="StopsState.OnPitRoad"/>, <see cref="StopsState.Caution"/> and the outlook pills
    /// (<see cref="OutlookPills"/>) are the pipeline's, filled after this call.</summary>
    public void Update(in PlannerInput p, ref StopsState s)
    {
        s = StopsState.None;
        s.PlanMeanL = p.PlanMeanL;
        // The commands are taken by this run whatever happens, so one that cannot apply now never fires later.
        int delta = _cmdDelta;
        bool auto = _cmdAuto;
        _cmdDelta = 0;
        _cmdAuto = false;

        var modeBefore = _mode;
        NewPlan = false;
        // Off, no usable tank (Review Focus 4) or nothing to plan with: the v3 behaviour.
        if (!p.Enabled || !(p.UsableTankL > 0) || !(p.PlanMeanL > 0) || double.IsNaN(p.FuelL))
        {
            ToRace();
            _hasPending = false;
            NewPlan = modeBefore != PlanMode.Race;
            return;
        }

        bool entered = UpdateMode(in p);
        NewPlan = _mode != modeBefore;
        if (_mode == PlanMode.Race) return;

        if (p.CrossedLine) _boxDown = false; // DP7: BOX ↓ lasts until the next line crossing
        if (!p.RefuelledThisStop) _outLapManual = false; // the stop's out-lap is over
        // D3: the goal is decided where an automatic X can be chosen: on entering, at the crossings and with the commands.
        bool goalDropped = (entered || (!p.Inactive && (p.CrossedLine || p.RefuelledThisStop || p.RaceStart || auto
            || LapsToBox(in p, _x) <= 0))) && UpdateGoal(in p);
        bool moved = entered;
        if (entered) SetAuto(in p);
        if (!p.Inactive)
        {
            // The crossing after a refuelled stop fixes X; on the out-lap before it X is the provisional automatic value,
            // which is no new plan (the shown state keeps its hysteresis). A ±1 on the out-lap is the driver's X: kept.
            if (p.RefuelledThisStop && !_outLapManual)
            {
                SetAuto(in p);
                moved = true;
                NewPlan |= p.CrossedLine;
            }
            else if (p.RaceStart || LapsToBox(in p, _x) <= 0)
            {
                SetAuto(in p);
                moved = NewPlan = true;
            }
            else if (p.CrossedLine && !_manual)
            {
                // Feedback 2026-12-22 (D2): an automatic X follows the fuel at every crossing; a new plan only if it moved.
                int before = _x;
                SetAuto(in p);
                if (_x != before || goalDropped) moved = NewPlan = true;
                // D3: the goal of one stop less fell: X is back on MÉD, BOX ↓ until the next crossing
                if (goalDropped) _boxDown = true;
            }
            if (auto)
            {
                SetAuto(in p);
                _outLapManual = false;
                moved = NewPlan = true;
            }
            if (ApplyDelta(in p, delta))
            {
                moved = NewPlan = true;
                if (p.RefuelledThisStop) _outLapManual = true;
            }
            // V31-7: the shown state (with this X) went NOT FEASIBLE: X falls to the largest feasible lap.
            if (!moved && p.ShownState == SignalState.NotFeasible && Drop(in p)) NewPlan = true;
        }

        s.Mode = PlanMode.Stops;
        s.BoxLap = _x;
        s.BoxLapManual = _manual;
        s.GoalStops = _goal;
        s.GoalIsMinusOne = _minusOne;
        s.PlanFuelL = PlanFuel(in p);
        double lr = Math.Max(0, LapsToBox(in p, _x));
        s.BoxLapsRemaining = Capped(in p, lr);
        s.PlusOneSaveL = PlusOneSave(in p, lr);
        if (_boxDown) s.Pills |= StopsPills.BoxDown;
        if (p.SessionTime < _maxUntil && p.SessionTime >= _maxUntil - MaxPillS) s.Pills |= StopsPills.Max;
    }

    /// <summary>§5: the pills that need the race outlook, in stops mode only: JANELA with the window open, PIT? AMARELA
    /// under caution with the window open, +1 PARADA when X falls before the window opens.</summary>
    public static StopsPills OutlookPills(in StopsState s, bool caution)
    {
        ref readonly var o = ref s.Outlook;
        if (s.Mode != PlanMode.Stops || !o.Available || o.Stops <= 0) return StopsPills.None;
        var pills = StopsPills.None;
        if (o.WindowOpen)
        {
            pills |= StopsPills.Window;
            if (caution) pills |= StopsPills.PitCaution;
        }
        else if (o.WindowOpensIn > 0 && s.BoxLapsRemaining < o.WindowOpensIn)
            pills |= StopsPills.ExtraStop;
        return pills;
    }

    /// <summary>§4.1: one full lap of the flag state asking for the other mode switches it; a state that is no colour
    /// (INATIVO, no baseline, no target) restarts the count. True when stops mode was just entered.</summary>
    private bool UpdateMode(in PlannerInput p)
    {
        bool notFeasible = p.FlagRawState == SignalState.NotFeasible;
        bool feasible = p.FlagRawState is SignalState.Blue or SignalState.Red;
        if ((!notFeasible && !feasible) || notFeasible == (_mode == PlanMode.Stops))
        {
            _hasPending = false;
            return false;
        }

        double pos = p.Lap + p.LapDistPct;
        if (!_hasPending || pos < _pendingSince)
        {
            _hasPending = true;
            _pendingSince = pos;
            return false;
        }
        if (pos - _pendingSince < 1 - StopsMath.Epsilon) return false;

        _hasPending = false;
        if (notFeasible)
        {
            _mode = PlanMode.Stops;
            return true;
        }
        ToRace();
        return false;
    }

    private void ToRace()
    {
        _mode = PlanMode.Race;
        _x = -1;
        _manual = _boxDown = _outLapManual = false;
        _maxUntil = double.NegativeInfinity;
        _minusOne = _goalDropPending = false;
        _goal = -1;
        _minusOneFuel = double.NaN;
    }

    /// <summary>D3: the goal P − 1 when ALVO_{P−1} = (usable + (P − 1) × U) / Lr is within the feasible limit (P ≥ 2, Lr
    /// known), else P. Once taken it holds for one full lap below the limit (the lap position rule of
    /// <see cref="UpdateMode"/>, checked at the decision points), with c at the limit meanwhile. True when it dropped.</summary>
    private bool UpdateGoal(in PlannerInput p)
    {
        double usable = p.FuelL - p.ReserveL, lr = p.LapsToFlag;
        int stops = lr > 0 ? StopsFor(usable, lr, p.PlanMeanL, p.UsableTankL) : -1;
        if (stops < 2)
        {
            _minusOne = _goalDropPending = false;
            _goal = stops;
            return false;
        }

        double c1 = (usable + (stops - 1) * p.UsableTankL) / lr;
        if (StopsMath.Round2(c1) >= StopsMath.Round2(p.FeasibleMinL) && BoxLapReaches(in p, c1, stops - 1))
        {
            _minusOne = true;
            _goalDropPending = false;
            _goal = stops - 1;
            _minusOneFuel = c1;
            return false;
        }
        if (!_minusOne)
        {
            _goal = stops;
            return false;
        }

        double pos = p.Lap + p.LapDistPct;
        if (!_goalDropPending || pos < _goalDropSince)
        {
            _goalDropPending = true;
            _goalDropSince = pos;
        }
        // decided at the crossings, which are seen a little after the line and not by the same amount every lap
        if (pos - _goalDropSince < 1 - GoalLineSlackLaps)
        {
            _goal = stops - 1;
            _minusOneFuel = double.IsNaN(p.FeasibleMinL) ? c1 : Math.Max(c1, p.FeasibleMinL);
            return false;
        }
        _minusOne = _goalDropPending = false;
        _goal = stops;
        return true;
    }

    /// <summary>D3: the goal needs a whole box lap with both sides within the limit: the window lap for P − 1 stops (the
    /// lap after the last one c covers) with this stint's target feasible, or the last lap c covers with the
    /// <paramref name="after"/> full tanks over the laps after it feasible (the Daytona replay, 2026-12-22: ALVO_{P−1} alone
    /// kept a goal no box lap could reach).</summary>
    private static bool BoxLapReaches(in PlannerInput p, double c, int after)
    {
        double left = (p.FuelL - p.ReserveL) / c - (PitEntry(in p) - p.LapDistPct);
        int down = Math.Max(MinBoxLap(in p), p.Lap + StopsMath.Floor(left)), up = p.Lap + StopsMath.Ceil(left);
        if (up > down && !PastTheFlag(in p, LapsToBox(in p, up)) && Feasible(in p, up)) return true;
        double rest = p.LapsToFlag - LapsToBox(in p, down);
        return rest <= 0 || StopsMath.Round2(after * p.UsableTankL / rest) >= StopsMath.Round2(p.FeasibleMinL);
    }

    /// <summary>D3: c, the L/lap X is chosen with.</summary>
    private double PlanFuel(in PlannerInput p) => _minusOne ? _minusOneFuel : p.PlanMeanL;

    /// <summary>§4.3: the largest X the tank covers at the plan's c (D3), X = LapAtual + floor(dá − (pit entry − LapDistPct)).
    /// With the goal P − 1 the box goes to the lap after (ceil), the window opening for P − 1 stops, when that lap is
    /// feasible, before the flag and asks less of the worse of the two stints (final review 3): boxing a fraction of a
    /// lap early can leave fuel the full tank cannot keep, and the goal would be lost (the Daytona replay, 2026-12-22),
    /// but the window lap must not put all the saving on this stint when the floor lap keeps both within the limit.</summary>
    private void SetAuto(in PlannerInput p)
    {
        double da = (p.FuelL - p.ReserveL) / PlanFuel(in p), left = da - (PitEntry(in p) - p.LapDistPct);
        int x = Math.Max(MinBoxLap(in p), p.Lap + StopsMath.Floor(left));
        if (_minusOne)
        {
            int up = p.Lap + StopsMath.Ceil(left);
            if (up > x && !PastTheFlag(in p, LapsToBox(in p, up)) && Feasible(in p, up)
                && StopsMath.Round2(WorseStint(in p, up, _goal)) > StopsMath.Round2(WorseStint(in p, x, _goal))) x = up;
        }
        _x = x;
        _manual = false;
    }

    /// <summary>Final review 3: the lower of the two targets a box on lap <paramref name="x"/> asks for: this stint's
    /// (C − res) / Lr_stint and the next stints' <paramref name="after"/> × U over the laps left after the box.</summary>
    private static double WorseStint(in PlannerInput p, int x, int after)
    {
        double toBox = LapsToBox(in p, x), rest = p.LapsToFlag - toBox;
        double stint = (p.FuelL - p.ReserveL) / Capped(in p, toBox);
        return rest <= 0 ? stint : Math.Min(stint, after * p.UsableTankL / rest);
    }

    /// <summary>±1 one lap at a time: +1 only while the new target is still ≥ the feasible limit and the new box lap comes
    /// before the flag (else MÁX for 2 s); −1 never behind the car. True when X moved.</summary>
    private bool ApplyDelta(in PlannerInput p, int delta)
    {
        bool moved = false;
        for (; delta > 0; delta--)
        {
            if (PastTheFlag(in p, LapsToBox(in p, _x + 1)) || !Feasible(in p, _x + 1))
            {
                _maxUntil = p.SessionTime + MaxPillS;
                break;
            }
            _x++;
            moved = _manual = true;
        }
        int min = MinBoxLap(in p);
        for (; delta < 0 && _x > min; delta++)
        {
            _x--;
            moved = _manual = true;
        }
        return moved;
    }

    /// <summary>V31-7: the largest feasible X below the current one (the next pit entry when none is), with BOX ↓. Nothing
    /// when the current X is feasible (with the cap at the flag). True when X fell.</summary>
    private bool Drop(in PlannerInput p)
    {
        int min = MinBoxLap(in p);
        if (_x <= min || Feasible(in p, _x)) return false;
        int x = _x - 1;
        while (x > min && !Feasible(in p, x)) x--;
        _x = x;
        _manual = false;
        _boxDown = true;
        return true;
    }

    /// <summary>The engine's comparison (§7.4), on the values rounded to 0.01: (C − res) / Lr_stint ≥ lim, with Lr_stint
    /// capped at the flag.</summary>
    private static bool Feasible(in PlannerInput p, int x) =>
        StopsMath.Round2((p.FuelL - p.ReserveL) / Capped(in p, LapsToBox(in p, x))) >= StopsMath.Round2(p.FeasibleMinL);

    /// <summary>The user's decision (fix round 1): in the last stint Lr_stint never exceeds the laps to the flag.</summary>
    private static double Capped(in PlannerInput p, double lr) => p.LapsToFlag > 0 && lr > p.LapsToFlag ? p.LapsToFlag : lr;

    private static bool PastTheFlag(in PlannerInput p, double lr) => p.LapsToFlag > 0 && lr > p.LapsToFlag + StopsMath.Epsilon;

    /// <summary>§5 "+1 v −{d}": d = ref − (C − res) / (Lr_stint + 1), only while that target is feasible and that lap comes
    /// before the flag; never below 0 (the current pace already stretches the stint).</summary>
    private static double PlusOneSave(in PlannerInput p, double lr)
    {
        if (PastTheFlag(in p, lr + 1)) return double.NaN;
        double next = (p.FuelL - p.ReserveL) / (lr + 1);
        if (double.IsNaN(p.RefL) || !(StopsMath.Round2(next) >= StopsMath.Round2(p.FeasibleMinL))) return double.NaN;
        return Math.Max(0, p.RefL - next);
    }

    /// <summary>PRD v3.1 §6.1: P, the fewest stops to the flag: ceil(max(0, Lr × MÉD − usable) / U).</summary>
    public static int StopsFor(double usable, double lapsToFlag, double meanL, double usableTank) =>
        StopsMath.Ceil(Math.Max(0, lapsToFlag * meanL - usable) / usableTank);

    /// <summary>§4.3: Lr_stint = (X − LapAtual) + (pit entry − LapDistPct); the pit entry is the line until it is learned
    /// (<paramref name="pitEntryPct"/> NaN or outside (0, 1]). Negative once X went by.</summary>
    public static double LapsToBox(int boxLap, int lap, double lapDistPct, double pitEntryPct) =>
        (boxLap - lap) + (PitEntry(pitEntryPct) - lapDistPct);

    private static double LapsToBox(in PlannerInput p, int x) => LapsToBox(x, p.Lap, p.LapDistPct, p.PitEntryPct);

    /// <summary>The first X still ahead of the car: this lap before its pit entry, else the next one.</summary>
    private static int MinBoxLap(in PlannerInput p) => p.LapDistPct < PitEntry(in p) ? p.Lap : p.Lap + 1;

    private static double PitEntry(in PlannerInput p) => PitEntry(p.PitEntryPct);

    private static double PitEntry(double pitEntryPct) => pitEntryPct is > 0 and <= 1 ? pitEntryPct : 1;
}
