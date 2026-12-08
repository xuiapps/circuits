using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Core.UI.Input;
using NFloat = System.Runtime.InteropServices.NFloat;

namespace Circuits;

public sealed class GameView : View
{
    static readonly Kind[] ToolOrder = Enum.GetValues<Kind>();
    static readonly Color Paper = new(0xFBFDFFFF), Grid = new(0xD6E6F5FF), Ink = new(0x1B2A3AFF), Muted = new(0x7B8B9BFF);
    static readonly Color Accent = new(0x2E7BD6FF), Good = new(0x2E9E5BFF), Bad = new(0xD64545FF), Panel = new(0xEAF2FAFF);

    enum Mode { None, Tool, Part, Wire, Pending }

    int levelIndex;
    LevelState lv = Levels.All[0]();
    SimResult res = new();
    bool won;
    readonly bool[] solved = new bool[Levels.All.Length];

    // Layout, recomputed on every render and pointer event.
    Rect prevBtn, nextBtn, resetBtn, bannerBtn, gaugeRect, worldRect, toolRect;
    double scale, ox, oy;
    readonly List<(Kind Kind, Rect Cell)> toolCells = new();
    double hintTop, hintHeight;

    Mode mode;
    int? pointer;
    Point startPos, curPos;
    Kind dragKind;
    Part? dragPart;
    int wireFrom = -1, pendingSlot = -1, pendingWire = -1;

    public GameView() => LoadLevel(0);

    static Point P(double x, double y) => new((NFloat)x, (NFloat)y);
    static double D(NFloat v) => (double)v;
    static Rect R(double x, double y, double w, double h) => new((NFloat)x, (NFloat)y, (NFloat)w, (NFloat)h);
    static bool In(Rect r, Point p) => D(p.X) >= D(r.X) && D(p.X) <= D(r.X) + D(r.Width) && D(p.Y) >= D(r.Y) && D(p.Y) <= D(r.Y) + D(r.Height);

    static string Name(Kind k) => k switch
    {
        Kind.Battery => "Battery", Kind.Lamp => "Lamp", Kind.Switch => "Switch", Kind.Rheostat => "Rheostat",
        Kind.Resistor => "Resistor", Kind.Ammeter => "Ammeter", _ => "Voltmeter",
    };

    void LoadLevel(int index)
    {
        levelIndex = Math.Clamp(index, 0, Levels.All.Length - 1);
        lv = Levels.All[levelIndex]();
        won = false;
        mode = Mode.None;
        Recalc();
    }

    void Recalc()
    {
        res = Sim.Run(lv);
        if (!won && lv.Goal is { } goal && goal(lv, res))
        {
            won = true;
            solved[levelIndex] = true;
        }
        InvalidateRender();
    }

    // ---------- layout ----------

    void ComputeLayout()
    {
        double fx = D(Frame.X), fy = D(Frame.Y), fw = D(Frame.Width), fh = D(Frame.Height);
        const double m = 8, btn = 40;
        prevBtn = R(fx + m, fy + m, btn, btn);
        nextBtn = R(fx + fw - m - btn, fy + m, btn, btn);
        resetBtn = R(fx + fw - 2 * m - 2 * btn, fy + m, btn, btn);

        hintTop = fy + m + btn + 4;
        hintHeight = fw < 560 ? 80 : 56;

        double gw = Math.Min(150, fw * 0.36);
        gaugeRect = lv.HasGauge ? R(fx + fw - m - gw, hintTop, gw, hintHeight) : R(0, 0, 0, 0);
        double bw = 120;
        bannerBtn = R(fx + fw - m - bw - 6, hintTop + (hintHeight - 36) / 2, bw, 36);

        toolCells.Clear();
        var kinds = ToolOrder.Where(k => lv.Tools.GetValueOrDefault(k) > 0).ToList();
        double cellMin = 78;
        int perRow = Math.Max(1, (int)((fw - 2 * m) / cellMin));
        int rows = Math.Max(1, (int)Math.Ceiling(kinds.Count / (double)perRow));
        double rowH = 76, toolH = rows * rowH + 12;
        toolRect = R(fx, fy + fh - toolH, fw, toolH);
        int cols = Math.Min(perRow, Math.Max(1, kinds.Count));
        double cellW = Math.Min(120, (fw - 2 * m) / cols);
        for (int i = 0; i < kinds.Count; i++)
        {
            int row = i / perRow, col = i % perRow;
            int inRow = Math.Min(perRow, kinds.Count - row * perRow);
            double startX = fx + (fw - inRow * cellW) / 2;
            toolCells.Add((kinds[i], R(startX + col * cellW, D(toolRect.Y) + 6 + row * rowH, cellW, rowH)));
        }

        double wy = hintTop + hintHeight + 4;
        worldRect = R(fx, wy, fw, Math.Max(40, D(toolRect.Y) - wy - 4));
        double minX = lv.Nodes.Min(n => n.X) - 1.3, maxX = lv.Nodes.Max(n => n.X) + 1.3;
        double minY = lv.Nodes.Min(n => n.Y) - 1.3, maxY = lv.Nodes.Max(n => n.Y) + 1.3;
        scale = Math.Min(90, Math.Min(D(worldRect.Width) / (maxX - minX), D(worldRect.Height) / (maxY - minY)));
        ox = D(worldRect.X) + (D(worldRect.Width) - (maxX - minX) * scale) / 2 - minX * scale;
        oy = D(worldRect.Y) + (D(worldRect.Height) - (maxY - minY) * scale) / 2 - minY * scale;
    }

