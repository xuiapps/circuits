using System.Globalization;
using System.Text;

namespace Circuits.Tests;

// Draws a level state as a textbook-style SVG schematic.
public static class SvgRenderer
{
    const double U = 56, Pad = 20;
    static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    public static string Render(LevelState lv, SimResult r, string caption)
    {
        double w = lv.W * U + 2 * Pad, h = lv.H * U + 2 * Pad + 70;
        var sb = new StringBuilder();
        sb.AppendLine($"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {F(w)} {F(h)}\" width=\"{F(w)}\" height=\"{F(h)}\" font-family=\"sans-serif\">");
        sb.AppendLine($"<rect width=\"100%\" height=\"100%\" fill=\"#fbfdff\"/>");
        sb.AppendLine("<g stroke=\"#d6e6f5\" stroke-width=\"1\">");
        for (double x = 0; x <= w; x += 24) sb.AppendLine($"<line x1=\"{F(x)}\" y1=\"0\" x2=\"{F(x)}\" y2=\"{F(h)}\"/>");
        for (double y = 0; y <= h; y += 24) sb.AppendLine($"<line x1=\"0\" y1=\"{F(y)}\" x2=\"{F(w)}\" y2=\"{F(y)}\"/>");
        sb.AppendLine("</g>");

        (double X, double Y) N(int i) => (Pad + lv.Nodes[i].X * U, Pad + lv.Nodes[i].Y * U);
        sb.AppendLine("<g stroke=\"#1b2a3a\" stroke-width=\"2.5\" fill=\"none\" stroke-linecap=\"round\" stroke-linejoin=\"round\">");
        foreach (var wire in lv.Wires)
        {
            var (ax, ay) = N(wire.A); var (bx, by) = N(wire.B);
            string pts = Math.Abs(ax - bx) > 1 && Math.Abs(ay - by) > 1 ? wire.VFirst ? $"{F(ax)},{F(ay)} {F(ax)},{F(by)} {F(bx)},{F(by)}" : $"{F(ax)},{F(ay)} {F(bx)},{F(ay)} {F(bx)},{F(by)}" : $"{F(ax)},{F(ay)} {F(bx)},{F(by)}";
            sb.AppendLine($"<polyline points=\"{pts}\"/>");
        }
        sb.AppendLine("</g>");

        for (int i = 0; i < lv.Slots.Count; i++) Slot(sb, lv, r, i, N);

        var degree = new int[lv.Nodes.Count];
        foreach (var wire in lv.Wires) { degree[wire.A]++; degree[wire.B]++; }
        foreach (var s in lv.Slots) { degree[s.A]++; degree[s.B]++; }
        for (int i = 0; i < lv.Nodes.Count; i++)
        {
            var (x, y) = N(i);
            sb.AppendLine($"<circle cx=\"{F(x)}\" cy=\"{F(y)}\" r=\"{(degree[i] > 2 ? 5 : 3.5)}\" fill=\"#1b2a3a\"/>");
        }

        double ty = Pad + lv.H * U + 26;
        if (r.Short) sb.AppendLine($"<text x=\"{F(w / 2)}\" y=\"{F(Pad + 8)}\" text-anchor=\"middle\" font-size=\"18\" fill=\"#d64545\" font-weight=\"bold\">Short circuit!</text>");
        if (lv.HasGauge) Gauge(sb, lv, r, w - 90, ty + 8);
        sb.AppendLine($"<text x=\"{F(Pad)}\" y=\"{F(ty)}\" font-size=\"15\" fill=\"#1b2a3a\">{System.Security.SecurityElement.Escape(caption)}</text>");
        sb.AppendLine("</svg>");
        return sb.ToString();
    }

    static void Gauge(StringBuilder sb, LevelState lv, SimResult r, double cx, double cy)
    {
        const double max = 1.6, rad = 32;
        (double, double) At(double v) { double a = Math.PI + Math.PI * Math.Clamp(v / max, 0, 1); return (cx + rad * Math.Cos(a), cy + rad * Math.Sin(a)); }
        var s0 = At(0); var s1 = At(max); var b0 = At(lv.BandLo); var b1 = At(lv.BandHi); var n = At(r.Lux);
        sb.AppendLine($"<path d=\"M{F(s0.Item1)},{F(s0.Item2)} A{rad},{rad} 0 0 1 {F(s1.Item1)},{F(s1.Item2)}\" stroke=\"#e3e9ef\" stroke-width=\"9\" fill=\"none\"/>");
        sb.AppendLine($"<path d=\"M{F(b0.Item1)},{F(b0.Item2)} A{rad},{rad} 0 0 1 {F(b1.Item1)},{F(b1.Item2)}\" stroke=\"#2e9e5b\" stroke-width=\"9\" fill=\"none\"/>");
        sb.AppendLine($"<line x1=\"{F(cx)}\" y1=\"{F(cy)}\" x2=\"{F(n.Item1)}\" y2=\"{F(n.Item2)}\" stroke=\"#1b2a3a\" stroke-width=\"3\" stroke-linecap=\"round\"/>");
        sb.AppendLine($"<text x=\"{F(cx)}\" y=\"{F(cy + 16)}\" text-anchor=\"middle\" font-size=\"12\" fill=\"#7b8b9b\">light meter</text>");
    }

