using FuelPace.Core.Race;
using FuelPace.Core.Telemetry;

namespace FuelPace.Tests.Race;

/// <summary>PRD v3.1 §9: pit entry (LapDistPct where OnPitRoad turns on, first stop) and pit loss
/// ((in-lap + out-lap) − 2 × mean lap, averaged over the session's stops).</summary>
public class PitLearnerTests
{
    const double Mean = 100;

    /// <summary>Drives a learner frame by frame, keeping SessionTime and the lap counter.</summary>
    sealed class Drive
    {
        public readonly PitLearner L = new();
        public double T;
        public int Lap = 5;
        public float Pct;
        public bool Pit, Stall, OnTrack = true;
        public float Tow, Fuel = 20;
        public double? Entry, Loss, Lane, Service, Rate;
        public int Takes;

        bool _hasLast, _lastPit, _lastStall, _lastOnTrack;
        float _lastPct, _lastTow;
        public bool Teleport;

        /// <summary>One frame at the current state. A big move in Pct is driven smoothly (as a car does) unless Teleport.</summary>
        public void Step(double dt = 1)
        {
            T += dt;
            if (_hasLast && !Teleport)
            {
                float d = Pct - _lastPct;
                if (d < 0 && d > -0.5f) { } // going backwards is not driving: left as is
                else
                {
                    if (d < -0.5f) d += 1f;   // a wrap
                    int n = (int)(d / 0.05f);
                    for (int i = 1; i <= n; i++)
                        Emit(0, (_lastPct + d * i / (n + 1)) % 1f, _lastPit, _lastStall, _lastOnTrack, _lastTow);
                }
            }
            Teleport = false;
            Emit(0, Pct, Pit, Stall, OnTrack, Tow, advance: true);
        }

        void Emit(double dt, float pct, bool pit, bool stall, bool onTrack, float tow, bool advance = false)
        {
            var f = new TelemetryFrame
            {
                SessionTime = T, LapCompleted = Lap, Lap = Lap + 1, LapDistPct = pct, OnPitRoad = pit,
                PlayerCarInPitStall = stall, IsOnTrack = onTrack, PlayerCarTowTime = tow, FuelLevel = Fuel,
            };
            L.Update(in f, Mean);
            if (L.TryTake(out var got))
            {
                Takes++;
                if (got.EntryPct is { } e) Entry = e;
                if (got.LossSec is { } l) Loss = l;
                if (got.LaneLossSec is { } ln) Lane = ln;
                if (got.ServiceSec is { } sv) Service = sv;
                if (got.RefuelLps is { } r) Rate = r;
            }
            if (advance) { _hasLast = true; _lastPct = pct; _lastPit = pit; _lastStall = stall; _lastOnTrack = onTrack; _lastTow = tow; }
        }

        public void Cross(float pctAfter) { Lap++; Pct = pctAfter; Step(); }

        /// <summary>A normal lap start at T, then the whole stop: in-lap <paramref name="inLapS"/>, out-lap <paramref name="outLapS"/>.</summary>
        public void Stop(double inLapS, double outLapS, float entryPct = 0.97f)
        {
            Pit = false; Stall = false; Teleport = true; Cross(0f);   // the line: the lap starts here
            double lapStart = T;
            Pct = 0.5f; Step(0);                     // the lap the stop belongs to started here
            Pct = entryPct - 0.01f; Step(inLapS * 0.9 - 2);
            Pct = entryPct; Pit = true; Step();      // OnPitRoad turns on
            Stall = true; Pct = 0.99f; Step();
            Stall = false;
            T = lapStart + inLapS - 1;               // crossing the line on pit road ends the in-lap
            Cross(0.01f);
            Pct = 0.05f; Pit = false; Step();        // pit exit
            for (int i = 1; i <= 6; i++) { Pct = 0.05f + 0.09f * i; Step(outLapS * 0.5 / 6); }
            Pct = 0.95f; Step(0);
            T = lapStart + inLapS + outLapS - 1;     // the out-lap ends on track
            Cross(0.0f);
        }
    }

