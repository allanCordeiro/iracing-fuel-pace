using FuelPace.Core.Display;
using FuelPace.Core.Strategy;

namespace FuelPace.App.Overlay;

/// <summary>
/// PRD v3.1 §6: lays page 2 (Prova) out as a <see cref="DrawList"/> from a <see cref="RaceView"/>: the same ~300 px panel,
/// fonts, palette and opacity as page 1 (<see cref="GlanceTheme"/>), four lines (L1 PARADAS, L2 −1 PARADA, L3 JANELA and
/// PRÓX, L4 STINTS), the P2 pill under the panel and, at the left of that row, the learned pit loss. Zero allocation once warmed up.
/// </summary>
/// <remarks>
/// Sizes (1x px): L1 the stop count at 21 and the rest at 12, L2 15, L3 13, L4 12. L2 goes away when there is no stop to
/// remove, and the panel shrinks with it. The page has no edit chrome: the edit mode shows page 1.
/// </remarks>
public static class RaceLayout
{
    public static void Build(in RaceView v, OverlayViewOptions o, ITextMeasurer m, DrawList dest)
    {
        dest.Clear();
        new Builder(o, m, dest).Run(in v);
    }

    const float PanelW = 300, PadV = 7, PadH = 9, PanelRadius = 6, RowInset = 2, LineGap = 10;
    const float InnerW = PanelW - 2 * PadH;

    const float L1Big = 21, L1Small = 12, L1LabelFont = 11, L1LabelSpacing = 0.08f;
    const float L2Font = 15, L2LabelFont = 10, L2NoteFont = 9;
    const float L3Font = 13, L4Font = 12;
    const float LabelFont = 8, LabelSpacing = 0.1f, LabelGap = 5, RunGap = 6, NoteMinGap = 8;

    const float PillGap = 4, PillPadV = 4, PillPadH = 7, PillRadius = 5, PillFont = 10, PillH = PillPadV + PillFont + PillPadV;

    struct Builder
    {
        readonly OverlayViewOptions _o;
        readonly ITextMeasurer _m;
        readonly DrawList _d;
        readonly float _k;
        readonly double _op;
        float _xl, _xr;

        public Builder(OverlayViewOptions o, ITextMeasurer m, DrawList d)
        {
            _o = o; _m = m; _d = d; _k = (float)(o.Scale * o.DpiScale); _op = o.ContentOpacity;
        }

        readonly float W(ReadOnlySpan<char> t, FontRole r, int weight, float size, float ls) => _m.Width(t, r, weight, size * _k, ls);

        readonly float T(ReadOnlySpan<char> t, FontRole r, int weight, float size, float ls, Rgba c, float x, float baseline)
        {
            _d.Text(t, r, weight, size * _k, ls, false, c.WithOpacity(_op), x, baseline);
            return W(t, r, weight, size, ls);
        }

        readonly float Asc(FontRole r, float size) => _m.Ascent(r, size * _k);

        static int Cat(Span<char> dest, int pos, ReadOnlySpan<char> s)
        {
            int n = Math.Min(s.Length, dest.Length - pos);
            s[..n].CopyTo(dest[pos..]);
            return pos + n;
        }

        static int Tilde(bool estimate, Span<char> dest, int pos) => estimate && pos < dest.Length ? Put('~', dest, pos) : pos;

        static int Put(char c, Span<char> dest, int pos)
        {
            dest[pos] = c;
            return pos + 1;
        }

        /// <summary>A whole number; a negative one is "—".</summary>
        static int Count(int v, Span<char> dest) => NumberFormat.Count(v, dest);

