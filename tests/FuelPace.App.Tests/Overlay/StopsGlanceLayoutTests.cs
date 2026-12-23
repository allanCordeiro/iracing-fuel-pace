using FuelPace.App.Overlay;
using FuelPace.Core.Display;
using FuelPace.Tests.Support;

namespace FuelPace.App.Tests.Overlay;

/// <summary>PRD v3.1 §5 (page 1 in stops mode): the F4 row with the BOX chip, the "+1 v −d" complement and the new pills.</summary>
[Collection(PerfCollection.Name)]
public sealed class StopsGlanceLayoutTests
{
    static readonly FixedMetricsMeasurer M = new();
    static readonly Rgba Secondary = Rgba.Hex(0xD5DAE0);

    static OverlayViewOptions Opts(double scale = 1) => new(scale, 0.6, 1, false, false, false, "Ctrl+Shift+F", 1840, 980);

    /// <summary>V31-2: C = 98.0, dá 41.1, BOX EM 41.0 v, box em 41.0 (neutral), ALVO 2.38, +1 v −0.05.</summary>
    static GlanceView StopsBlue()
    {
        var v = GlanceLayoutTests.Blue();
        v.Fuel = 98.0f; v.LapsPossible = 41.1f; v.LapsRemaining = 41.0f; v.DecisionValue = 41.0f; v.DecisionIsBoxLaps = true;
        v.LapProj = 2.37f; v.LapLast = 2.37f; v.Target = 2.38f; v.BarMarkerQ = 0; v.BarGhostQ = 0;
        v.IsStops = true; v.BoxIn = 41.0f; v.Box = BoxLevel.Neutral; v.PlusOneSave = 0.05f;
        return v;
    }

    /// <summary>V31-2 after +1: X = 141, ALVO 2.32, ECONOMIZE 0.05 −2%.</summary>
    static GlanceView StopsRed()
    {
        var v = GlanceLayoutTests.Red();
        v.Fuel = 98.0f; v.LapsPossible = 41.1f; v.LapsRemaining = 42.0f; v.DecisionValue = 0.05f; v.ComplementPct = -2;
        v.LapProj = 2.37f; v.LapLast = 2.37f; v.Target = 2.32f; v.BarMarkerQ = 5; v.BarGhostQ = 5;
        v.IsStops = true; v.BoxIn = 42.0f; v.Box = BoxLevel.Neutral; v.PlusOneSave = float.NaN;
        return v;
    }

