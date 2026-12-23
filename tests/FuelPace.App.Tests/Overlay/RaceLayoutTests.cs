using FuelPace.App.Overlay;
using FuelPace.Core.Display;
using FuelPace.Core.Strategy;
using FuelPace.Tests.Support;

namespace FuelPace.App.Tests.Overlay;

/// <summary>PRD v3.1 §6: page 2 (Prova), four lines on the same ~300 px panel, and the P2 pill.</summary>
[Collection(PerfCollection.Name)]
public sealed class RaceLayoutTests
{
    static readonly FixedMetricsMeasurer M = new();
    static readonly Rgba White = Rgba.Hex(0xF2F4F7), Secondary = Rgba.Hex(0xD5DAE0), Label = Rgba.Hex(0xA9B2BD), Blue = Rgba.Hex(0x6AAEFF);
    static readonly Rgba PanelBg = new(10, 12, 16, 153);

    static OverlayViewOptions Opts(double scale = 1, double bg = 0.6, double content = 1) =>
        new(scale, bg, content, false, false, false, "Ctrl+Shift+F", 1840, 980);

    /// <summary>V31-3: PARADAS 7 (6.6), faltam 652 L, −1 PARADA 2.19 −8% ✗, JANELA 7–25 v, PRÓX: CHEIO, three stints.</summary>
    internal static RaceView Many() => new()
    {
        Headline = RaceHeadline.Stops, Stops = 7, StopsExact = 6.6f, NeedL = 652, SpareL = float.NaN,
        ShowMinusOne = true, MinusOneTarget = 2.19f, MinusOnePct = -8, MinusOneFeasible = false, GainS = -1, CostS = -1,
        WindowOpensIn = 7, WindowClosesIn = 25, Next = NextFill.Full, NextLiters = -1,
        Stint0 = 2.37f, Stint1 = 2.41f, Stint2 = 2.39f, Stint3 = float.NaN, StintCount = 3, LastIsCurrent = true,
    };

    /// <summary>V31-4: PARADAS 1 (0.7), faltam 62 L, −1 PARADA 1.34 −43% ✗, JANELA 19–33 v, PRÓX: 65 L.</summary>
    static RaceView Splash()
    {
        var v = Many();
        v.Stops = 1; v.StopsExact = 0.7f; v.NeedL = 62; v.MinusOneTarget = 1.34f; v.MinusOnePct = -43;
        v.WindowOpensIn = 19; v.WindowClosesIn = 33; v.Next = NextFill.Liters; v.NextLiters = 65;
        return v;
    }

    static DrawList Build(in RaceView v, OverlayViewOptions? o = null)
    {
        var d = new DrawList();
        RaceLayout.Build(in v, o ?? Opts(), M, d);
        return d;
    }

    static List<(string Text, DrawCommand Cmd)> Texts(DrawList d)
    {
        var r = new List<(string, DrawCommand)>();
        foreach (var c in d.Commands)
            if (c.Kind == CommandKind.Text) r.Add((new string(d.TextOf(in c)), c));
        return r;
    }

    static DrawCommand Text(DrawList d, string text)
    {
        foreach (var (t, c) in Texts(d)) if (t == text) return c;
        throw new Xunit.Sdk.XunitException($"text '{text}' not found; have: {string.Join(" | ", Texts(d).Select(x => x.Text))}");
    }

    static bool Has(DrawList d, string text) => Texts(d).Any(t => t.Text == text);

    static float Width(string text, in DrawCommand c) => M.Width(text, c.Role, c.Weight, c.SizePx, c.LetterSpacingEm);

    static DrawCommand Panel(DrawList d) => d.Commands[0];

    [Fact]
    public void Panel_matches_page_one_width_opacity_and_is_about_300_by_110()
    {
        var d = Build(Many());
        var p = Panel(d);
        Assert.Equal(CommandKind.FillRoundedRect, p.Kind);
        Assert.Equal(PanelBg, p.Color);
        Assert.Equal(6f, p.Radius, 0.01);
        Assert.Equal(300f, p.Rect.W, 0.01);
        Assert.InRange(p.Rect.H, 96f, 126f);
        Assert.Equal(p.Rect.H + 4 + 18, d.Size.H, 0.01); // the P2 pill hangs under the panel
        Assert.Equal(300f, d.Size.W, 0.01);
        var thin = Build(Many(), Opts(bg: 0.3));
        Assert.Equal(Rgba.From(10, 12, 16, 0.3), Panel(thin).Color);
    }