        public void Run(in RaceView v)
        {
            float k = _k;
            bool l2 = v.ShowMinusOne;

            float h = PadV + L1Big + LineGap + (l2 ? L2Font + LineGap : 0) + L3Font + LineGap + L4Font + PadV;
            float ph = h * k, pw = PanelW * k;
            _xl = (PadH + RowInset) * k; _xr = (PanelW - PadH - RowInset) * k;
            _d.FillRoundedRect(new RectF(0, 0, pw, ph), PanelRadius * k, GlanceTheme.Panel(_o.BackgroundOpacity));

            float top = PadV * k;
            Headline(in v, top);
            top += (L1Big + LineGap) * k;
            if (l2)
            {
                MinusOne(in v, top);
                top += (L2Font + LineGap) * k;
            }
            Window(in v, top);
            top += (L3Font + LineGap) * k;
            Stints(in v, top);

            // the P2 pill, right-aligned under the panel, and the JANELA / PIT? AMARELA pills of page 1 to its left
            float py = ph + PillGap * k;
            float edge = Pill("P2", pw, py);
            if ((v.Pills & StatusPills.Window) != 0) edge = Pill("JANELA", edge, py);
            if ((v.Pills & StatusPills.PitCaution) != 0) edge = Pill("PIT? AMARELA", edge, py);
            PitTag(in v, edge, py);
            float pillH = PillH * k;
            _d.Size = new SizeF(pw, py + pillH);
        }

        /// <summary>One pill ending at <paramref name="edge"/>; returns the edge for the next pill on its left.</summary>
        readonly float Pill(ReadOnlySpan<char> text, float edge, float py)
        {
            float k = _k, tw = W(text, FontRole.Value, 600, PillFont, 0), pillW = 2 * PillPadH * k + tw, pillH = PillH * k;
            float px = edge - pillW;
            _d.FillRoundedRect(new RectF(px, py, pillW, pillH), PillRadius * k, GlanceTheme.Panel(_o.BackgroundOpacity));
            T(text, FontRole.Value, 600, PillFont, 0, GlanceTheme.Text, px + PillPadH * k, py + PillPadV * k + Asc(FontRole.Value, PillFont));
            return px - PillGap * k;
        }

        /// <summary>The stop's time as a quiet tag at the left of the pill row: grey, regular weight, the pill's background.
        /// The next stop's prediction ("PARADA ~+52 s · box 32 s", without the box part when it does not fit) or else the
        /// measured loss ("PARADA +35 s"); drawn only when it ends clear of the status pills.</summary>
        readonly void PitTag(in RaceView v, float edge, float py)
        {
            Span<char> buf = stackalloc char[40];
            if (v.NextStopS > 0)
            {
                int n = Cat(buf, 0, "PARADA ~+");
                n += Count(v.NextStopS, buf[n..]);
                n = Cat(buf, n, " s");
                int shortLen = n;
                n = Cat(buf, n, " · box ");
                n += Count(v.NextBoxS, buf[n..]);
                n = Cat(buf, n, " s");
                if (!Tag(buf[..n], edge, py)) Tag(buf[..shortLen], edge, py);
            }
            else if (v.PitLossS > 0)
            {
                int n = Cat(buf, 0, "PARADA +");
                n += Count(v.PitLossS, buf[n..]);
                n = Cat(buf, n, " s");
                Tag(buf[..n], edge, py);
            }
        }

        /// <summary>Draws <paramref name="text"/> as the tag at the left edge if it fits before <paramref name="edge"/>.</summary>
        readonly bool Tag(ReadOnlySpan<char> text, float edge, float py)
        {
            float k = _k, tw = W(text, FontRole.Value, 400, PillFont, 0), w = 2 * PillPadH * k + tw;
            if (w > edge) return false;
            _d.FillRoundedRect(new RectF(0, py, w, PillH * k), PillRadius * k, GlanceTheme.Panel(_o.BackgroundOpacity));
            T(text, FontRole.Value, 400, PillFont, 0, GlanceTheme.Label, PillPadH * k, py + PillPadV * k + Asc(FontRole.Value, PillFont));
            return true;
        }

        // ---- L1 · PARADAS ----