    static DrawList Build(in GlanceView v, OverlayViewOptions? o = null)
    {
        var d = new DrawList();
        GlanceLayout.Build(in v, o ?? Opts(), M, d);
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

    static DrawCommand[] Fills(DrawList d, Rgba color) =>
        d.Commands.ToArray().Where(c => c.Kind == CommandKind.FillRoundedRect && c.Color == color).ToArray();

    [Fact]
    public void F4_shows_the_chip_in_place_of_faltam()
    {
        var d = Build(StopsBlue());
        Assert.True(Has(d, "98.0"));
        var rest = Text(d, " L · ");
        var chip = Text(d, "BOX");
        var em = Text(d, " em 41.0");
        Assert.True(Has(d, "ATÉ"));
        Assert.True(Has(d, "2.38"));
        Assert.DoesNotContain(Texts(d), t => t.Text.Contains("faltam"));
        // the chip sits right after the left text and the "em" run right after the chip
        float chipLeft = rest.X + Width(" L · ", rest);
        var pad = 4f;
        Assert.Equal(chipLeft + pad, chip.X, 0.01);
        Assert.Equal(chipLeft + Width("BOX", chip) + 2 * pad, em.X, 0.01);
        Assert.Equal(rest.BaselineY, chip.BaselineY, 0.01);
        Assert.Equal(rest.BaselineY, em.BaselineY, 0.01);
        Assert.Equal(Secondary, chip.Color); // neutral: #D5DAE0 text
    }

    [Theory] // §5.1: the three chip levels
    [InlineData(BoxLevel.Neutral, 0xFFFFFF, 0.14, 0xD5DAE0)]
    [InlineData(BoxLevel.Amber, 0xD4901F, 1.0, 0x0E1013)]
    [InlineData(BoxLevel.Red, 0xC7362F, 1.0, 0xF2F4F7)]
    public void Chip_colours_follow_the_level(BoxLevel level, uint bg, double alpha, uint fg)
    {
        var v = StopsBlue(); v.Box = level; v.BoxIn = level == BoxLevel.Red ? 1.0f : 41.0f;
        var d = Build(v);
        string text = level == BoxLevel.Red ? "BOX esta volta" : "BOX";
        var t = Text(d, text);
        Assert.Equal(Rgba.Hex(fg), t.Color);
        Rgba fill = alpha < 1 ? Rgba.From((byte)(bg >> 16), (byte)(bg >> 8), (byte)bg, alpha) : Rgba.Hex(bg);
        var chip = Fills(d, fill).Last();
        Assert.Equal(3f, chip.Radius, 0.01);
        Assert.True(chip.Rect.X < t.X && chip.Rect.X + chip.Rect.W > t.X + Width(text, t));
        Assert.True(chip.Rect.Y < t.BaselineY && chip.Rect.Y + chip.Rect.H > t.BaselineY);
    }

    [Fact]
    public void Red_chip_says_box_esta_volta_and_drops_the_em()
    {
        var v = StopsBlue(); v.Box = BoxLevel.Red; v.BoxIn = 1.0f;
        var d = Build(v);
        Assert.True(Has(d, "BOX esta volta"));
        Assert.False(Has(d, "BOX"));
        Assert.DoesNotContain(Texts(d), t => t.Text.StartsWith(" em "));
        Assert.Contains(Texts(d), t => t.Text == " L · ");
    }

    [Fact]
    public void Unknown_box_lap_reads_as_a_dash()
    {
        var v = StopsBlue(); v.BoxIn = float.NaN; v.Box = BoxLevel.None;
        var d = Build(v);
        Assert.True(Has(d, " em —"));
        Assert.True(Has(d, "BOX"));
    }

    [Fact]
    public void Race_mode_row_is_unchanged_but_for_the_decimals()
    {
        var d = Build(GlanceLayoutTests.Red());
        Assert.True(Has(d, " L·31.0 v·falta 32.0"));
        Assert.False(Has(d, "BOX"));
        Assert.DoesNotContain(Texts(d), t => t.Text.StartsWith("+1 v"));
    }

    [Fact]
    public void Plus_one_complement_is_in_the_blue_block_only()
    {
        var d = Build(StopsBlue());
        var c = Text(d, "+1 v −0.05");
        var block = d.Commands.ToArray().First(x => x.Kind == CommandKind.FillRoundedRect && x.Color == Rgba.From(47, 128, 237, 0.28));
        Assert.Equal(block.Rect.X + block.Rect.W - 7, c.X + Width("+1 v −0.05", c), 0.01); // the block's right content edge
        Assert.Equal(Rgba.Hex(0xCFE2FF), c.Color);
        var n = Text(d, "41.0");
        Assert.Equal(n.BaselineY - 25f * 0.5f + 13f * 0.5f, c.BaselineY, 6f); // centred on the same line as the number
        Assert.True(Has(d, "BOX EM"));

        var none = StopsBlue(); none.PlusOneSave = float.NaN;
        Assert.DoesNotContain(Texts(Build(none)), t => t.Text.StartsWith("+1 v"));
        Assert.DoesNotContain(Texts(Build(StopsRed())), t => t.Text.StartsWith("+1 v"));
        Assert.True(Has(Build(StopsRed()), "ECONOMIZE"));
        Assert.True(Has(Build(StopsRed()), "−2%"));
    }

    [Fact] // feedback 2026-12-22 (D4): the blue block counts laps to the box, not liters
    public void Blue_stops_block_reads_box_em_laps()
    {
        var v = StopsBlue(); v.DecisionValue = 3.4f;
        var d = Build(v);
        var label = Text(d, "BOX EM");
        var n = Text(d, "3.4");
        var unit = Text(d, "v");
        Assert.True(label.X + Width("BOX EM", label) < n.X);
        Assert.True(n.X + Width("3.4", n) < unit.X);
        Assert.Equal(n.BaselineY, unit.BaselineY, 0.01);
        Assert.False(Has(d, "FOLGA"));
        Assert.False(Has(d, "ATÉ O BOX"));
        Assert.False(Has(d, "L"));
        var c = Text(d, "+1 v −0.05");
        Assert.True(unit.X + Width("v", unit) < c.X);

        Assert.True(Has(Build(GlanceLayoutTests.Blue()), "FOLGA")); // race mode: OK FOLGA x L, as before
        Assert.False(Has(Build(StopsRed()), "BOX EM"));
    }

    static GlanceView WithNoBox(GlanceView v, NoBoxKind kind, float liters = float.NaN, sbyte more = 0, bool estimate = false)
    {
        v.NoBox = kind; v.NoBoxLiters = liters; v.NoBoxMore = more; v.NoBoxIsEstimate = estimate;
        return v;
    }

    [Fact] // feedback 2026-12-22 (D4): one line, in the BOX amber, where FIM: FALTAM was
    public void No_box_line_texts()
    {
        foreach (var plain in new[] { StopsBlue(), StopsRed() })
        {
            var before = Build(plain);
            var d = Build(WithNoBox(plain, NoBoxKind.Liters, 6f));
            var line = Text(d, "NO BOX: PÔR 6 L · ÚLTIMA PARADA");
            Assert.Equal(Rgba.Hex(0xD4901F), line.Color);
            Assert.True(line.BaselineY > Text(d, "BOX").BaselineY + 10);
            var panel = d.Commands[0].Rect;
            Assert.Equal(before.Commands[0].Rect.H + 6 + 15, panel.H, 0.01); // Gap + EndFont, as the old FIM line
            Assert.True(line.BaselineY < panel.Y + panel.H - 4);
            Assert.DoesNotContain(Texts(before), t => t.Text.StartsWith("NO BOX"));

            Assert.True(Has(Build(WithNoBox(plain, NoBoxKind.Liters, 6f, estimate: true)), "NO BOX: PÔR ~6 L · ÚLTIMA PARADA"));
            Assert.True(Has(Build(WithNoBox(plain, NoBoxKind.Full, more: 2)), "NO BOX: CHEIO · MAIS 2"));
            Assert.True(Has(Build(WithNoBox(plain, NoBoxKind.Full, more: 0)), "NO BOX: CHEIO · ÚLTIMA PARADA"));
        }
    }

    [Fact]
    public void Complement_does_not_collide_with_the_widest_box_em()
    {
        var v = StopsBlue(); v.DecisionValue = 99.9f; v.PlusOneSave = 0.99f;
        var d = Build(v);
        var n = Text(d, "99.9");
        var unit = Text(d, "v");
        var c = Text(d, "+1 v −0.99");
        Assert.True(unit.X + Width("v", unit) <= c.X, $"v ends {unit.X + Width("v", unit)}, complement starts {c.X}");
        Assert.True(n.X + Width("99.9", n) < c.X);
    }

    [Fact]
    public void Stops_pills_are_drawn_from_the_right_in_order()
    {
        var v = StopsBlue();
        v.Pills = StatusPills.Window | StatusPills.PitCaution | StatusPills.ExtraStop | StatusPills.BoxDown | StatusPills.Max;
        var d = Build(v);
        var ts = Texts(d);
        string[] order = ["JANELA", "PIT? AMARELA", "+1 PARADA", "BOX ↓", "MÁX"];
        float prev = float.MaxValue;
        foreach (var name in order)
        {
            var c = Text(d, name);
            Assert.True(c.X < prev, $"{name} at {c.X} should be left of {prev}");
            prev = c.X;
        }
        Assert.Equal(300f, d.Size.W, 1f); // pills hang under the panel, no wider than it for the usual few
        Assert.True(d.Size.H > d.Commands[0].Rect.H);
    }

    [Fact]
    public void Window_pill_sits_right_of_the_rec_pill()
    {
        var v = StopsBlue();
        v.Pills = StatusPills.Rec | StatusPills.Window | StatusPills.PitCaution | StatusPills.Caution; v.RecValid = 4; v.RecTotal = 9;
        var d = Build(v);
        var rec = Text(d, "REC 4/9");
        var win = Text(d, "JANELA");
        Assert.True(win.X > rec.X);
        Assert.True(Text(d, "PIT? AMARELA").X < win.X);
        Assert.True(Text(d, "~ CAUTION").X < Text(d, "PIT? AMARELA").X);
        // the four still fit in the panel's width (4 px gaps from the right edge: 300)
        float left = Texts(d).Where(t => t.Cmd.BaselineY > d.Commands[0].Rect.H).Min(t => t.Cmd.X);
        Assert.True(left > 0, $"leftmost pill text at {left}");
    }

    [Fact]
    public void V3_7_widest_values_fit_in_stops_mode_chip_rectangle_included()
    {
        var v = StopsBlue();
        v.Fuel = 999.9f; v.BoxIn = 99.9f; v.IsEstimate = true; v.DecisionValue = 99.9f; v.PlusOneSave = 0.99f;
        v = WithNoBox(v, NoBoxKind.Liters, 999f, estimate: true); // "NO BOX: PÔR ~999 L · ÚLTIMA PARADA"
        foreach (var level in new[] { BoxLevel.Neutral, BoxLevel.Amber, BoxLevel.Red })
        {
            v.Box = level;
            if (level == BoxLevel.Red) v.BoxIn = 1.0f;
            var d = Build(v);
            var p = d.Commands[0].Rect;
            float left = p.X + 9, right = p.X + p.W - 9;
            var boxes = new List<(string T, float X0, float X1, float Y)>();
            foreach (var (t, c) in Texts(d))
            {
                float w = Width(t, c);
                Assert.True(c.X >= left - 0.01f, $"{level}: '{t}' starts at {c.X}, inner edge {left}");
                Assert.True(c.X + w <= right + 0.01f, $"{level}: '{t}' ends at {c.X + w}, inner edge {right}");
                boxes.Add((t, c.X, c.X + w, c.BaselineY));
            }
            // the chip's own rectangle (fill and padding), not only its text
            Rgba fill = level switch { BoxLevel.Amber => Rgba.Hex(0xD4901F), BoxLevel.Red => Rgba.Hex(0xC7362F), _ => Rgba.From(255, 255, 255, 0.14) };
            var chip = Fills(d, fill).Last();
            Assert.True(chip.Rect.X >= left - 0.01f && chip.Rect.X + chip.Rect.W <= right + 0.01f, $"{level}: chip [{chip.Rect.X}, {chip.Rect.X + chip.Rect.W}] vs [{left}, {right}]");
            var label = Text(d, "ATÉ");
            Assert.True(chip.Rect.X + chip.Rect.W <= label.X, $"{level}: chip ends {chip.Rect.X + chip.Rect.W}, ATÉ starts {label.X}");
            foreach (var a in boxes)
                foreach (var b in boxes)
                {
                    if (ReferenceEquals(a.T, b.T) || a.X0 >= b.X0 || Math.Abs(a.Y - b.Y) > 6) continue;
                    Assert.True(a.X1 <= b.X0 + 0.01f, $"{level}: '{a.T}' [{a.X0},{a.X1}] overlaps '{b.T}' [{b.X0},{b.X1}]");
                }
        }
    }

    [Fact]
    public void Stops_row_has_no_da_and_draws_at_12px_for_the_mock_and_the_widest_values()
    {
        float Size(GlanceView v)
        {
            var d = Build(v);
            Assert.DoesNotContain(Texts(d), t => t.Text.Contains("dá"));
            return Text(d, v.Fuel.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)).SizePx;
        }
        Assert.Equal(12f, Size(StopsBlue()));
        Assert.Equal(12f, Size(StopsRed()));
        var wide = StopsBlue(); wide.Fuel = 999.9f; wide.BoxIn = 99.9f; wide.IsEstimate = true;
        Assert.Equal(12f, Size(wide));
        wide.Box = BoxLevel.Red;
        Assert.Equal(12f, Size(wide));
        // the em run and the tail are 12 px too
        Assert.Equal(12f, Text(Build(StopsBlue()), " em 41.0").SizePx);
        // race mode: the mock and the widest values at 12 px too
        Assert.Equal(12f, Text(Build(GlanceLayoutTests.Red()), " L·31.0 v·falta 32.0").SizePx);
    }

    [Fact]
    public void Build_allocates_nothing_in_stops_mode()
    {
        var blue = StopsBlue();
        blue.Pills = StatusPills.Rec | StatusPills.Window | StatusPills.PitCaution | StatusPills.ExtraStop | StatusPills.BoxDown | StatusPills.Max;
        blue.RecValid = 4; blue.RecTotal = 9;
        blue = WithNoBox(blue, NoBoxKind.Liters, 6f, estimate: true);
        var red = WithNoBox(StopsRed(), NoBoxKind.Full, more: 2); red.Box = BoxLevel.Red;
        var amber = StopsBlue(); amber.Box = BoxLevel.Amber;
        var o = Opts();
        var d = new DrawList();
        for (int i = 0; i < 20; i++)
        {
            GlanceLayout.Build(in blue, o, M, d); GlanceLayout.Build(in red, o, M, d); GlanceLayout.Build(in amber, o, M, d);
        }
        var m = AllocationMeasure.Start();
        for (int i = 0; i < 200; i++)
        {
            GlanceLayout.Build(in blue, o, M, d); GlanceLayout.Build(in red, o, M, d); GlanceLayout.Build(in amber, o, M, d);
        }
        m.AssertNone();
    }
}
