namespace Circuits;

public enum Kind { Battery, Lamp, Switch, Rheostat, Resistor, Ammeter, Voltmeter }

public sealed class Part
{
    public Kind Kind;
    public bool Flipped;
    public bool Closed;
    public int Step = 3;
    public Part(Kind kind) => Kind = kind;

    // What happens when the player taps the part.
    public void Tap()
    {
        switch (Kind)
        {
            case Kind.Switch: Closed = !Closed; break;
            case Kind.Battery: Flipped = !Flipped; break;
            case Kind.Rheostat: Step = (Step + Sim.RheostatSteps.Length - 1) % Sim.RheostatSteps.Length; break;
        }
    }
}

public sealed class Slot
{
    public int A, B;
    public Part? Part;
    public bool Locked;
    public string? Label;
    public Slot(int a, int b, Part? part = null, bool locked = false) { A = a; B = b; Part = part; Locked = locked; }
}

public sealed class Wire
{
    public int A, B;
    public bool Locked;
    public bool VFirst; // L-shaped wires go vertically first
    public Wire(int a, int b, bool locked = false) { A = a; B = b; Locked = locked; }
}

public sealed class LevelState
{
    public string Title = "";
    public string Hint = "";
    public double W = 10, H = 6;
    public List<(double X, double Y)> Nodes = new();
    public List<Slot> Slots = new();
    public List<Wire> Wires = new();
    public Dictionary<Kind, int> Tools = new();
    public int[] LuxSlots = Array.Empty<int>();
    public bool HasGauge;
    public double BandLo, BandHi;
    public Func<LevelState, SimResult, bool>? Goal;

    public int Node(double x, double y) { Nodes.Add((x, y)); return Nodes.Count - 1; }

    // A wire drawn across intermediate dots is connected to them, so it is split into one
    // wire per hop. L-shaped wires use the corner that touches the fewest other dots.
    // Toggling removes the hops when they are all present.
    public void ToggleWire(int a, int b)
    {
        const double eps = 1e-6;
        var (ax, ay) = Nodes[a]; var (bx, by) = Nodes[b];
        bool straight = Math.Abs(ax - bx) < eps || Math.Abs(ay - by) < eps;
        var routes = straight
            ? new[] { (Cx: ax, Cy: ay, V: false) }
            : new[] { (Cx: bx, Cy: ay, V: false), (Cx: ax, Cy: by, V: true) };

        // Nodes on the segment p-q other than a and b, ordered from p.
        List<int> OnSegment(double px, double py, double qx, double qy)
        {
            double dx = qx - px, dy = qy - py, len2 = dx * dx + dy * dy;
            var found = new List<(int I, double T)>();
            if (len2 < eps) return new();
            for (int i = 0; i < Nodes.Count; i++)
            {
                if (i == a || i == b) continue;
                double t = ((Nodes[i].X - px) * dx + (Nodes[i].Y - py) * dy) / len2;
                double ex = px + t * dx - Nodes[i].X, ey = py + t * dy - Nodes[i].Y;
                if (ex * ex + ey * ey < eps && t > eps && t < 1 - eps) found.Add((i, t));
            }
            return found.OrderBy(f => f.T).Select(f => f.I).ToList();
        }

        List<int>? best = null;
        bool bestV = false;
        foreach (var r in routes)
        {
            var chain = new List<int> { a };
            if (straight) chain.AddRange(OnSegment(ax, ay, bx, by));
            else
            {
                chain.AddRange(OnSegment(ax, ay, r.Cx, r.Cy));
                chain.AddRange(CornerNode(r.Cx, r.Cy, a, b));
                chain.AddRange(OnSegment(r.Cx, r.Cy, bx, by));
            }
            chain.Add(b);
            if (best == null || chain.Count < best.Count) { best = chain; bestV = r.V; }
        }

        var hops = new List<(int A, int B)>();
        for (int i = 0; i + 1 < best!.Count; i++) hops.Add((best[i], best[i + 1]));
        int Find((int A, int B) h) => Wires.FindIndex(w => (w.A == h.A && w.B == h.B) || (w.A == h.B && w.B == h.A));
        if (hops.All(h => Find(h) >= 0))
        {
            foreach (var h in hops)
            {
                int i = Find(h);
                if (i >= 0 && !Wires[i].Locked) Wires.RemoveAt(i);
            }
        }
        else
        {
            foreach (var h in hops)
                if (Find(h) < 0) Wires.Add(new Wire(h.A, h.B) { VFirst = bestV });
        }
    }

    List<int> CornerNode(double x, double y, int a, int b)
    {
        for (int i = 0; i < Nodes.Count; i++)
            if (i != a && i != b && Math.Abs(Nodes[i].X - x) < 1e-6 && Math.Abs(Nodes[i].Y - y) < 1e-6) return new() { i };
        return new();
    }
}

