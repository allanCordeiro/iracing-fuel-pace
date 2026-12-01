using FuelPace.App.Host;
using FuelPace.App.Ipc;
using FuelPace.App.Overlay;
using FuelPace.App.Settings;
using FuelPace.App.Simulation;
using FuelPace.App.Tests.Fakes;
using FuelPace.Core.Display;
using FuelPace.Core.Storage;
using FuelPace.Core.Strategy;
using FuelPace.Core.Telemetry;

namespace FuelPace.App.Tests.Host;

/// <summary>PRD v3.1 §7 in the host (Task 3): the page on screen, the stint commands from a hotkey or a wheel button, and
/// the "aprender" of a wheel button.</summary>
public sealed class AgentHostCommandTests
{
    static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(100);
    static readonly Guid Wheel = new("6f1d2b61-d5a0-11cf-bfc7-444553540000");

    static Hotkey Parse(string s) => Hotkey.TryParse(s, out var k) ? k : throw new ArgumentException(s);

    static int Int(System.Text.Json.JsonElement e, string p) => e.GetProperty(p).GetInt32();

    static WheelBindingSettings Bind(OverlayCommand c, int button) => new() { Command = c, Device = Wheel, Button = button };

    static List<WheelBindingSettings> AllFour() =>
    [
        Bind(OverlayCommand.TogglePage, 7), Bind(OverlayCommand.StintPlus, 12),
        Bind(OverlayCommand.StintMinus, 13), Bind(OverlayCommand.StintAuto, 0),
    ];

    /// <summary>The first <paramref name="frames"/> of the synthetic race (laps 1–3: no pit stop, no caution of its own),
    /// with the car on pit road, a caution out and the driver out of the car (a teammate drives) on the given frame ranges
    /// [from, to).</summary>
    static FakeSource Segments(HostRig rig, int frames, (int From, int To)? pit = null, (int From, int To)? caution = null,
        (int From, int To)? outOfCar = null)
    {
        var list = SyntheticRace.Frames(3, false).Take(frames).ToArray();
        for (int i = 0; i < list.Length; i++)
        {
            if (pit is { } p && i >= p.From && i < p.To) list[i].OnPitRoad = true;
            if (caution is { } c && i >= c.From && i < c.To) list[i].SessionFlags |= 0x4000;
            if (outOfCar is { } o && i >= o.From && i < o.To) list[i].IsOnTrack = false;
        }
        var ibt = SyntheticIbt.Write(rig.TempFile(".ibt"), SyntheticRace.Yaml, list);
        return new FakeSource(ibt, rig.Clock, gated: true);
    }

    /// <summary>Lets the source run to frame <paramref name="n"/> and waits for a render of the state there.</summary>
    static void RunTo(HostRig rig, FakeSource src, int n, bool pit, bool caution)
    {
        src.Allow(n - src.Consumed);
        rig.Settle(src, n);
        rig.WaitUntil(() => rig.Host.LastRendered.Stops.OnPitRoad == pit && rig.Host.LastRendered.Stops.Caution == caution,
            $"a render at frame {n} (pit {pit}, caution {caution})", pump: Tick);
        rig.Ui.Drain();
    }

    /// <summary>A stored baseline, so the outlook has its MÉD from the start (without it the race page is all "—" before lap 1 and,
    /// on pit road, the host falls back to page 1).</summary>
    static void WithBaseline(HostRig rig) =>
        new ProfileStore(rig.AppData).Save(SyntheticRace.Profile(SessionInfoParser.Parse(SyntheticRace.Yaml)));

    static void WaitPage(HostRig rig, OverlayPage page, string what) =>
        rig.WaitUntil(() => rig.Host.LastRenderedPage == page, what, pump: Tick);