    [Fact]
    public void L1_shows_stops_exact_and_need()
    {
        var d = Build(Many());
        var label = Text(d, "PARADAS");
        var p = Text(d, "7");
        var exact = Text(d, "(6.6)");
        var need = Text(d, "faltam 652 L");
        Assert.Equal((FontRole.ValueBold, 21f, White), (p.Role, p.SizePx, p.Color));
        Assert.Equal((FontRole.Value, 12f, Secondary), (exact.Role, exact.SizePx, exact.Color));
        Assert.Equal((FontRole.Value, 12f, Secondary), (need.Role, need.SizePx, need.Color));
        Assert.Equal(Label, label.Color);
        // left to right on one baseline; "faltam" right-aligned to the content edge (300 − 9 − 2)
        Assert.True(label.X < p.X && p.X < exact.X);
        Assert.Equal(p.BaselineY, exact.BaselineY, 0.01);
        Assert.Equal(p.BaselineY, need.BaselineY, 0.01);
        Assert.Equal(289f, need.X + Width("faltam 652 L", need), 0.01);
        Assert.True(exact.X + Width("(6.6)", exact) < need.X);
    }

    [Fact]
    public void L2_is_the_minus_one_stop_line_gray_when_infeasible()
    {
        var d = Build(Many());
        var word = Text(d, "−1 PARADA");
        var tgt = Text(d, "2.19");
        var pct = Text(d, "−8%");
        var mark = Text(d, "✗");
        Assert.Equal(15f, tgt.SizePx);
        Assert.Equal(15f, pct.SizePx);
        Assert.Equal(15f, mark.SizePx);
        Assert.All(new[] { word, tgt, pct, mark }, c => Assert.Equal(Label, c.Color)); // the whole line is #A9B2BD
        Assert.Equal(289f, mark.X + Width("✗", mark), 0.01);
        Assert.False(Has(d, "✓"));
        Assert.True(word.X < tgt.X && tgt.X < pct.X);
    }

    [Fact]
    public void L2_feasible_has_a_blue_check_and_normal_text()
    {
        var v = Many(); v.MinusOneFeasible = true; v.MinusOneTarget = 2.30f; v.MinusOnePct = -3;
        var d = Build(v);
        var mark = Text(d, "✓");
        Assert.Equal(Blue, mark.Color);
        Assert.Equal(White, Text(d, "2.30").Color);
        Assert.False(Has(d, "✗"));
    }

    [Fact]
    public void L2_vale_a_pena_shows_only_with_the_check_and_both_numbers()
    {
        var v = Many(); v.MinusOneFeasible = true; v.MinusOneTarget = 2.30f; v.MinusOnePct = -3; v.GainS = 30; v.CostS = 12;
        var d = Build(v);
        var t = Text(d, "ganha 30 s · custa ~12 s");
        var mark = Text(d, "✓");
        Assert.True(t.X + Width("ganha 30 s · custa ~12 s", t) < mark.X);
        Assert.True(Text(d, "−3%").X + Width("−3%", Text(d, "−3%")) < t.X);
        var none = Many(); none.GainS = 30; none.CostS = 12; // ✗: never
        Assert.False(Has(Build(none), "ganha 30 s · custa ~12 s"));
        var noData = Many(); noData.MinusOneFeasible = true;
        Assert.DoesNotContain(Texts(Build(noData)), x => x.Text.StartsWith("ganha"));
    }

    [Fact] // feedback 2026-12-22 (D5): "META −1 PARADA" when one stop less is the plan; the rest of the line unchanged
    public void L2_says_meta_when_one_stop_less_is_the_plan()
    {
        var v = Many(); v.MinusOneFeasible = true; v.MinusOneTarget = 2.54f; v.MinusOnePct = -3; v.MinusOneIsGoal = true;
        var d = Build(v);
        Assert.True(Has(d, "META −1 PARADA"));
        Assert.False(Has(d, "−1 PARADA"));
        Assert.True(Has(d, "2.54") && Has(d, "−3%") && Has(d, "✓"));
        Assert.True(Text(d, "META −1 PARADA").X + Width("META −1 PARADA", Text(d, "META −1 PARADA")) < Text(d, "2.54").X);

        v.MinusOneIsGoal = false;
        d = Build(v);
        Assert.True(Has(d, "−1 PARADA"));
        Assert.False(Has(d, "META −1 PARADA"));
    }