        readonly void Headline(in RaceView v, float top)
        {
            float k = _k, bl = top + Asc(FontRole.ValueBold, L1Big);
            Span<char> buf = stackalloc char[32];
            float x = _xl;
            if (v.Headline == RaceHeadline.NoStop)
            {
                x += T("SEM PARADA", FontRole.BodyBold, 700, L1Big, 0, GlanceTheme.Text, x, bl);
                if (float.IsNaN(v.SpareL)) return;
                int n = Cat(buf, 0, "sobra ");
                n += NumberFormat.Fixed(v.SpareL, 1, buf[n..]);
                n = Cat(buf, n, " L");
                float w = W(buf[..n], FontRole.Value, 400, L1Small, 0);
                T(buf[..n], FontRole.Value, 400, L1Small, 0, GlanceTheme.Secondary, _xr - w, bl);
                return;
            }

            x += T("PARADAS", FontRole.Label, 600, L1LabelFont, L1LabelSpacing, GlanceTheme.Label, x, bl) + RunGap * k;
            int nc = Count(v.Stops, buf);
            x += T(buf[..nc], FontRole.ValueBold, 700, L1Big, 0, GlanceTheme.Text, x, bl) + RunGap * k;
            if (!float.IsNaN(v.StopsExact))
            {
                int n = Cat(buf, 0, "(");
                n = Tilde(v.IsEstimate, buf, n);
                n += NumberFormat.Fixed(v.StopsExact, 1, buf[n..]);
                n = Cat(buf, n, ")");
                T(buf[..n], FontRole.Value, 400, L1Small, 0, GlanceTheme.Secondary, x, bl);
            }
            if (v.NeedL >= 0)
            {
                int n = Cat(buf, 0, "faltam ");
                n = Tilde(v.IsEstimate, buf, n);
                n += Count(v.NeedL, buf[n..]);
                n = Cat(buf, n, " L");
                float w = W(buf[..n], FontRole.Value, 400, L1Small, 0);
                T(buf[..n], FontRole.Value, 400, L1Small, 0, GlanceTheme.Secondary, _xr - w, bl);
            }
        }

        // ---- L2 · −1 PARADA ----

        readonly void MinusOne(in RaceView v, float top)
        {
            float k = _k, bl = top + Asc(FontRole.ValueBold, L2Font);
            var ink = v.MinusOneFeasible ? GlanceTheme.Text : GlanceTheme.Label; // ✗: the whole line is grey
            Span<char> buf = stackalloc char[32];
            float x = _xl;
            // feedback 2026-12-22 (D5): "META" when one stop less is already the plan
            x += T(v.MinusOneIsGoal ? "META −1 PARADA" : "−1 PARADA", FontRole.Label, 600, L2LabelFont, L1LabelSpacing,
                GlanceTheme.Label, x, bl) + RunGap * k;

            int n = Tilde(v.IsEstimate, buf, 0);
            n += NumberFormat.Fixed(v.MinusOneTarget, 2, buf[n..]);
            x += T(buf[..n], FontRole.ValueBold, 700, L2Font, 0, ink, x, bl) + RunGap * k;

            n = Signed(v.MinusOnePct, buf);
            x += T(buf[..n], FontRole.Value, 600, L2Font, 0, ink, x, bl);

            string mark = v.MinusOneFeasible ? "✓" : "✗";
            float wm = W(mark, FontRole.Body, 700, L2Font, 0), mx = _xr - wm;
            T(mark, FontRole.Body, 700, L2Font, 0, v.MinusOneFeasible ? GlanceTheme.MarkerBlue : GlanceTheme.Label, mx, bl);

            // "vale a pena?" (PRD §6.2): only with the ✓ and both numbers; it goes where it fits and nowhere else
            if (v.MinusOneFeasible && v.GainS >= 0 && v.CostS >= 0)
            {
                n = Cat(buf, 0, "ganha ");
                n += Count(v.GainS, buf[n..]);
                n = Cat(buf, n, " s · custa ~");
                n += Count(v.CostS, buf[n..]);
                n = Cat(buf, n, " s");
                float w = W(buf[..n], FontRole.Body, 400, L2NoteFont, 0), nx = mx - NoteMinGap * k - w;
                if (nx >= x + NoteMinGap * k)
                    T(buf[..n], FontRole.Body, 400, L2NoteFont, 0, GlanceTheme.Secondary, nx, bl);
            }
        }