    static void Slot(StringBuilder sb, LevelState lv, SimResult r, int index, Func<int, (double X, double Y)> N)
    {
        var s = lv.Slots[index];
        var (ax, ay) = N(s.A); var (bx, by) = N(s.B);
        double len = Math.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay));
        double dx = (bx - ax) / len, dy = (by - ay) / len, nx = -dy, ny = dx;
        double cx = (ax + bx) / 2, cy = (ay + by) / 2;
        string T(double x, double y) => $"{F(cx + dx * x * U + nx * y * U)},{F(cy + dy * x * U + ny * y * U)}";
        double X(double x, double y) => cx + dx * x * U + nx * y * U;
        double Y(double x, double y) => cy + dy * x * U + ny * y * U;

        if (s.Part is not { } p)
        {
            sb.AppendLine($"<line x1=\"{F(ax)}\" y1=\"{F(ay)}\" x2=\"{F(bx)}\" y2=\"{F(by)}\" stroke=\"#b8c7d6\" stroke-width=\"2\" stroke-dasharray=\"5 5\"/>");
            sb.AppendLine($"<polygon points=\"{T(-0.8, -0.45)} {T(0.8, -0.45)} {T(0.8, 0.45)} {T(-0.8, 0.45)}\" fill=\"#f0f5fa\" stroke=\"#8da3b8\" stroke-width=\"2\" stroke-dasharray=\"6 4\"/>");
            return;
        }

        double h = p.Kind switch { Kind.Battery => 0.2, Kind.Lamp => 0.7, Kind.Switch => 0.8, Kind.Resistor or Kind.Rheostat => 0.9, _ => 0.7 };
        string ink = r.Short && p.Kind == Kind.Battery ? "#d64545" : "#1b2a3a";
        sb.AppendLine($"<g stroke=\"{ink}\" stroke-width=\"2.5\" fill=\"none\" stroke-linecap=\"round\">");
        sb.AppendLine($"<line x1=\"{F(ax)}\" y1=\"{F(ay)}\" x2=\"{F(X(-h, 0))}\" y2=\"{F(Y(-h, 0))}\"/>");
        sb.AppendLine($"<line x1=\"{F(X(h, 0))}\" y1=\"{F(Y(h, 0))}\" x2=\"{F(bx)}\" y2=\"{F(by)}\"/>");
        switch (p.Kind)
        {
            case Kind.Battery:
            {
                double sg = p.Flipped ? -1 : 1;
                sb.AppendLine($"<polyline points=\"{T(-0.2 * sg, -0.6)} {T(-0.2 * sg, 0.6)}\"/>");
                sb.AppendLine($"<polyline points=\"{T(0.2 * sg, -0.32)} {T(0.2 * sg, 0.32)}\" stroke-width=\"6\"/>");
                sb.AppendLine("</g>");
                sb.AppendLine($"<text x=\"{F(X(-0.2 * sg, 0.95))}\" y=\"{F(Y(-0.2 * sg, 0.95) + 5)}\" text-anchor=\"middle\" font-size=\"16\" fill=\"{ink}\">+</text>");
                sb.AppendLine($"<text x=\"{F(X(0.2 * sg, 0.95))}\" y=\"{F(Y(0.2 * sg, 0.95) + 5)}\" text-anchor=\"middle\" font-size=\"16\" fill=\"{ink}\">&#8211;</text>");
                break;
            }
            case Kind.Lamp:
            {
                double b = Math.Min(r.Brightness[index], 1.5);
                if (b > 0.03)
                {
                    sb.AppendLine($"<circle cx=\"{F(cx)}\" cy=\"{F(cy)}\" r=\"{F(U * (0.75 + 0.55 * b))}\" fill=\"#ffe050\" fill-opacity=\"{F(Math.Min(1, b) * 0.45)}\" stroke=\"none\"/>");
                    for (int i = 0; i < 8; i++)
                    {
                        double a = i * Math.PI / 4 + Math.PI / 8, r0 = U * 0.9, r1 = U * (0.85 + 0.45 * b);
                        sb.AppendLine($"<line x1=\"{F(cx + r0 * Math.Cos(a))}\" y1=\"{F(cy + r0 * Math.Sin(a))}\" x2=\"{F(cx + r1 * Math.Cos(a))}\" y2=\"{F(cy + r1 * Math.Sin(a))}\" stroke=\"#f0aa14\" stroke-opacity=\"{F(Math.Min(1, b))}\"/>");
                    }
                }
                string fill = b > 0.03 ? "#ffe866" : "#ffffff";
                double k = 0.495 * U;
                sb.AppendLine($"<circle cx=\"{F(cx)}\" cy=\"{F(cy)}\" r=\"{F(0.7 * U)}\" fill=\"{fill}\"/>");
                sb.AppendLine($"<line x1=\"{F(cx - k)}\" y1=\"{F(cy - k)}\" x2=\"{F(cx + k)}\" y2=\"{F(cy + k)}\"/><line x1=\"{F(cx - k)}\" y1=\"{F(cy + k)}\" x2=\"{F(cx + k)}\" y2=\"{F(cy - k)}\"/>");
                sb.AppendLine("</g>");
                break;
            }
            case Kind.Switch:
                sb.AppendLine($"<circle cx=\"{F(X(-0.8, 0))}\" cy=\"{F(Y(-0.8, 0))}\" r=\"4\" fill=\"{ink}\"/><circle cx=\"{F(X(0.8, 0))}\" cy=\"{F(Y(0.8, 0))}\" r=\"4\" fill=\"{ink}\"/>");
                sb.AppendLine(p.Closed
                    ? $"<polyline points=\"{T(-0.8, 0)} {T(0.8, 0)}\"/>"
                    : $"<polyline points=\"{T(-0.8, 0)} {T(0.6, -0.6)}\"/>");
                sb.AppendLine("</g>");
                break;
            case Kind.Resistor:
            case Kind.Rheostat:
                sb.AppendLine($"<polygon points=\"{T(-0.9, -0.32)} {T(0.9, -0.32)} {T(0.9, 0.32)} {T(-0.9, 0.32)}\" fill=\"#ffffff\"/>");
                if (p.Kind == Kind.Rheostat)
                {
                    double sx = -0.6 + 0.4 * p.Step;
                    sb.AppendLine($"<polyline points=\"{T(sx - 0.45, -1.0)} {T(sx, -0.4)}\"/><polyline points=\"{T(sx - 0.28, -0.46)} {T(sx, -0.4)} {T(sx - 0.08, -0.68)}\"/>");
                }
                sb.AppendLine("</g>");
                break;
            default:
            {
                bool amp = p.Kind == Kind.Ammeter;
                double f = Math.Clamp(amp ? Math.Abs(r.Flow[index]) / 1.5 : Math.Abs(r.Volt[index]) / 6, 0, 1);
                double pvx = cx, pvy = cy + 0.22 * U, rr = 0.5 * U, ang = Math.PI * (1.15 + 0.7 * f);
                sb.AppendLine($"<circle cx=\"{F(cx)}\" cy=\"{F(cy)}\" r=\"{F(0.7 * U)}\" fill=\"#ffffff\"/>");
                sb.AppendLine($"<line x1=\"{F(pvx)}\" y1=\"{F(pvy)}\" x2=\"{F(pvx + (rr + 3) * Math.Cos(ang))}\" y2=\"{F(pvy + (rr + 3) * Math.Sin(ang))}\" stroke=\"#d64545\" stroke-width=\"2\"/>");
                sb.AppendLine("</g>");
                sb.AppendLine($"<text x=\"{F(cx)}\" y=\"{F(cy + 0.35 * U + 5)}\" text-anchor=\"middle\" font-size=\"16\" fill=\"{ink}\">{(amp ? "A" : "V")}</text>");
                break;
            }
        }
        if (s.Label != null)
        {
            bool horizontal = Math.Abs(dx) > Math.Abs(dy);
            sb.AppendLine(horizontal
                ? $"<text x=\"{F(cx)}\" y=\"{F(cy - U + 5)}\" text-anchor=\"middle\" font-size=\"13\" fill=\"#7b8b9b\">{s.Label}</text>"
                : $"<text x=\"{F(cx + U)}\" y=\"{F(cy + 5)}\" font-size=\"13\" fill=\"#7b8b9b\">{s.Label}</text>");
        }
    }
}