    Point NodePos(int i) => P(ox + lv.Nodes[i].X * scale, oy + lv.Nodes[i].Y * scale);
    Point SlotCenter(Slot s)
    {
        var a = NodePos(s.A); var b = NodePos(s.B);
        return P((D(a.X) + D(b.X)) / 2, (D(a.Y) + D(b.Y)) / 2);
    }

    static double Dist(Point a, Point b) => Math.Sqrt(Math.Pow(D(a.X) - D(b.X), 2) + Math.Pow(D(a.Y) - D(b.Y), 2));

    List<Point> WirePath(Wire w)
    {
        var a = NodePos(w.A); var b = NodePos(w.B);
        var pts = new List<Point> { a };
        if (Math.Abs(D(a.X) - D(b.X)) > 0.5 && Math.Abs(D(a.Y) - D(b.Y)) > 0.5) pts.Add(P(D(b.X), D(a.Y)));
        pts.Add(b);
        return pts;
    }

    static double SegDist(Point p, Point a, Point b)
    {
        double px = D(p.X), py = D(p.Y), ax = D(a.X), ay = D(a.Y), bx = D(b.X), by = D(b.Y);
        double dx = bx - ax, dy = by - ay, len2 = dx * dx + dy * dy;
        double t = len2 == 0 ? 0 : Math.Clamp(((px - ax) * dx + (py - ay) * dy) / len2, 0, 1);
        return Math.Sqrt(Math.Pow(px - (ax + t * dx), 2) + Math.Pow(py - (ay + t * dy), 2));
    }

    int NodeAt(Point p)
    {
        double r = Math.Max(0.5 * scale, 22);
        int best = -1; double bd = r;
        for (int i = 0; i < lv.Nodes.Count; i++)
        {
            double d = Dist(p, NodePos(i));
            if (d < bd) { bd = d; best = i; }
        }
        return best;
    }

    int PartAt(Point p)
    {
        double r = Math.Max(0.9 * scale, 26);
        for (int i = 0; i < lv.Slots.Count; i++)
            if (lv.Slots[i].Part != null && Dist(p, SlotCenter(lv.Slots[i])) < r) return i;
        return -1;
    }

    int FreeSlotAt(Point p)
    {
        double r = Math.Max(1.3 * scale, 36);
        int best = -1; double bd = r;
        for (int i = 0; i < lv.Slots.Count; i++)
        {
            var s = lv.Slots[i];
            if (s.Part != null || s.Locked) continue;
            double d = Dist(p, SlotCenter(s));
            if (d < bd) { bd = d; best = i; }
        }
        return best;
    }