public sealed class SimResult
{
    public double[] Brightness = Array.Empty<double>();
    public double[] Flow = Array.Empty<double>();
    public double[] Volt = Array.Empty<double>();
    public bool Short;
    public double Lux;
}

public static class Sim
{
    public const double Emf = 3, BatteryR = 0.2, LampR = 3, ResistorR = 2;
    public static readonly double[] RheostatSteps = { 0.2, 1.5, 3, 6 };
    const double RatedCurrent = Emf / (LampR + BatteryR);

    static double Conductance(Part p) => p.Kind switch
    {
        Kind.Battery => 1 / BatteryR,
        Kind.Lamp => 1 / LampR,
        Kind.Resistor => 1 / ResistorR,
        Kind.Rheostat => 1 / RheostatSteps[p.Step],
        Kind.Switch => p.Closed ? 1000 : 1e-9,
        Kind.Ammeter => 1000,
        _ => 1e-6,
    };

    public static SimResult Run(LevelState lv)
    {
        int n = lv.Nodes.Count;
        var parent = Enumerable.Range(0, n).ToArray();
        int Find(int x) { while (parent[x] != x) x = parent[x] = parent[parent[x]]; return x; }
        foreach (var w in lv.Wires) parent[Find(w.A)] = Find(w.B);

        var index = new Dictionary<int, int>();
        int Id(int node) { int r = Find(node); if (!index.TryGetValue(r, out var i)) index[r] = i = index.Count; return i; }
        for (int i = 0; i < n; i++) Id(i);
        int m = index.Count;

        var g = new double[m, m + 1];
        for (int i = 0; i < m; i++) g[i, i] += 1e-9;

        foreach (var s in lv.Slots)
        {
            if (s.Part is not { } p) continue;
            int a = Id(s.A), b = Id(s.B);
            double c = Conductance(p);
            g[a, a] += c; g[b, b] += c; g[a, b] -= c; g[b, a] -= c;
            if (p.Kind == Kind.Battery)
            {
                int plus = p.Flipped ? b : a, minus = p.Flipped ? a : b;
                g[plus, m] += Emf * c;
                g[minus, m] -= Emf * c;
            }
        }

        // Node 0 is the reference; solve the remaining system.
        var v = new double[m];
        int k = m - 1;
        if (k > 0)
        {
            var mat = new double[k, k + 1];
            for (int i = 0; i < k; i++)
                for (int j = 0; j <= k; j++)
                    mat[i, j] = g[i + 1, j == k ? m : j + 1];
            for (int col = 0; col < k; col++)
            {
                int piv = col;
                for (int r = col + 1; r < k; r++) if (Math.Abs(mat[r, col]) > Math.Abs(mat[piv, col])) piv = r;
                if (piv != col)
                    for (int j = 0; j <= k; j++) (mat[col, j], mat[piv, j]) = (mat[piv, j], mat[col, j]);
                double d = mat[col, col];
                if (Math.Abs(d) < 1e-15) continue;
                for (int r = 0; r < k; r++)
                {
                    if (r == col) continue;
                    double f = mat[r, col] / d;
                    if (f == 0) continue;
                    for (int j = col; j <= k; j++) mat[r, j] -= f * mat[col, j];
                }
            }
            for (int i = 0; i < k; i++) v[i + 1] = Math.Abs(mat[i, i]) < 1e-15 ? 0 : mat[i, k] / mat[i, i];
        }

        var res = new SimResult
        {
            Brightness = new double[lv.Slots.Count],
            Flow = new double[lv.Slots.Count],
            Volt = new double[lv.Slots.Count],
        };
        for (int i = 0; i < lv.Slots.Count; i++)
        {
            var s = lv.Slots[i];
            if (s.Part is not { } p) continue;
            double va = v[Id(s.A)], vb = v[Id(s.B)];
            double c = Conductance(p);
            res.Volt[i] = va - vb;
            if (p.Kind == Kind.Battery)
            {
                double vp = p.Flipped ? vb : va, vn = p.Flipped ? va : vb;
                double cur = c * (Emf - (vp - vn));
                res.Flow[i] = cur;
                if (Math.Abs(cur) > 3) res.Short = true;
            }
            else
            {
                res.Flow[i] = c * (va - vb);
                if (p.Kind == Kind.Lamp)
                {
                    double r = res.Flow[i] / RatedCurrent;
                    res.Brightness[i] = r * r;
                }
            }
        }

        if (lv.LuxSlots.Length > 0)
        {
            double sum = 0;
            foreach (var i in lv.LuxSlots) sum += Math.Min(res.Brightness[i], 4);
            res.Lux = sum / lv.LuxSlots.Length;
        }
        return res;
    }
}
