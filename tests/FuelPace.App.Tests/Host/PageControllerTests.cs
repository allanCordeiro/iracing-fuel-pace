using FuelPace.App.Host;

namespace FuelPace.App.Tests.Host;

public sealed class PageControllerTests
{
    [Fact] // PRD v3.1 V31-8
    public void V31_8_pit_road_and_caution()
    {
        var p = new PageController();
        Assert.Equal(OverlayPage.Stint, p.Page);
        p.Observe(onPitRoad: false, caution: false, autoOnPit: true, autoOnCaution: true);
        Assert.Equal(OverlayPage.Stint, p.Page);

        p.Observe(onPitRoad: true, caution: false, true, true); // OnPitRoad on → P2
        Assert.Equal(OverlayPage.Race, p.Page);
        p.Observe(onPitRoad: true, caution: false, true, true); // still on pit road: no new trigger
        Assert.Equal(OverlayPage.Race, p.Page);
        p.Observe(onPitRoad: false, caution: false, true, true); // off → P1
        Assert.Equal(OverlayPage.Stint, p.Page);

        p.Observe(onPitRoad: false, caution: true, true, true); // caution → P2
        Assert.Equal(OverlayPage.Race, p.Page);
        p.Observe(onPitRoad: false, caution: true, true, true);
        Assert.Equal(OverlayPage.Race, p.Page);
        p.Observe(onPitRoad: false, caution: false, true, true); // green → P1
        Assert.Equal(OverlayPage.Stint, p.Page);
    }

    [Fact] // PRD v3.1 §7.1: the manual toggle holds until the next automatic trigger
    public void Manual_toggle_holds_until_the_next_trigger()
    {
        var p = new PageController();
        p.Observe(false, false, true, true);
        p.Toggle();
        Assert.Equal(OverlayPage.Race, p.Page);
        for (int i = 0; i < 5; i++) p.Observe(false, false, true, true); // no trigger: the manual page stays
        Assert.Equal(OverlayPage.Race, p.Page);
        p.Toggle();
        Assert.Equal(OverlayPage.Stint, p.Page);

        p.Observe(true, false, true, true); // pit road → P2
        p.Toggle();                         // the driver goes back to P1 on pit road
        p.Observe(true, false, true, true);
        Assert.Equal(OverlayPage.Stint, p.Page);
        p.Toggle();
        p.Toggle();
        Assert.Equal(OverlayPage.Stint, p.Page);
        p.Toggle();                         // P2 again, by hand
        p.Observe(false, false, true, true); // leaving pit road is the next trigger: P1
        Assert.Equal(OverlayPage.Stint, p.Page);

        p.Observe(false, true, true, true); // caution → P2
        p.Toggle();                         // P1 by hand under caution
        p.Observe(false, true, true, true);
        Assert.Equal(OverlayPage.Stint, p.Page);
        p.Toggle();
        p.Observe(false, false, true, true); // green: P1
        Assert.Equal(OverlayPage.Stint, p.Page);
    }

    [Fact] // product decision (Allan, fix round 1): a stop under caution keeps page 2 until the green
    public void Leaving_pit_road_under_caution_keeps_page_2_until_the_green()
    {
        var p = new PageController();
        p.Observe(false, true, true, true);  // caution → P2
        p.Observe(true, true, true, true);   // pits under caution
        p.Observe(false, true, true, true);  // leaves pit road, caution still out: stays
        Assert.Equal(OverlayPage.Race, p.Page);
        p.Observe(false, false, true, true); // green → P1
        Assert.Equal(OverlayPage.Stint, p.Page);

        // With the caution rule off the caution does not hold page 2: pit exit → P1.
        var q = new PageController();
        q.Observe(true, true, autoOnPit: true, autoOnCaution: false);
        Assert.Equal(OverlayPage.Race, q.Page);
        q.Observe(false, true, true, false);
        Assert.Equal(OverlayPage.Stint, q.Page);

        // Leaving pit road as the caution starts: page 2.
        var r = new PageController();
        r.Observe(true, false, true, true);
        r.Observe(false, true, true, true);
        Assert.Equal(OverlayPage.Race, r.Page);
    }

    [Fact] // fix round 1: pit in and the green on the same render → on pit road wins
    public void Pit_in_and_green_together_stay_on_page_2()
    {
        var p = new PageController();
        p.Observe(false, true, true, true);  // caution → P2
        p.Observe(true, false, true, true);  // on pit road as the green comes
        Assert.Equal(OverlayPage.Race, p.Page);
        p.Observe(false, false, true, true); // out of pit road → P1
        Assert.Equal(OverlayPage.Stint, p.Page);

        // Green while already on pit road: stays on page 2 until the exit.
        var q = new PageController();
        q.Observe(false, true, true, true);
        q.Observe(true, true, true, true);
        q.Observe(true, false, true, true);
        Assert.Equal(OverlayPage.Race, q.Page);

        // With the pit rule off, the green goes to page 1 even on pit road.
        var r = new PageController();
        r.Observe(false, true, autoOnPit: false, autoOnCaution: true);
        r.Observe(true, false, false, true);
        Assert.Equal(OverlayPage.Stint, r.Page);
    }

    [Fact] // CFG-V31-02: each rule can be turned off; with both off nothing switches by itself
    public void Toggles_off_never_switch()
    {
        var p = new PageController();
        p.Observe(false, false, autoOnPit: false, autoOnCaution: false);
        p.Observe(true, false, false, false);
        Assert.Equal(OverlayPage.Stint, p.Page);
        p.Observe(true, true, false, false);
        Assert.Equal(OverlayPage.Stint, p.Page);
        p.Toggle();
        p.Observe(false, true, false, false); // leaving pit road with the rule off keeps the manual page
        p.Observe(false, false, false, false); // so does the green
        Assert.Equal(OverlayPage.Race, p.Page);

        // One rule off, the other on: only that one switches.
        var q = new PageController();
        q.Observe(true, false, autoOnPit: false, autoOnCaution: true);
        Assert.Equal(OverlayPage.Stint, q.Page);
        q.Observe(true, true, false, true);
        Assert.Equal(OverlayPage.Race, q.Page);
        q.Observe(false, true, false, true); // pit exit with its rule off: stays
        Assert.Equal(OverlayPage.Race, q.Page);
        q.Observe(false, false, false, true);
        Assert.Equal(OverlayPage.Stint, q.Page);

        // Turning a rule on while already on pit road is not an entry: nothing switches until the next edge.
        var r = new PageController();
        r.Observe(true, false, autoOnPit: false, autoOnCaution: false);
        r.Observe(true, false, autoOnPit: true, autoOnCaution: false);
        Assert.Equal(OverlayPage.Stint, r.Page);
    }
}