    int WireAt(Point p)
    {
        for (int i = 0; i < lv.Wires.Count; i++)
        {
            if (lv.Wires[i].Locked) continue;
            var path = WirePath(lv.Wires[i]);
            for (int k = 0; k + 1 < path.Count; k++)
                if (SegDist(p, path[k], path[k + 1]) < Math.Max(12, 0.2 * scale)) return i;
        }
        return -1;
    }

    // ---------- input ----------

    public override void OnPointerEvent(ref PointerEventRef e, EventPhase phase)
    {
        if (phase != EventPhase.Bubble) return;
        ComputeLayout();
        var pos = e.State.Position;

        if (e.Type == PointerEventType.Down && pointer is null)
        {
            if (HandleHud(pos)) return;
            pointer = e.PointerId;
            startPos = curPos = pos;
            mode = Mode.None;

            foreach (var (kind, cell) in toolCells)
                if (In(cell, pos) && lv.Tools[kind] > 0) { mode = Mode.Tool; dragKind = kind; break; }
            if (mode == Mode.None && In(worldRect, pos))
            {
                int slot = PartAt(pos), node;
                if (slot >= 0) { mode = Mode.Pending; pendingSlot = slot; pendingWire = -1; }
                else if ((node = NodeAt(pos)) >= 0) { mode = Mode.Wire; wireFrom = node; }
                else if ((pendingWire = WireAt(pos)) >= 0) { mode = Mode.Pending; pendingSlot = -1; }
            }
            if (mode == Mode.None) { pointer = null; return; }
            CapturePointer(e.PointerId, PointerGestures.Drag);
            InvalidateRender();
            return;
        }

        if (pointer != e.PointerId) return;

        if (e.Type == PointerEventType.Move)
        {
            curPos = pos;
            if (mode == Mode.Pending && pendingSlot >= 0 && !lv.Slots[pendingSlot].Locked && Dist(pos, startPos) > 8)
            {
                dragPart = lv.Slots[pendingSlot].Part;
                lv.Slots[pendingSlot].Part = null;
                mode = Mode.Part;
                Recalc();
            }
            InvalidateRender();
        }
        else if (e.Type is PointerEventType.Up or PointerEventType.Cancel or PointerEventType.LostCapture)
        {
            curPos = pos;
            if (e.Type == PointerEventType.Up) Finish();
            else CancelDrag();
            mode = Mode.None;
            var id = pointer.Value;
            pointer = null;
            ReleasePointer(id);
            Recalc();
        }
    }

    bool HandleHud(Point pos)
    {
        if (In(prevBtn, pos)) { if (levelIndex > 0) LoadLevel(levelIndex - 1); return true; }
        if (In(nextBtn, pos)) { if (levelIndex < Levels.All.Length - 1) LoadLevel(levelIndex + 1); return true; }
        if (In(resetBtn, pos)) { LoadLevel(levelIndex); return true; }
        if (won && levelIndex < Levels.All.Length - 1 && In(bannerBtn, pos)) { LoadLevel(levelIndex + 1); return true; }
        return false;
    }

    void Finish()
    {
        switch (mode)
        {
            case Mode.Tool:
            {
                int slot = FreeSlotAt(curPos);
                if (slot >= 0)
                {
                    lv.Slots[slot].Part = new Part(dragKind);
                    lv.Tools[dragKind]--;
                }
                break;
            }
            case Mode.Part when dragPart != null:
            {
                int slot = FreeSlotAt(curPos);
                if (slot >= 0) lv.Slots[slot].Part = dragPart;
                else lv.Tools[dragPart.Kind] = lv.Tools.GetValueOrDefault(dragPart.Kind) + 1;
                dragPart = null;
                break;
            }
            case Mode.Wire:
            {
                int to = NodeAt(curPos);
                if (to >= 0 && to != wireFrom) ToggleWire(wireFrom, to);
                break;
            }
            case Mode.Pending:
                if (pendingSlot >= 0) lv.Slots[pendingSlot].Part!.Tap();
                else if (pendingWire >= 0) lv.Wires.RemoveAt(pendingWire);
                break;
        }
    }

    void CancelDrag()
    {
        if (mode == Mode.Part && dragPart != null)
        {
            lv.Tools[dragPart.Kind] = lv.Tools.GetValueOrDefault(dragPart.Kind) + 1;
            dragPart = null;
        }
    }