    [Fact] // PRD v3.1 V31-8 and DP4: page 2 on pit road is drawn normally (not dimmed, not auto-hidden); page 1 stays dimmed
    public void Page_2_follows_pit_road_and_is_drawn_normally_there()
    {
        using var rig = new HostRig(); // auto-hide on, the default
        var src = Segments(rig, 1800, pit: (600, 1200));
        WithBaseline(rig);
        rig.Sources.Then(() => src);
        rig.Start();

        RunTo(rig, src, 300, pit: false, caution: false);
        Assert.NotEqual(SignalState.Inactive, rig.Host.LastRendered.State);
        Assert.Equal(OverlayPage.Stint, rig.Host.LastRenderedPage);
        Assert.True(rig.Surface.Visible);

        RunTo(rig, src, 1000, pit: true, caution: false); // 400 frames (6.7 s) on pit road: past the auto-hide delay
        Assert.Equal(SignalState.Inactive, rig.Host.LastRendered.State); // the engine is INATIVO there
        Assert.True(rig.Host.LastRendered.Stops.Outlook.Available); // with an outlook: P2 stays, as DP4 says
        Assert.Equal(OverlayPage.Race, rig.Host.LastRenderedPage);
        Assert.True(rig.Surface.Visible);
        Assert.Equal(GlanceMode.Inactive, rig.Host.LastRenderedView.Mode); // page 1 would be the dimmed panel
        // Drawn normally: the race layout of the published state with the user's content opacity, untouched by the host.
        var opts = rig.Host.ViewOptionsInUse!;
        Assert.Equal(new AppSettings().Overlay.ContentOpacity, opts.ContentOpacity);
        var expected = new DrawList();
        RaceLayout.Build(RaceViewBuilder.Build(rig.Host.LastRendered), opts, new FixedMetricsMeasurer(), expected);
        Assert.Equal(expected.ContentHash, rig.Surface.LastHash);

        // Page 1 by hand on pit road: the inactive panel, which auto-hide hides after 3 s as in v3.
        rig.Hotkeys.Press(AgentHost.HotkeyTogglePage);
        WaitPage(rig, OverlayPage.Stint, "page 1 by hand");
        rig.WaitUntil(() => !rig.Surface.Visible, "auto-hide of the inactive page 1", pump: Tick);
        rig.Hotkeys.Press(AgentHost.HotkeyTogglePage);
        WaitPage(rig, OverlayPage.Race, "page 2 by hand");
        rig.Ui.Drain();
        Assert.True(rig.Surface.Visible);

        RunTo(rig, src, 1300, pit: false, caution: false); // out of pit road: page 1
        Assert.Equal(OverlayPage.Stint, rig.Host.LastRenderedPage);
    }

    [Fact] // final review: P2 on pit road is exempt only while the outlook has numbers; in practice it falls back to page 1
    public void Practice_pit_stall_without_an_outlook_shows_the_inactive_page_1_and_hides_it()
    {
        using var rig = new HostRig(); // auto-hide on, the default
        var list = SyntheticRace.Frames(3, false).Take(1500).ToArray();
        for (int i = 600; i < list.Length; i++) list[i].OnPitRoad = true;
        string practice = SampleYaml.WithSessions(SampleYaml.SessionBlock(0, "Practice", "unlimited", "unlimited"));
        var src = new FakeSource(SyntheticIbt.Write(rig.TempFile(".ibt"), practice, list), rig.Clock, gated: true);
        rig.Sources.Then(() => src);
        rig.Start();

        RunTo(rig, src, 1000, pit: true, caution: false);
        Assert.Equal(SignalState.Inactive, rig.Host.LastRendered.State);
        Assert.False(rig.Host.LastRendered.Stops.Outlook.Available);
        Assert.Equal(OverlayPage.Stint, rig.Host.LastRenderedPage);
        rig.WaitUntil(() => !rig.Surface.Visible, "auto-hide of the inactive page 1 in a practice stall", pump: Tick);
    }