    [Fact]
    public void L2_is_gone_with_no_stop_to_remove_and_the_panel_shrinks()
    {
        var v = Many(); v.ShowMinusOne = false;
        var d = Build(v);
        Assert.DoesNotContain(Texts(d), t => t.Text.StartsWith("−1") || t.Text is "✓" or "✗");
        Assert.Equal(Panel(Build(Many())).Rect.H - 15 - 10, Panel(d).Rect.H, 0.01);
    }

    [Fact]
    public void L3_window_and_next_fill()
    {
        var d = Build(Many());
        var win = Text(d, "7–25 v");
        Assert.Equal(13f, win.SizePx);
        Assert.True(Has(d, "JANELA"));
        Assert.True(Has(d, "PRÓX:"));
        var next = Text(d, "CHEIO");
        Assert.Equal((13f, White), (next.SizePx, next.Color));
        Assert.Equal(289f, next.X + Width("CHEIO", next), 0.01);
        Assert.Equal(win.BaselineY, next.BaselineY, 0.01);

        var s = Build(Splash());
        Assert.True(Has(s, "19–33 v"));
        Assert.True(Has(s, "65 L"));
        Assert.False(Has(s, "CHEIO"));
    }

    [Fact]
    public void L3_open_window_says_aberta_and_when_it_closes()
    {
        var v = Many(); v.WindowOpen = true; v.WindowOpensIn = 0;
        var d = Build(v);
        Assert.True(Has(d, "ABERTA · fecha em 25 v"));
        Assert.False(Has(d, "0–25 v"));
        var open = Many(); open.WindowOpen = true; open.WindowOpensIn = 0; open.WindowClosesIn = -1;
        Assert.True(Has(Build(open), "ABERTA"));
    }

    [Fact]
    public void L4_lists_the_stints_and_stars_the_current_one()
    {
        var d = Build(Many());
        var t = Text(d, "2.37 · 2.41 · 2.39*");
        Assert.Equal(12f, t.SizePx);
        Assert.True(Has(d, "STINTS"));
        var done = Many(); done.LastIsCurrent = false;
        Assert.True(Has(Build(done), "2.37 · 2.41 · 2.39"));
        var one = Many(); one.StintCount = 1; one.Stint1 = one.Stint2 = float.NaN;
        Assert.True(Has(Build(one), "2.37*"));
        var four = Many(); four.StintCount = 4; four.Stint3 = 2.4f;
        Assert.True(Has(Build(four), "2.37 · 2.41 · 2.39 · 2.40*"));
        var none = Many(); none.StintCount = 0; none.Stint0 = none.Stint1 = none.Stint2 = float.NaN;
        Assert.True(Has(Build(none), "—"));
    }

    [Fact]
    public void No_stop_headline_and_spare()
    {
        var v = Many();
        v.Headline = RaceHeadline.NoStop; v.Stops = 0; v.StopsExact = 0; v.NeedL = 0; v.SpareL = 3.5f; v.ShowMinusOne = false;
        var d = Build(v);
        Assert.True(Has(d, "SEM PARADA"));
        Assert.True(Has(d, "sobra 3.5 L"));
        Assert.False(Has(d, "PARADAS"));
        Assert.True(Has(d, "7–25 v")); // L3 and L4 stay
        Assert.True(Has(d, "2.37 · 2.41 · 2.39*"));
    }

    [Fact]
    public void Estimate_gets_a_tilde_on_what_depends_on_lr()
    {
        var v = Many(); v.IsEstimate = true;
        var d = Build(v);
        Assert.True(Has(d, "(~6.6)"));
        Assert.True(Has(d, "faltam ~652 L"));
        Assert.True(Has(d, "~2.19"));
        Assert.True(Has(d, "~7–25 v"));
        var s = Splash(); s.IsEstimate = true;
        Assert.True(Has(Build(s), "~65 L"));
    }

    [Fact]
    public void Everything_unknown_is_dashes_and_the_page_stays_there()
    {
        var v = RaceViewBuilder.Build(new OverlayState { Stops = StopsState.None });
        var d = Build(v);
        var ts = Texts(d);
        Assert.True(ts.Count > 0);
        Assert.Contains(ts, t => t.Text == "PARADAS");
        Assert.Equal(["PARADAS", "—", "JANELA", "—", "PRÓX:", "—", "STINTS", "—", "P2"], ts.Select(t => t.Text));
        Assert.DoesNotContain(ts, t => t.Text is "NaN" or "-1");
    }