    void ToggleWire(int a, int b)
    {
        int i = lv.Wires.FindIndex(w => (w.A == a && w.B == b) || (w.A == b && w.B == a));
        if (i < 0) lv.Wires.Add(new Wire(a, b));
        else if (!lv.Wires[i].Locked) lv.Wires.RemoveAt(i);
    }

    protected override void OnDeactivate()
    {
        if (pointer is int id) { CancelDrag(); mode = Mode.None; pointer = null; ReleasePointer(id); }
        base.OnDeactivate();
    }

    // ---------- rendering ----------

    protected override void RenderCore(IContext g)
    {
        ComputeLayout();
        g.Save();
        try
        {
            DrawBackground(g);
            DrawWorld(g);
            DrawHud(g);
            DrawToolbox(g);
            DrawDragGhost(g);
        }
        finally { g.Restore(); }
    }

    void Text(IContext g, string s, double x, double y, double size, Color c, TextAlign align = TextAlign.Center, bool bold = false)
    {
        g.SetFill(c);
        g.SetFont(new Font((NFloat)size, "Inter"));
        g.TextAlign = align;
        g.TextBaseline = TextBaseline.Middle;
        g.FillText(s, P(x, y));
    }

    void Line(IContext g, Point a, Point b)
    {
        g.BeginPath(); g.MoveTo(a); g.LineTo(b); g.Stroke();
    }

    void Circle(IContext g, double x, double y, double r)
    {
        g.BeginPath(); g.Arc(P(x, y), (NFloat)r, 0, NFloat.Pi * 2); 
    }

    void DrawBackground(IContext g)
    {
        g.SetFill(Paper);
        g.FillRect(Frame);
        g.SetStroke(Grid);
        g.LineWidth = 1;
        const double step = 24;
        double fx = D(Frame.X), fy = D(Frame.Y), fw = D(Frame.Width), fh = D(Frame.Height);
        g.BeginPath();
        for (double x = fx; x <= fx + fw; x += step) { g.MoveTo(P(x, fy)); g.LineTo(P(x, fy + fh)); }
        for (double y = fy; y <= fy + fh; y += step) { g.MoveTo(P(fx, y)); g.LineTo(P(fx + fw, y)); }
        g.Stroke();
    }

    void DrawHud(IContext g)
    {
        double fx = D(Frame.X), fw = D(Frame.Width);
        DrawButton(g, prevBtn, "‹", levelIndex > 0);
        DrawButton(g, resetBtn, "↺", true);
        DrawButton(g, nextBtn, "›", levelIndex < Levels.All.Length - 1);
        string title = $"{levelIndex + 1}. {lv.Title}" + (solved[levelIndex] ? " ✓" : "");
        double mid = (D(prevBtn.X) + D(prevBtn.Width) + D(resetBtn.X)) / 2;
        Text(g, title, mid, D(prevBtn.Y) + 18, fw < 420 ? 15 : 20, Ink);
        // level dots
        double dotsY = D(prevBtn.Y) + 38, dx = 10;
        double total = Levels.All.Length * dx;
        for (int i = 0; i < Levels.All.Length; i++)
        {
            g.SetFill(i == levelIndex ? Accent : solved[i] ? Good : Grid);
            Circle(g, mid - total / 2 + i * dx + dx / 2, dotsY, 3); g.Fill();
        }

        double hintX = fx + 12;
        double hintW = fw - 24 - (lv.HasGauge ? D(gaugeRect.Width) + 8 : 0);
        if (won)
        {
            g.SetFill(new Color(0xDFF5E8FF));
            g.BeginPath(); g.RoundRect(R(fx + 8, hintTop, fw - 16, hintHeight), 10); g.Fill();
            g.SetStroke(Good); g.LineWidth = 2;
            g.BeginPath(); g.RoundRect(R(fx + 8, hintTop, fw - 16, hintHeight), 10); g.Stroke();
            Text(g, "Well done! Level solved ✓", hintX + 6, hintTop + hintHeight / 2 - (levelIndex < Levels.All.Length - 1 ? 0 : 0), 18, Good, TextAlign.Left);
            if (levelIndex < Levels.All.Length - 1)
            {
                g.SetFill(Good);
                g.BeginPath(); g.RoundRect(bannerBtn, 10); g.Fill();
                Text(g, "Next ›", D(bannerBtn.X) + D(bannerBtn.Width) / 2, D(bannerBtn.Y) + D(bannerBtn.Height) / 2, 16, Colors.White);
            }
        }
        else
        {
            DrawWrapped(g, lv.Hint, hintX, hintTop + 4, hintW, 15, Ink);
            if (lv.HasGauge) DrawGauge(g);
        }
        if (won && lv.HasGauge) { /* gauge hidden by banner */ }
    }