    [Fact] // final review: the page key does nothing in edit mode (page 1 is what is placed), so the hidden state does not flip
    public void Toggle_page_is_ignored_in_edit_mode()
    {
        using var rig = new HostRig();
        var src = Segments(rig, 600);
        WithBaseline(rig);
        rig.Sources.Then(() => src);
        rig.Start();
        RunTo(rig, src, 300, pit: false, caution: false);
        Assert.NotEqual(SignalState.Inactive, rig.Host.LastRendered.State);
        Assert.Equal(OverlayPage.Stint, rig.Host.LastRenderedPage);

        rig.Hotkeys.Press(AgentHost.HotkeyToggleEdit);
        rig.Ui.Drain();
        rig.Hotkeys.Press(AgentHost.HotkeyTogglePage); // ignored
        rig.Ui.Drain();
        rig.Hotkeys.Press(AgentHost.HotkeyToggleEdit);
        rig.Ui.Drain();
        RunTo(rig, src, 500, pit: false, caution: false);
        Assert.NotEqual(SignalState.Inactive, rig.Host.LastRendered.State);
        Assert.Equal(OverlayPage.Stint, rig.Host.LastRenderedPage);
    }

    [Fact] // DP4 (fix round 1): a teammate's stop is not the driver's: no page 2, no switch, the inactive panel hides
    public void Out_of_the_car_pit_road_shows_nothing_and_does_not_switch()
    {
        using var rig = new HostRig(); // auto-hide on, the default
        var src = Segments(rig, 1500, pit: (400, 800), outOfCar: (300, 900));
        rig.Sources.Then(() => src);
        rig.Start();

        RunTo(rig, src, 200, pit: false, caution: false);
        Assert.True(rig.Host.LastRendered.Stops.InCar);
        rig.Hotkeys.Press(AgentHost.HotkeyTogglePage); // page 2 by hand while driving
        WaitPage(rig, OverlayPage.Race, "page 2 by hand");

        RunTo(rig, src, 700, pit: true, caution: false); // the teammate's car on pit road for 5 s, out of the car for 6.7 s
        Assert.False(rig.Host.LastRendered.Stops.InCar);
        Assert.Equal(OverlayPage.Stint, rig.Host.LastRenderedPage); // the inactive page 1, as in v3
        // which auto-hide hides 3 s (host clock) after the first inactive render; that render runs on the UI thread when it
        // gets to it, so the clock is pumped rather than assuming it ran before frame 400 (Windows CI)
        rig.WaitUntil(() => !rig.Surface.Visible, "auto-hide of the inactive page 1", pump: Tick);
        Assert.Equal(OverlayPage.Stint, rig.Host.LastRenderedPage);

        RunTo(rig, src, 1100, pit: false, caution: false); // back in the car
        Assert.True(rig.Host.LastRendered.Stops.InCar);
        Assert.Equal(OverlayPage.Race, rig.Host.LastRenderedPage); // the pit in/out out of the car were not triggers
        Assert.True(rig.Surface.Visible);
    }

    [Fact] // integration (v3.1): a driver swap on pit road (pit road unchanged, InCar flips) asks for a render by itself
    public void A_driver_swap_on_pit_road_renders_without_any_view_change()
    {
        using var rig = new HostRig(); // auto-hide on, the default
        // From frame 600 the car sits on pit road; from 900 it does not move (fuel, position and lap frozen: only the clock
        // runs) and from 1000 the driver is out of the car. Nothing in the views changes at 1000: only Stops.InCar does.
        var list = SyntheticRace.Frames(3, false).Take(1500).ToArray();
        for (int i = 600; i < list.Length; i++) list[i].OnPitRoad = true;
        for (int i = 900; i < list.Length; i++)
        {
            double t = list[i].SessionTime, remain = list[i].SessionTimeRemain;
            list[i] = list[899];
            list[i].SessionTime = t;
            list[i].SessionTimeRemain = remain;
            if (i >= 1000) list[i].IsOnTrack = false;
        }
        var src = new FakeSource(SyntheticIbt.Write(rig.TempFile(".ibt"), SyntheticRace.Yaml, list), rig.Clock, gated: true);
        WithBaseline(rig);
        rig.Sources.Then(() => src);
        rig.Start();

        RunTo(rig, src, 950, pit: true, caution: false);
        Assert.True(rig.Host.LastRendered.Stops.InCar);
        Assert.Equal(OverlayPage.Race, rig.Host.LastRenderedPage);
        Assert.Contains("P2", rig.Surface.LastTexts); // B's race layout with its pill, drawn normally on pit road (DP4)
        Assert.True(rig.Surface.Visible);

        src.Allow(1400 - src.Consumed);
        rig.Settle(src, 1400);
        rig.WaitUntil(() => !rig.Host.LastRendered.Stops.InCar, "a render after the driver left the car", pump: Tick);
        rig.Ui.Drain();
        Assert.Equal(OverlayPage.Stint, rig.Host.LastRenderedPage); // out of the car: the inactive page 1, as in v3
    }