    /// <summary>A whole stop like <see cref="Drive.Stop"/>, with <paramref name="stallS"/> s stopped in the stall: first
    /// <paramref name="preS"/> s without fuel, then <paramref name="liters"/> L added over <paramref name="refuelS"/> s
    /// (one frame per second), then the rest of the stall.</summary>
    static void ServiceStop(Drive d, double inLapS, double outLapS, double stallS, double preS, double refuelS, float liters)
    {
        d.Pit = false; d.Stall = false; d.Teleport = true; d.Cross(0f);
        double lapStart = d.T;
        d.Pct = 0.5f; d.Step(0);
        d.Pct = 0.96f; d.Step(inLapS * 0.5);
        d.Pct = 0.97f; d.Pit = true; d.Step();
        d.Pct = 0.99f; d.Stall = true; d.Step();         // the stall starts here
        double stallStart = d.T;
        d.Step(preS);                                      // stopped, no fuel yet
        int n = (int)refuelS;
        for (int i = 0; i < n; i++) { d.Fuel += liters / n; d.Step(1); }
        d.T = stallStart + stallS - 1; d.Step(0);
        d.Stall = false; d.Step(1);                        // leaves the stall at stallStart + stallS
        d.T = lapStart + inLapS - 1;
        d.Cross(0.01f);
        d.Pct = 0.05f; d.Pit = false; d.Step();
        for (int i = 1; i <= 6; i++) { d.Pct = 0.05f + 0.09f * i; d.Step(outLapS * 0.5 / 6); }
        d.Pct = 0.95f; d.Step(0);
        d.T = lapStart + inLapS + outLapS - 1;
        d.Cross(0.0f);
    }

    [Fact] // the 38 s loss splits into the lane (loss − stall) and the service (stall − refuel); the rate is L / s fuelling
    public void A_stop_splits_into_lane_service_and_refuel_rate()
    {
        var d = new Drive();
        d.Step();
        ServiceStop(d, inLapS: 130, outLapS: 108, stallS: 25, preS: 3, refuelS: 20, liters: 50);
        Assert.Equal(38, d.Loss!.Value, 6);
        Assert.Equal(38 - 25, d.Lane!.Value, 6);
        Assert.Equal(25 - 20, d.Service!.Value, 6);
        Assert.Equal(50.0 / 20, d.Rate!.Value, 6);
    }

    [Fact] // a second stop averages lane and service per stop and the rate over all the fuel added
    public void Lane_service_and_rate_are_the_sessions_means()
    {
        var d = new Drive();
        d.Step();
        ServiceStop(d, 130, 108, stallS: 25, preS: 3, refuelS: 20, liters: 50);   // lane 13, service 5
        ServiceStop(d, 125, 105, stallS: 15, preS: 2, refuelS: 10, liters: 30);   // loss 30: lane 15, service 5
        Assert.Equal(14, d.Lane!.Value, 6);
        Assert.Equal(5, d.Service!.Value, 6);
        Assert.Equal(80.0 / 30, d.Rate!.Value, 6);
    }

    [Fact] // a stop without fuel (tyres only) learns the lane and the service, not the rate
    public void A_stop_without_fuel_learns_no_rate()
    {
        var d = new Drive();
        d.Step();
        ServiceStop(d, 130, 108, stallS: 25, preS: 3, refuelS: 0, liters: 0);
        Assert.Equal(13, d.Lane!.Value, 6);
        Assert.Equal(25, d.Service!.Value, 6);
        Assert.Null(d.Rate);
    }

    [Fact] // the rate is the car's: a refuel learns it even when the stop gives no loss (tow in the in-lap)
    public void The_refuel_rate_is_learned_even_from_a_stop_with_no_loss()
    {
        var d = new Drive();
        d.Step();
        d.Cross(0f);
        d.Pct = 0.3f; d.Step(0);
        d.Tow = 20; d.Step(); d.Tow = 0; d.Step();
        d.Pct = 0.5f; d.Step(0); d.Pct = 0.97f; d.Pit = true; d.Step();
        d.Stall = true; d.Step();
        for (int i = 0; i < 10; i++) { d.Fuel += 3; d.Step(1); }
        d.Stall = false; d.Step();
        d.T += 100; d.Cross(0.01f); d.Pit = false; d.Step(); d.T += 100; d.Cross(0f);
        Assert.Null(d.Loss);
        Assert.Null(d.Lane);
        Assert.Equal(3, d.Rate!.Value, 6);
    }

    [Fact] // a driver swap in the stall: the tank seen by the new driver is not a refuel
    public void Fuel_seen_while_out_of_the_car_is_not_a_refuel()
    {
        var d = new Drive();
        d.Step();
        d.Pct = 0.5f; d.Step(); d.Pct = 0.97f; d.Pit = true; d.Step();
        d.Stall = true; d.Step();
        d.OnTrack = false; d.Fuel = 0; d.Step();
        d.OnTrack = true; d.Fuel = 110; d.Step();
        for (int i = 0; i < 5; i++) d.Step(1);
        d.Stall = false; d.Step();
        Assert.Null(d.Rate);
    }