        /// <summary>The saving percent as the red complement: −8 → "−8%", +3 → "+3%", 0 → "0%".</summary>
        static int Signed(int pct, Span<char> dest)
        {
            int n = 0;
            if (pct > 0) dest[n++] = '+';
            return n + NumberFormat.Percent(pct, dest[n..]);
        }

        // ---- L3 · JANELA and PRÓX ----

        readonly void Window(in RaceView v, float top)
        {
            float k = _k;
            Span<char> win = stackalloc char[40], next = stackalloc char[24];

            int nw;
            if (v.WindowOpen)
            {
                nw = Cat(win, 0, "ABERTA");
                if (v.WindowClosesIn >= 0)
                {
                    nw = Cat(win, nw, " · fecha em ");
                    nw += Count(v.WindowClosesIn, win[nw..]);
                    nw = Cat(win, nw, " v");
                }
            }
            else if (v.WindowOpensIn >= 0 && v.WindowClosesIn >= 0)
            {
                nw = Tilde(v.IsEstimate, win, 0);
                nw += Count(v.WindowOpensIn, win[nw..]);
                nw = Cat(win, nw, "–");
                nw += Count(v.WindowClosesIn, win[nw..]);
                nw = Cat(win, nw, " v");
            }
            else nw = Cat(win, 0, "—");

            int nn;
            if (v.Next == NextFill.Full) nn = Cat(next, 0, "CHEIO");
            else if (v.Next == NextFill.Liters && v.NextLiters >= 0)
            {
                nn = Tilde(v.IsEstimate, next, 0);
                nn += Count(v.NextLiters, next[nn..]);
                nn = Cat(next, nn, " L");
            }
            else nn = Cat(next, 0, "—");

            // one size unless the line overflows (a long "ABERTA · fecha em 999 v" next to a big splash): then both shrink alike
            float wl = W("JANELA", FontRole.Label, 600, LabelFont, LabelSpacing) + LabelGap * k;
            float wp = W("PRÓX:", FontRole.Label, 600, LabelFont, LabelSpacing) + LabelGap * k;
            float values = W(win[..nw], FontRole.Value, 400, L3Font, 0) + W(next[..nn], FontRole.Value, 600, L3Font, 0);
            float room = _xr - _xl - wl - wp - NoteMinGap * k;
            float f = values <= room ? 1 : Math.Max(0.5f, room / values);

            float bl = top + Asc(FontRole.Value, L3Font);
            float x = _xl;
            x += T("JANELA", FontRole.Label, 600, LabelFont, LabelSpacing, GlanceTheme.Label, x, bl) + LabelGap * k;
            T(win[..nw], FontRole.Value, 400, L3Font * f, 0, GlanceTheme.Secondary, x, bl);

            float wn = W(next[..nn], FontRole.Value, 600, L3Font * f, 0);
            float nx = _xr - wn;
            T("PRÓX:", FontRole.Label, 600, LabelFont, LabelSpacing, GlanceTheme.Label, nx - wp, bl);
            T(next[..nn], FontRole.Value, 600, L3Font * f, 0, GlanceTheme.Text, nx, bl);
        }

        // ---- L4 · STINTS ----

        readonly void Stints(in RaceView v, float top)
        {
            float k = _k, bl = top + Asc(FontRole.Value, L4Font);
            Span<char> buf = stackalloc char[64];
            int count = Math.Min((int)v.StintCount, 4), n = 0;
            for (int i = 0; i < count; i++)
            {
                float s = i switch { 0 => v.Stint0, 1 => v.Stint1, 2 => v.Stint2, _ => v.Stint3 };
                if (i > 0) n = Cat(buf, n, " · ");
                n += NumberFormat.Fixed(s, 2, buf[n..]);
            }
            if (count == 0) n = Cat(buf, 0, "—");
            else if (v.LastIsCurrent && n < buf.Length) n = Put('*', buf, n);

            float x = _xl;
            x += T("STINTS", FontRole.Label, 600, LabelFont, LabelSpacing, GlanceTheme.Label, x, bl) + LabelGap * k;
            T(buf[..n], FontRole.Value, 400, L4Font, 0, GlanceTheme.Secondary, x, bl);
        }
    }
}