    [Theory] // PRD v3.1 V31-8 / CFG-V31-02: caution and green; with both rules off nothing switches by itself
    [InlineData(true)]
    [InlineData(false)]
    public void Page_2_under_caution_and_on_pit_road_unless_turned_off(bool auto)
    {
        using var rig = new HostRig();
        var settings = new AppSettings();
        settings.Overlay.AutoHide = false;
        settings.Stops.AutoPageOnPit = auto;
        settings.Stops.AutoPageOnCaution = auto;
        rig.WriteSettings(settings);
        var src = Segments(rig, 1500, pit: (300, 600), caution: (900, 1200));
        WithBaseline(rig);
        rig.Sources.Then(() => src);
        rig.Start();

        RunTo(rig, src, 200, pit: false, caution: false);
        Assert.Equal(OverlayPage.Stint, rig.Host.LastRenderedPage);
        if (!auto)
        {
            rig.Hotkeys.Press(AgentHost.HotkeyTogglePage); // a manual page 2 holds: no rule turns it back
            WaitPage(rig, OverlayPage.Race, "page 2 by hand");
        }
        var manual = auto ? OverlayPage.Stint : OverlayPage.Race;

        RunTo(rig, src, 450, pit: true, caution: false);
        Assert.Equal(auto ? OverlayPage.Race : manual, rig.Host.LastRenderedPage);
        RunTo(rig, src, 750, pit: false, caution: false);
        Assert.Equal(auto ? OverlayPage.Stint : manual, rig.Host.LastRenderedPage);
        RunTo(rig, src, 1050, pit: false, caution: true);
        Assert.Equal(auto ? OverlayPage.Race : manual, rig.Host.LastRenderedPage);
        if (auto)
        {
            rig.Hotkeys.Press(AgentHost.HotkeyTogglePage); // page 1 by hand under caution, until the green
            WaitPage(rig, OverlayPage.Stint, "page 1 by hand");
        }
        RunTo(rig, src, 1350, pit: false, caution: false);
        Assert.Equal(auto ? OverlayPage.Stint : manual, rig.Host.LastRenderedPage);
    }