    void DrawButton(IContext g, Rect r, string label, bool enabled)
    {
        g.SetFill(enabled ? Panel : new Color(0xF3F6F9FF));
        g.BeginPath(); g.RoundRect(r, 10); g.Fill();
        g.SetStroke(enabled ? Accent : Grid); g.LineWidth = (NFloat)1.5;
        g.BeginPath(); g.RoundRect(r, 10); g.Stroke();
        Text(g, label, D(r.X) + D(r.Width) / 2, D(r.Y) + D(r.Height) / 2 - 2, 26, enabled ? Accent : Muted);
    }

    void DrawWrapped(IContext g, string text, double x, double y, double width, double size, Color c)
    {
        g.SetFont(new Font((NFloat)size, "Inter"));
        var words = text.Split(' ');
        string line = "";
        double ly = y + size * 0.7;
        foreach (var w in words)
        {
            string test = line.Length == 0 ? w : line + " " + w;
            if (line.Length > 0 && D(g.MeasureText(test).Size.Width) > width)
            {
                Text(g, line, x, ly, size, c, TextAlign.Left);
                g.SetFont(new Font((NFloat)size, "Inter"));
                ly += size * 1.3;
                line = w;
            }
            else line = test;
        }
        if (line.Length > 0) Text(g, line, x, ly, size, c, TextAlign.Left);
    }

    void DrawGauge(IContext g)
    {
        double gx = D(gaugeRect.X), gy = D(gaugeRect.Y), gw = D(gaugeRect.Width), gh = D(gaugeRect.Height);
        double r = Math.Min(gw / 2 - 6, gh - 22), cx = gx + gw / 2, cy = gy + r + 8;
        const double max = 1.6;
        g.LineCap = LineCap.Butt;
        g.LineWidth = 10;
        g.SetStroke(new Color(0xE3E9EFFF));
        g.BeginPath(); g.Arc(P(cx, cy), (NFloat)r, NFloat.Pi, NFloat.Pi * 2); g.Stroke();
        g.SetStroke(Good);
        g.BeginPath();
        g.Arc(P(cx, cy), (NFloat)r, (NFloat)(Math.PI + Math.PI * lv.BandLo / max), (NFloat)(Math.PI + Math.PI * Math.Min(lv.BandHi, max) / max));
        g.Stroke();
        double f = Math.Clamp(res.Lux / max, 0, 1), ang = Math.PI + Math.PI * f;
        g.LineWidth = 3; g.SetStroke(Ink); g.LineCap = LineCap.Round;
        Line(g, P(cx, cy), P(cx + (r - 4) * Math.Cos(ang), cy + (r - 4) * Math.Sin(ang)));
        g.SetFill(Ink); Circle(g, cx, cy, 5); g.Fill();
        Text(g, "light meter", cx, cy + 14, 12, Muted);
    }

    void DrawToolbox(IContext g)
    {
        g.SetFill(Panel);
        g.FillRect(toolRect);
        g.SetStroke(Accent); g.LineWidth = (NFloat)1.5;
        Line(g, P(D(toolRect.X), D(toolRect.Y)), P(D(toolRect.X) + D(toolRect.Width), D(toolRect.Y)));
        if (toolCells.Count == 0)
        {
            string msg = lv.Tools.Count == 0 && lv.Slots.All(s => s.Part != null || s.Locked) ? "No parts here – just wires." : "The toolbox is empty.";
            Text(g, msg, D(toolRect.X) + D(toolRect.Width) / 2, D(toolRect.Y) + D(toolRect.Height) / 2, 15, Muted);
            return;
        }
        foreach (var (kind, cell) in toolCells)
        {
            double cx = D(cell.X) + D(cell.Width) / 2, cy = D(cell.Y) + 28;
            DrawBody(g, new Part(kind) { Step = 3 }, 0, 20, cx, cy, 1, 0, 0, Ink);
            Text(g, Name(kind), cx, D(cell.Y) + 60, 12, Ink);
            int n = lv.Tools[kind];
            if (n > 1)
            {
                g.SetFill(Accent); Circle(g, cx + 30, D(cell.Y) + 10, 9); g.Fill();
                Text(g, "×" + n, cx + 30, D(cell.Y) + 10, 11, Colors.White);
            }
        }
    }