    [Fact]
    public void Learns_pit_entry_pct_on_the_first_stop()
    {
        var d = new Drive();
        d.Step();
        d.Stop(inLapS: 130, outLapS: 108, entryPct: 0.97f);
        Assert.Equal(0.97, d.Entry!.Value, 5);
        // a later stop does not move it (once per session)
        d.Entry = null;
        d.Stop(inLapS: 130, outLapS: 108, entryPct: 0.95f);
        Assert.Null(d.Entry);
    }

    [Fact]
    public void Entry_is_reported_when_pit_road_turns_on_not_at_the_end_of_the_stop()
    {
        var d = new Drive();
        d.Step();
        d.Pct = 0.5f; d.Step();
        d.Pct = 0.96f; d.Pit = true; d.Step();
        Assert.Equal(0.96, d.Entry!.Value, 5);
        Assert.Null(d.Loss);
    }

    [Fact]
    public void Pit_loss_is_in_plus_out_minus_two_means()
    {
        var d = new Drive();
        d.Step();
        d.Stop(inLapS: 130, outLapS: 108);
        Assert.Equal(130 + 108 - 2 * Mean, d.Loss!.Value, 6); // 38
    }

    [Fact]
    public void Pit_loss_is_the_mean_of_the_sessions_stops()
    {
        var d = new Drive();
        d.Step();
        d.Stop(130, 108);                 // 38
        Assert.Equal(38, d.Loss!.Value, 6);
        d.Stop(125, 105);                 // 30
        Assert.Equal(34, d.Loss!.Value, 6);
    }

    [Fact]
    public void Unknown_lap_mean_still_learns_the_entry_but_no_loss()
    {
        var l = new PitLearner();
        double? e = null, loss = null;
        var f = new TelemetryFrame { SessionTime = 1, LapCompleted = 5, LapDistPct = 0.5f, IsOnTrack = true };
        l.Update(in f, double.NaN);
        for (int i = 1; i <= 5; i++) { f.LapDistPct = 0.5f + 0.086f * i; f.SessionTime = 1 + 0.1 * i; l.Update(in f, double.NaN); } // to 0.93
        f.SessionTime = 2; f.LapDistPct = 0.97f; f.OnPitRoad = true; f.PlayerCarInPitStall = true;
        l.Update(in f, double.NaN);
        Assert.True(l.TryTake(out var got));
        e = got.EntryPct; loss = got.LossSec;
        Assert.Equal(0.97, e!.Value, 5);
        Assert.Null(loss);
        f.SessionTime = 100; f.LapCompleted = 6; f.LapDistPct = 0.01f; l.Update(in f, double.NaN);
        f.SessionTime = 200; f.LapCompleted = 7; f.OnPitRoad = false; l.Update(in f, double.NaN);
        Assert.False(l.TryTake(out _));
    }

    [Fact]
    public void Stop_with_reset_or_tow_is_ignored()
    {
        // tow: the car is put on pit road by iRacing
        var d = new Drive();
        d.Step();
        d.Pct = 0.4f; d.Tow = 30; d.Step();
        d.Teleport = true; d.Pct = 0.02f; d.Pit = true; d.Stall = true; d.Step();
        d.Pit = false; d.Tow = 0; d.Stall = false; d.Cross(0.1f); d.Cross(0.1f);
        Assert.Equal(0, d.Takes);

        // reset to the pits: the position jumps and OnPitRoad turns on
        d = new Drive();
        d.Pct = 0.40f; d.Step(); d.Pct = 0.41f; d.Step();
        d.Teleport = true; d.Pct = 0.97f; d.Pit = true; d.Stall = true; d.Step();
        d.Pit = false; d.Stall = false; d.Cross(0.1f); d.Cross(0.1f);
        Assert.Equal(0, d.Takes);

        // a tow or a reset in the middle of a real stop drops its loss (the entry stays learned)
        d = new Drive();
        d.Step();
        d.Pct = 0.5f; d.Step(); d.Pct = 0.97f; d.Pit = true; d.Stall = true; d.Step();
        Assert.Equal(1, d.Takes);
        d.Tow = 20; d.Step();
        d.Tow = 0; d.Stall = false; d.Cross(0.01f); d.Pit = false; d.Step(); d.Cross(0f);
        Assert.Null(d.Loss);
    }