    [Fact] // PRD v3.1 V31-9: a hotkey and a wheel button bound to the same command have the same effect
    public async Task Hotkey_and_wheel_button_have_the_same_effect()
    {
        using var rig = new HostRig();
        var settings = new AppSettings { WheelButtons = AllFour() };
        settings.Overlay.AutoHide = false;
        rig.WriteSettings(settings);
        var src = rig.Race(3, gated: true);
        rig.Sources.Then(() => src);
        rig.Start();
        src.Allow(300);
        rig.Settle(src, 300);
        rig.WaitUntil(() => rig.Surface.Renders > 0, "first render", pump: Tick);
        Assert.Equal(OverlayPage.Stint, rig.Host.LastRenderedPage);
        Assert.Equal([Wheel], rig.Wheel.Bound); // the reader looks for a bound device that is missing

        rig.Hotkeys.Press(AgentHost.HotkeyTogglePage);
        WaitPage(rig, OverlayPage.Race, "page 2 by hotkey");
        rig.Wheel.Press(Wheel, 7);
        WaitPage(rig, OverlayPage.Stint, "page 1 by the wheel");
        rig.Wheel.Press(Wheel, 7);
        WaitPage(rig, OverlayPage.Race, "page 2 by the wheel");
        rig.Hotkeys.Press(AgentHost.HotkeyTogglePage);
        WaitPage(rig, OverlayPage.Stint, "page 1 by hotkey");

        // DP5: the stint commands are requests the next strategy run takes (the gated source is idle: none runs).
        var pipe = rig.Host.Pipeline;
        void Hotkey(int id) { rig.Hotkeys.Press(id); rig.Ui.Drain(); }
        void Button(int b) { rig.Wheel.Press(Wheel, b); rig.Ui.Drain(); }
        Hotkey(AgentHost.HotkeyStintPlus);
        Assert.Equal((1, false), pipe.PendingStintRequests);
        Button(12);
        Assert.Equal((2, false), pipe.PendingStintRequests);
        Hotkey(AgentHost.HotkeyStintMinus);
        Assert.Equal((1, false), pipe.PendingStintRequests);
        Button(13);
        Assert.Equal((0, false), pipe.PendingStintRequests);
        Hotkey(AgentHost.HotkeyStintAuto);
        Assert.Equal((0, true), pipe.PendingStintRequests);
        Button(12);
        Assert.Equal((1, true), pipe.PendingStintRequests);
        src.Allow(30); // the next strategy runs take them
        rig.Settle(src, 330);
        Assert.Equal((0, false), pipe.PendingStintRequests);
        Button(0);
        Assert.Equal((0, true), pipe.PendingStintRequests);
        Button(5); // not bound: nothing
        Assert.Equal((0, true), pipe.PendingStintRequests);
        Assert.Equal(OverlayPage.Stint, rig.Host.LastRenderedPage);

        // The bindings follow the settings.
        var probe = await rig.ConnectAsync();
        var snap = await probe.SendAndSync(new GetSnapshot());
        var box = new Guid("0a1b2c3d-0000-1111-2222-333344445555");
        await probe.SendAndSync(new UpdateSettings(snap.Settings with
        {
            WheelButtons = [Bind(OverlayCommand.TogglePage, 9), new() { Command = OverlayCommand.StintMinus, Device = box, Button = 2 }],
        }));
        Assert.Equal([Wheel, box], rig.Wheel.Bound);
        Button(7);
        Button(12);
        Assert.Equal((0, true), pipe.PendingStintRequests);
        Button(9);
        WaitPage(rig, OverlayPage.Race, "page 2 by the new button");
    }

    [Fact] // PERF-06 with two pages: only a change of the list on screen reaches the surface
    public async Task Redraws_only_when_the_page_on_screen_changes()
    {
        using var rig = new HostRig();
        var settings = new AppSettings();
        settings.Overlay.AutoHide = false;
        rig.WriteSettings(settings);
        new ProfileStore(rig.AppData).Save(SyntheticRace.Profile(SessionInfoParser.Parse(SyntheticRace.Yaml)));
        var src = rig.Race(3, gated: true);
        rig.Sources.Then(() => src);
        rig.Start();
        src.Allow(300);
        rig.Settle(src, 300);
        rig.WaitUntil(() => rig.Surface.LastTexts.Contains("MÉD"), "page 1 with MÉD", pump: Tick);

        rig.Hotkeys.Press(AgentHost.HotkeyTogglePage);
        WaitPage(rig, OverlayPage.Race, "page 2");
        rig.Ui.Drain();
        int renders = rig.Surface.Renders;

        // A page 1 option renders again, but page 2's list did not change: the surface is not redrawn.
        var probe = await rig.ConnectAsync();
        var snap = await probe.SendAndSync(new GetSnapshot());
        await probe.SendAndSync(new UpdateSettings(snap.Settings with
        {
            Overlay = snap.Settings.Overlay with { ShowAvgInSupport = false },
        }));
        rig.WaitUntil(() => !rig.Host.LastRenderedView.ShowAvg, "a render with the new option", pump: Tick);
        rig.Ui.Drain();
        Assert.Equal(renders, rig.Surface.Renders);

        rig.Hotkeys.Press(AgentHost.HotkeyTogglePage);
        WaitPage(rig, OverlayPage.Stint, "page 1");
        rig.Ui.Drain();
        Assert.Equal(renders + 1, rig.Surface.Renders);
        Assert.DoesNotContain("MÉD", rig.Surface.LastTexts);
    }