    void DrawDragGhost(IContext g)
    {
        if (pointer is null) return;
        double u = Math.Max(24, scale * 0.9);
        if (mode == Mode.Tool)
            DrawBody(g, new Part(dragKind), 0, u, D(curPos.X), D(curPos.Y) - 24, 1, 0, 0, Accent);
        else if (mode == Mode.Part && dragPart != null)
            DrawBody(g, dragPart, 0, u, D(curPos.X), D(curPos.Y) - 24, 1, 0, 0, Accent);
    }

    void DrawWorld(IContext g)
    {
        g.LineCap = LineCap.Round;
        g.LineJoin = LineJoin.Round;
        double lw = Math.Max(2, scale * 0.045);
        g.LineWidth = (NFloat)lw;
        g.SetStroke(Ink);
        foreach (var w in lv.Wires)
        {
            var path = WirePath(w);
            g.BeginPath(); g.MoveTo(path[0]);
            for (int i = 1; i < path.Count; i++) g.LineTo(path[i]);
            g.Stroke();
        }

        int hover = pointer != null && (mode is Mode.Tool or Mode.Part) ? FreeSlotAt(curPos) : -1;
        for (int i = 0; i < lv.Slots.Count; i++) DrawSlot(g, lv.Slots[i], i, i == hover);

        var degree = new int[lv.Nodes.Count];
        foreach (var w in lv.Wires) { degree[w.A]++; degree[w.B]++; }
        foreach (var s in lv.Slots) { degree[s.A]++; degree[s.B]++; }
        int target = mode == Mode.Wire && pointer != null ? NodeAt(curPos) : -1;
        for (int i = 0; i < lv.Nodes.Count; i++)
        {
            var p = NodePos(i);
            bool active = i == wireFrom && mode == Mode.Wire && pointer != null;
            g.SetFill(active || i == target ? Accent : Ink);
            Circle(g, D(p.X), D(p.Y), degree[i] > 2 || active || i == target ? Math.Max(5, scale * 0.11) : Math.Max(3.5, scale * 0.08));
            g.Fill();
        }

        if (mode == Mode.Wire && pointer != null)
        {
            g.SetStroke(Accent); g.LineWidth = (NFloat)lw;
            Line(g, NodePos(wireFrom), curPos);
        }

        if (res.Short)
        {
            Text(g, "Short circuit!", D(worldRect.X) + D(worldRect.Width) / 2, D(worldRect.Y) + 16, 20, Bad);
        }
    }