    [Fact]
    public void Leaving_the_car_during_the_stop_drops_its_loss()
    {
        var d = new Drive();
        d.Step();
        d.Pct = 0.5f; d.Step(); d.Pct = 0.97f; d.Pit = true; d.Stall = true; d.Step();
        d.OnTrack = false; d.Step(); d.OnTrack = true;
        d.Stall = false; d.Cross(0.01f); d.Pit = false; d.Step(); d.Cross(0f);
        Assert.Null(d.Loss);
    }

    [Fact]
    public void A_drive_through_gives_an_entry_but_no_loss()
    {
        var d = new Drive();
        d.Step();
        d.Pct = 0.5f; d.Step(); d.Pct = 0.97f; d.Pit = true; d.Step();
        d.Cross(0.01f); d.Pit = false; d.Step(); d.Cross(0f);
        Assert.Equal(0.97, d.Entry!.Value, 5);
        Assert.Null(d.Loss);
    }

    [Fact]
    public void Starting_the_session_on_pit_road_is_not_an_entry()
    {
        var d = new Drive { Pit = true, Pct = 0.01f };
        d.Step(); d.Step();
        d.Pit = false; d.Pct = 0.05f; d.Step();
        Assert.Equal(0, d.Takes);
    }

    [Fact] // feedback 2026-12-19: Monza's stall (3.9 %) was saved as the pit entry
    public void Getting_in_the_car_in_the_stall_is_not_an_entry()
    {
        // out of the car LapDistPct reads 0; OnPitRoad turns on a frame after IsOnTrack, at the stall: a step below the
        // teleport limit
        var d = new Drive { OnTrack = false, Pct = 0f };
        d.Step();
        d.OnTrack = true; d.Step();
        d.Teleport = true; d.Pct = 0.0389f; d.Pit = true; d.Stall = true; d.Step();
        Assert.Equal(0, d.Takes);
        // the same when the position arrives before the pit road flag
        d = new Drive { OnTrack = false, Pct = 0f };
        d.Step();
        d.OnTrack = true; d.Step();
        d.Teleport = true; d.Pct = 0.0389f; d.Step();
        d.Pit = true; d.Stall = true; d.Step();
        Assert.Equal(0, d.Takes);
        // the real stop of that session still teaches it
        d.Stall = false; d.Pit = false; d.Pct = 0.06f; d.Step();
        d.Pct = 0.96f; d.Step(); d.Pct = 0.98f; d.Pit = true; d.Step();
        Assert.Equal(0.98, d.Entry!.Value, 5);
    }

    [Fact]
    public void Reset_forgets_the_session()
    {
        var d = new Drive();
        d.Step();
        d.Stop(130, 108);
        d.L.Reset();
        d.Entry = d.Loss = null;
        d.Step();
        d.Stop(120, 100, entryPct: 0.95f);
        Assert.Equal(0.95, d.Entry!.Value, 5);
        Assert.Equal(20, d.Loss!.Value, 6); // not averaged with the old stop
    }

    [Fact]
    public void Stall_after_the_line_still_learns_the_loss()
    {
        var d = new Drive();
        d.Step();
        d.Cross(0f); double lapStart = d.T;
        d.Pct = 0.5f; d.Step(0); d.Pct = 0.97f; d.Pit = true; d.Step(); // pit road on
        d.T = lapStart + 129; d.Cross(0.01f);                           // the line, on pit road, before the stall
        d.Stall = true; d.Pct = 0.03f; d.Step(); d.Stall = false;
        d.Pct = 0.05f; d.Pit = false; d.Step();
        d.T = lapStart + 130 + 108 - 1; d.Cross(0f);
        Assert.Equal(130 + 108 - 2 * Mean, d.Loss!.Value, 6);
    }

    [Fact]
    public void Tow_then_pit_before_the_line_learns_no_loss()
    {
        var d = new Drive();
        d.Step();
        d.Cross(0f);
        d.Pct = 0.3f; d.Step(0);
        d.Tow = 20; d.Step(); d.Tow = 0; d.Step();   // towed mid-lap: that lap is not a clean in-lap
        d.Pct = 0.5f; d.Step(0); d.Pct = 0.97f; d.Pit = true; d.Stall = true; d.Step();
        Assert.NotNull(d.Entry);                      // the entry itself is real
        d.Stall = false; d.T += 100; d.Cross(0.01f); d.Pit = false; d.Step(); d.T += 100; d.Cross(0f);
        Assert.Null(d.Loss);
    }
}