    [Fact] // Review Focus 5: a hotkey that does not register is reported; the other hotkeys and the wheel keep working
    public void Failed_hotkey_registration_keeps_the_others()
    {
        using var rig = new HostRig();
        var settings = new AppSettings { WheelButtons = [Bind(OverlayCommand.TogglePage, 7)] };
        settings.Overlay.AutoHide = false;
        rig.WriteSettings(settings);
        rig.Hotkeys.Taken.Add(Parse(HotkeySettings.DefaultTogglePage));
        var src = rig.Race(3, gated: true);
        rig.Sources.Then(() => src);
        rig.Start();

        var (_, text) = Assert.Single(rig.Tray.Notifications);
        Assert.Contains(HotkeySettings.DefaultTogglePage, text);
        var registered = rig.Hotkeys.Registered;
        Assert.False(registered.ContainsKey(AgentHost.HotkeyTogglePage));
        Assert.Equal(Parse(HotkeySettings.DefaultStintAuto), registered[AgentHost.HotkeyStintAuto]);
        Assert.Equal(Parse(HotkeySettings.DefaultToggleEdit), registered[AgentHost.HotkeyToggleEdit]);
        Assert.Equal(Parse(HotkeySettings.DefaultToggleVisible), registered[AgentHost.HotkeyToggleVisible]);
        var failed = Assert.Single(rig.Events("HotkeyRegistered"), e => Int(e, "ok") == 0);
        Assert.Equal(AgentHost.HotkeyTogglePage, Int(failed, "id"));

        rig.Hotkeys.Press(AgentHost.HotkeyStintAuto);
        rig.Ui.Drain();
        Assert.Equal((0, true), rig.Host.Pipeline.PendingStintRequests);

        src.Allow(300);
        rig.Settle(src, 300);
        rig.Wheel.Press(Wheel, 7);
        WaitPage(rig, OverlayPage.Race, "page 2 by the wheel");
    }