    void DrawSlot(IContext g, Slot s, int index, bool hover)
    {
        var a = NodePos(s.A); var b = NodePos(s.B);
        double ax = D(a.X), ay = D(a.Y), bx = D(b.X), by = D(b.Y);
        double len = Math.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay));
        double dx = (bx - ax) / len, dy = (by - ay) / len;
        double cx = (ax + bx) / 2, cy = (ay + by) / 2;
        double u = scale;

        if (s.Part is not { } part)
        {
            g.SetStroke(new Color(0xB8C7D6FF)); g.LineWidth = 2;
            g.SetLineDash(new NFloat[] { 5, 5 });
            Line(g, a, b);
            g.SetLineDash(ReadOnlySpan<NFloat>.Empty);
            // dashed placeholder box
            double hw = 0.8 * u, hh = 0.45 * u;
            var pts = new[] { (-hw, -hh), (hw, -hh), (hw, hh), (-hw, hh) };
            g.SetFill(hover ? new Color(0xD5F0DFFF) : new Color(0xF0F5FAFF));
            g.BeginPath();
            for (int i = 0; i < 4; i++)
            {
                var p = P(cx + dx * pts[i].Item1 - dy * pts[i].Item2, cy + dy * pts[i].Item1 + dx * pts[i].Item2);
                if (i == 0) g.MoveTo(p); else g.LineTo(p);
            }
            g.ClosePath(); g.Fill();
            g.SetStroke(hover ? Good : new Color(0x8DA3B8FF)); g.LineWidth = hover ? 3 : 2;
            g.SetLineDash(new NFloat[] { 6, 4 });
            g.BeginPath();
            for (int i = 0; i < 4; i++)
            {
                var p = P(cx + dx * pts[i].Item1 - dy * pts[i].Item2, cy + dy * pts[i].Item1 + dx * pts[i].Item2);
                if (i == 0) g.MoveTo(p); else g.LineTo(p);
            }
            g.ClosePath(); g.Stroke();
            g.SetLineDash(ReadOnlySpan<NFloat>.Empty);
            return;
        }

        double h = BodyHalf(part.Kind) * u;
        g.SetStroke(res.Short && part.Kind == Kind.Battery ? Bad : Ink);
        g.LineWidth = (NFloat)Math.Max(2, u * 0.045);
        Line(g, a, P(cx - dx * h, cy - dy * h));
        Line(g, P(cx + dx * h, cy + dy * h), b);
        DrawBody(g, part, index, u, cx, cy, dx, dy, index, Ink);

        if (s.Label != null)
        {
            if (Math.Abs(dx) > Math.Abs(dy)) Text(g, s.Label, cx, cy - 1.0 * u, 14, Muted);
            else Text(g, s.Label, cx + 1.0 * u, cy, 14, Muted, TextAlign.Left);
        }
    }

    static double BodyHalf(Kind k) => k switch
    {
        Kind.Battery => 0.2, Kind.Lamp => 0.7, Kind.Switch => 0.8, Kind.Resistor or Kind.Rheostat => 0.9, _ => 0.7,
    };

    // Draws a textbook symbol centred at (cx, cy) with axis (dx, dy). Slot index is used to read simulation results.
    void DrawBody(IContext g, Part part, int slotIndex, double u, double cx, double cy, double dx, double dy, int resultSlot, Color ink)
    {
        bool live = resultSlot >= 0 && slotIndex >= 0 && ReferenceEquals(slotIndex < lv.Slots.Count ? lv.Slots[slotIndex].Part : null, part);
        double nx = -dy, ny = dx;
        Point T(double x, double y) => P(cx + dx * x * u + nx * y * u, cy + dy * x * u + ny * y * u);
        double lw = Math.Max(2, u * 0.045);
        g.SetStroke(res.Short && part.Kind == Kind.Battery && live ? Bad : ink);
        g.LineWidth = (NFloat)lw;
        g.LineCap = LineCap.Round;

        switch (part.Kind)
        {
            case Kind.Battery:
            {
                double s = part.Flipped ? -1 : 1;
                Line(g, T(-0.2 * s, -0.6), T(-0.2 * s, 0.6));
                g.LineWidth = (NFloat)(lw * 2.4);
                Line(g, T(0.2 * s, -0.32), T(0.2 * s, 0.32));
                g.LineWidth = (NFloat)lw;
                Text(g, "+", D(T(-0.2 * s, 0.95).X), D(T(-0.2 * s, 0.95).Y), Math.Max(12, u * 0.45), ink);
                Text(g, "−", D(T(0.2 * s, 0.95).X), D(T(0.2 * s, 0.95).Y), Math.Max(12, u * 0.45), ink);
                break;
            }
            case Kind.Lamp:
            {
                double b = live ? res.Brightness[slotIndex] : 0;
                double glow = Math.Min(b, 1.5);
                if (glow > 0.03)
                {
                    g.SetFill(new Color((byte)255, (byte)224, (byte)80, (byte)(Math.Min(1, glow) * 110)));
                    Circle(g, cx, cy, u * (0.75 + 0.55 * glow)); g.Fill();
                    g.SetStroke(new Color((byte)240, (byte)170, (byte)20, (byte)(Math.Min(1, glow) * 255)));
                    g.LineWidth = (NFloat)Math.Max(2, u * 0.05 + 1);
                    for (int i = 0; i < 8; i++)
                    {
                        double a = i * Math.PI / 4 + Math.PI / 8, r0 = u * (0.85 + 0.3 * glow * 0.3), r1 = u * (0.85 + 0.45 * glow);
                        Line(g, P(cx + r0 * Math.Cos(a), cy + r0 * Math.Sin(a)), P(cx + r1 * Math.Cos(a), cy + r1 * Math.Sin(a)));
                    }
                    g.SetStroke(ink); g.LineWidth = (NFloat)lw;
                }
                g.SetFill(glow > 0.03
                    ? new Color((byte)255, (byte)(255 - Math.Min(1, glow) * 40), (byte)(255 - Math.Min(1, glow) * 190), 255)
                    : Colors.White);
                Circle(g, cx, cy, 0.7 * u); g.Fill();
                Circle(g, cx, cy, 0.7 * u); g.Stroke();
                double k = 0.495 * u;
                Line(g, P(cx - k, cy - k), P(cx + k, cy + k));
                Line(g, P(cx - k, cy + k), P(cx + k, cy - k));
                break;
            }
            case Kind.Switch:
            {
                g.SetFill(ink);
                foreach (var x in new[] { -0.8, 0.8 }) { var c = T(x, 0); Circle(g, D(c.X), D(c.Y), Math.Max(3, u * 0.09)); g.Fill(); }
                if (part.Closed) Line(g, T(-0.8, 0), T(0.8, 0));
                else Line(g, T(-0.8, 0), T(0.6, -0.6));
                break;
            }
            case Kind.Resistor:
            case Kind.Rheostat:
            {
                g.SetFill(Colors.White);
                g.BeginPath();
                g.MoveTo(T(-0.9, -0.32)); g.LineTo(T(0.9, -0.32)); g.LineTo(T(0.9, 0.32)); g.LineTo(T(-0.9, 0.32)); g.ClosePath();
                g.Fill();
                g.BeginPath();
                g.MoveTo(T(-0.9, -0.32)); g.LineTo(T(0.9, -0.32)); g.LineTo(T(0.9, 0.32)); g.LineTo(T(-0.9, 0.32)); g.ClosePath();
                g.Stroke();
                if (part.Kind == Kind.Rheostat)
                {
                    double sx = -0.6 + 0.4 * part.Step;
                    Line(g, T(sx - 0.45, -1.0), T(sx, -0.4));
                    Line(g, T(sx, -0.4), T(sx - 0.28, -0.46));
                    Line(g, T(sx, -0.4), T(sx - 0.08, -0.68));
                }
                break;
            }
            default:
            {
                bool amp = part.Kind == Kind.Ammeter;
                g.SetFill(Colors.White);
                Circle(g, cx, cy, 0.7 * u); g.Fill();
                Circle(g, cx, cy, 0.7 * u); g.Stroke();
                double pvx = cx, pvy = cy + 0.22 * u, rr = 0.5 * u;
                g.LineWidth = (NFloat)Math.Max(1, lw * 0.6);
                g.SetStroke(Muted);
                g.BeginPath(); g.Arc(P(pvx, pvy), (NFloat)rr, (NFloat)(Math.PI * 1.15), (NFloat)(Math.PI * 1.85)); g.Stroke();
                double f = 0;
                if (live) f = amp ? Math.Abs(res.Flow[slotIndex]) / 1.5 : Math.Abs(res.Volt[slotIndex]) / 6;
                f = Math.Clamp(f, 0, 1);
                double ang = Math.PI * (1.15 + 0.7 * f);
                g.SetStroke(Bad); g.LineWidth = (NFloat)Math.Max(1.5, lw * 0.8);
                Line(g, P(pvx, pvy), P(pvx + (rr + 0.05 * u) * Math.Cos(ang), pvy + (rr + 0.05 * u) * Math.Sin(ang)));
                Text(g, amp ? "A" : "V", cx, cy + 0.35 * u, Math.Max(12, u * 0.5), ink);
                break;
            }
        }
    }
}