    [Fact]
    public void P2_pill_hangs_under_the_panel_at_the_right()
    {
        var d = Build(Many());
        var p = Text(d, "P2");
        var panel = Panel(d).Rect;
        Assert.True(p.BaselineY > panel.Y + panel.H);
        Assert.Equal(10f, p.SizePx);
        Assert.True(p.X + Width("P2", p) <= 300f);
        // a pill rect behind it, same background as the panel
        var pill = d.Commands.ToArray().Last(c => c.Kind == CommandKind.FillRoundedRect);
        Assert.Equal(PanelBg, pill.Color);
        Assert.Equal(300f, pill.Rect.X + pill.Rect.W, 0.01);
    }

    [Fact]
    public void Widest_values_stay_inside_the_panel_and_do_not_overlap()
    {
        var v = Many();
        v.Stops = 99; v.StopsExact = 99.9f; v.NeedL = 9999; v.IsEstimate = true;
        v.MinusOneFeasible = true; v.MinusOneTarget = 9.99f; v.MinusOnePct = -99; v.GainS = 999; v.CostS = 999;
        v.MinusOneIsGoal = true; // "META −1 PARADA" (feedback 2026-12-22)
        v.WindowOpensIn = 999; v.WindowClosesIn = 999; v.Next = NextFill.Liters; v.NextLiters = 9999;
        v.Stint0 = 9.99f; v.Stint1 = 9.99f; v.Stint2 = 9.99f; v.Stint3 = 9.99f; v.StintCount = 4;
        foreach (var open in new[] { false, true })
        {
            v.WindowOpen = open;
            var d = Build(v);
            var p = Panel(d).Rect;
            float left = p.X + 9, right = p.X + p.W - 9;
            var boxes = new List<(string T, float X0, float X1, float Y)>();
            foreach (var (t, c) in Texts(d))
            {
                if (c.BaselineY > p.Y + p.H) continue; // the pill
                float w = Width(t, c);
                Assert.True(c.X >= left - 0.01f, $"'{t}' starts at {c.X}, inner edge {left}");
                Assert.True(c.X + w <= right + 0.01f, $"'{t}' ends at {c.X + w}, inner edge {right}");
                boxes.Add((t, c.X, c.X + w, c.BaselineY));
            }
            foreach (var a in boxes)
                foreach (var b in boxes)
                {
                    if (ReferenceEquals(a.T, b.T) || a.X0 >= b.X0 || Math.Abs(a.Y - b.Y) > 6) continue;
                    Assert.True(a.X1 <= b.X0 + 0.01f, $"'{a.T}' [{a.X0},{a.X1}] overlaps '{b.T}' [{b.X0},{b.X1}]");
                }
        }
    }

    [Fact]
    public void Scale_is_proportional()
    {
        var one = Build(Many());
        var big = Build(Many(), Opts(scale: 2.5));
        Assert.Equal(one.Commands.Length, big.Commands.Length);
        Assert.Equal(one.Size.W * 2.5f, big.Size.W, 1.0);
        Assert.Equal(one.Size.H * 2.5f, big.Size.H, 1.0);
        for (int i = 0; i < one.Commands.Length; i++)
        {
            Assert.Equal(one.Commands[i].Rect.X * 2.5f, big.Commands[i].Rect.X, 1.0);
            Assert.Equal(one.Commands[i].SizePx * 2.5f, big.Commands[i].SizePx, 1.0);
        }
    }

    [Fact]
    public void Content_opacity_applies_to_the_text()
    {
        var d = Build(Many(), Opts(content: 0.5));
        Assert.Equal(128, Text(d, "7").Color.A);
    }

    [Fact]
    public void Status_pills_sit_left_of_P2_on_the_same_line()
    {
        var v = Many();
        v.Pills = StatusPills.Window | StatusPills.PitCaution;
        var d = Build(v);
        var p2 = Text(d, "P2"); var jan = Texts(d).Last(x => x.Text == "JANELA").Cmd; // the L3 label is also "JANELA"
        var amb = Text(d, "PIT? AMARELA");
        Assert.Equal(p2.BaselineY, jan.BaselineY, 0.01);
        Assert.Equal(p2.BaselineY, amb.BaselineY, 0.01);
        Assert.True(jan.X + Width("JANELA", jan) < p2.X);
        Assert.True(amb.X + Width("PIT? AMARELA", amb) < jan.X); // page 1 order from the right: JANELA, then PIT? AMARELA
        Assert.Equal(10f, amb.SizePx);
        Assert.True(amb.X >= 0);
        Assert.False(Has(Build(Many()), "PIT? AMARELA"));
    }