    [Fact] // DP6: "aprender" answers with the next button pressed, or a timeout after 10 s
    public async Task Learn_button_answers_with_the_next_press_or_times_out_after_10_s()
    {
        using var rig = new HostRig(replay: false);
        rig.WriteSettings(new AppSettings { WheelButtons = AllFour() });
        rig.Start();
        var probe = await rig.ConnectAsync();

        await probe.SendAndSync(new LearnButton(OverlayCommand.StintPlus));
        rig.Wheel.Press(Wheel, 12); // bound to +1, but this press is the one being learned
        Assert.Equal(new ButtonLearned(OverlayCommand.StintPlus, Wheel, 12), await probe.WaitFor<ButtonLearned>());
        rig.Ui.Drain();
        Assert.Equal((0, false), rig.Host.Pipeline.PendingStintRequests);
        rig.Wheel.Press(Wheel, 12); // learned: the next press is a command again
        rig.Ui.Drain();
        Assert.Equal((1, false), rig.Host.Pipeline.PendingStintRequests);

        await probe.SendAndSync(new LearnButton(OverlayCommand.TogglePage));
        rig.Clock.Advance(TimeSpan.FromSeconds(9.9));
        await probe.SendAndSync(new GetSnapshot());
        Assert.Empty(probe.All<ButtonLearnTimeout>());
        rig.Clock.Advance(TimeSpan.FromMilliseconds(200));
        Assert.Equal(new ButtonLearnTimeout(OverlayCommand.TogglePage), await probe.WaitFor<ButtonLearnTimeout>());

        rig.Wheel.Press(Wheel, 3); // after the timeout nothing is learned
        await probe.SendAndSync(new GetSnapshot());
        Assert.Single(probe.All<ButtonLearned>());

        // A second request replaces the first silently: one answer only, for the second.
        await probe.SendAndSync(new LearnButton(OverlayCommand.StintMinus));
        rig.Clock.Advance(TimeSpan.FromSeconds(5));
        await probe.SendAndSync(new LearnButton(OverlayCommand.StintAuto));
        rig.Clock.Advance(TimeSpan.FromSeconds(6)); // the first one's 10 s are over: it is not answered
        await probe.SendAndSync(new GetSnapshot());
        rig.Wheel.Press(Wheel, 4);
        Assert.Equal(new ButtonLearned(OverlayCommand.StintAuto, Wheel, 4),
            await probe.WaitFor<ButtonLearned>(m => m.Command == OverlayCommand.StintAuto));
        rig.Clock.Advance(TimeSpan.FromSeconds(11));
        await probe.SendAndSync(new GetSnapshot());
        Assert.Equal([OverlayCommand.TogglePage], probe.All<ButtonLearnTimeout>().Select(m => m.Command));
        Assert.DoesNotContain(probe.All<ButtonLearned>(), m => m.Command == OverlayCommand.StintMinus);
        Assert.Equal(2, probe.All<ButtonLearned>().Count);
    }

    [Fact] // fix round 1: a learn whose Settings window went away does not swallow the next bound press
    public async Task A_learn_request_ends_when_its_client_disconnects()
    {
        using var rig = new HostRig(replay: false);
        rig.WriteSettings(new AppSettings { WheelButtons = AllFour() });
        rig.Start();
        var probe = await rig.ConnectAsync();
        await probe.SendAndSync(new LearnButton(OverlayCommand.StintPlus));
        Assert.True(rig.Host.LearnPending);

        await probe.DisposeAsync();
        rig.WaitUntil(() => !rig.Host.LearnPending, "the learn dropped with its client");
        rig.Wheel.Press(Wheel, 12);
        rig.Ui.Drain();
        Assert.Equal((1, false), rig.Host.Pipeline.PendingStintRequests);
    }

    [Fact] // the wheel reader runs with the host; a reader that cannot start leaves the rest working
    public void Wheel_reader_starts_and_stops_with_the_host()
    {
        using (var rig = new HostRig(replay: false))
        {
            rig.Start();
            Assert.Equal(1, rig.Wheel.Starts);
            Assert.True(rig.Wheel.HasSubscriber);
            rig.Host.Dispose();
            Assert.Equal(1, rig.Wheel.Stops);
            Assert.False(rig.Wheel.HasSubscriber);
        }

        // A Windows session end does not wait for the reader thread (the process exit ends it), but stops listening.
        using (var rig = new HostRig(replay: false))
        {
            rig.Start();
            rig.Host.EndSession();
            Assert.Equal(0, rig.Wheel.Stops);
            Assert.False(rig.Wheel.HasSubscriber);
        }

        using (var rig = new HostRig(replay: false))
        {
            rig.ErrorsExpected = true;
            rig.Wheel.ThrowOnStart = true;
            rig.Start();
            Assert.Equal(1, rig.Wheel.Starts);
            Assert.True(rig.Hotkeys.Registered.ContainsKey(AgentHost.HotkeyStintAuto));
            rig.Hotkeys.Press(AgentHost.HotkeyStintAuto);
            rig.Ui.Drain();
            Assert.Equal((0, true), rig.Host.Pipeline.PendingStintRequests);
        }
    }
}