    [Fact] // the learned pit loss: a quiet tag at the left of the pill row, grey text, never over the status pills
    public void Pit_loss_is_a_quiet_tag_at_the_left_of_the_pill_row()
    {
        Assert.DoesNotContain(Texts(Build(Many())), t => t.Text.StartsWith("PARADA +", StringComparison.Ordinal));
        var v = Many(); v.PitLossS = -1;
        Assert.DoesNotContain(Texts(Build(v)), t => t.Text.StartsWith("PARADA +", StringComparison.Ordinal));

        v.PitLossS = 35;
        v.Pills = StatusPills.Window | StatusPills.PitCaution;
        var d = Build(v);
        var tag = Text(d, "PARADA +35 s");
        var p2 = Text(d, "P2"); var amb = Text(d, "PIT? AMARELA");
        Assert.Equal(p2.BaselineY, tag.BaselineY, 0.01);
        Assert.Equal(Label, tag.Color);
        Assert.Equal(400, tag.Weight);
        Assert.Equal(10f, tag.SizePx);
        Assert.Equal(PillBorderX, tag.X, 0.01); // the same inset as the text of a pill whose rect starts at 0
        Assert.True(tag.X + Width("PARADA +35 s", tag) < amb.X);
        Assert.True(d.Size.H <= Build(Many()).Size.H + 0.01f); // no extra height

        v.PitLossS = 999; // the widest
        d = Build(v);
        var wide = Text(d, "PARADA +999 s");
        Assert.True(wide.X + Width("PARADA +999 s", wide) < Text(d, "PIT? AMARELA").X);
    }

    const float PillBorderX = 7;

    [Fact] // the prediction replaces the measured loss: "PARADA ~+52 s · box 32 s", shortened next to both status pills
    public void Next_stop_prediction_takes_the_tag_and_shortens_when_crowded()
    {
        var v = Many(); v.PitLossS = 35; v.NextStopS = 52; v.NextBoxS = 32;
        var d = Build(v);
        var tag = Text(d, "PARADA ~+52 s · box 32 s");
        Assert.Equal(Label, tag.Color);
        Assert.Equal(PillBorderX, tag.X, 0.01);
        Assert.DoesNotContain(Texts(d), t => t.Text == "PARADA +35 s");

        v.Pills = StatusPills.Window;
        d = Build(v);
        Assert.True(Text(d, "PARADA ~+52 s · box 32 s").X + Width("PARADA ~+52 s · box 32 s", Text(d, "PARADA ~+52 s · box 32 s"))
            < Texts(d).Last(x => x.Text == "JANELA").Cmd.X);

        v.Pills = StatusPills.Window | StatusPills.PitCaution; // no room for the box part
        d = Build(v);
        var shortTag = Text(d, "PARADA ~+52 s");
        Assert.True(shortTag.X + Width("PARADA ~+52 s", shortTag) < Text(d, "PIT? AMARELA").X);
        Assert.DoesNotContain(Texts(d), t => t.Text.Contains("box", StringComparison.Ordinal));

        v.NextStopS = 999; v.NextBoxS = 999; // the widest still clears both pills
        d = Build(v);
        var wide = Text(d, "PARADA ~+999 s");
        Assert.True(wide.X + Width("PARADA ~+999 s", wide) < Text(d, "PIT? AMARELA").X);
    }

    [Fact]
    public void Build_allocates_nothing_after_warmup()
    {
        var many = Many(); many.IsEstimate = true; many.MinusOneFeasible = true; many.GainS = 30; many.CostS = 12; many.Pills = StatusPills.Window | StatusPills.PitCaution; many.PitLossS = 35; many.NextStopS = 52; many.NextBoxS = 32;
        var splash = Splash();
        var none = RaceViewBuilder.Build(new OverlayState { Stops = StopsState.None });
        var nostop = Many(); nostop.Headline = RaceHeadline.NoStop; nostop.Stops = 0; nostop.SpareL = 3.5f; nostop.ShowMinusOne = false;
        nostop.WindowOpen = true;
        var o = Opts(); var big = Opts(scale: 2);
        var d = new DrawList();
        for (int i = 0; i < 20; i++)
        {
            RaceLayout.Build(in many, o, M, d); RaceLayout.Build(in splash, big, M, d); RaceLayout.Build(in none, o, M, d); RaceLayout.Build(in nostop, o, M, d);
        }
        var m = AllocationMeasure.Start();
        for (int i = 0; i < 200; i++)
        {
            RaceLayout.Build(in many, o, M, d); RaceLayout.Build(in splash, big, M, d); RaceLayout.Build(in none, o, M, d); RaceLayout.Build(in nostop, o, M, d);
        }
        m.AssertNone();
    }
}
