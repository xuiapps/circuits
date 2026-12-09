namespace Circuits;

public static class Levels
{
    public static readonly Func<LevelState>[] All =
    {
        FirstCircuit, Wiring, Switch, Meters, Series, Parallel, TwoBatteries,
        Rheostat, TwoSwitches, ShortCircuit, Mixed, Lab,
    };

    static bool Lit(SimResult r, int slot, double min) => r.Brightness[slot] > min;
    static bool Has(LevelState lv, int slot, Kind kind) => lv.Slots[slot].Part?.Kind == kind;

    // Rectangle: battery on the left, lamp on the right.
    static LevelState FirstCircuit()
    {
        var lv = new LevelState
        {
            Title = "The first circuit",
            Hint = "Drag the battery and the lamp from the toolbox into the empty places. The lamp must light up.",
            W = 9, H = 6,
        };
        int a = lv.Node(2, 1.5), b = lv.Node(7, 1.5), c = lv.Node(7, 4.5), d = lv.Node(2, 4.5);
        lv.Slots.Add(new Slot(d, a));
        lv.Slots.Add(new Slot(b, c));
        lv.Wires.Add(new Wire(a, b, true));
        lv.Wires.Add(new Wire(c, d, true));
        lv.Tools[Kind.Battery] = 1;
        lv.Tools[Kind.Lamp] = 1;
        lv.Goal = (l, r) => !r.Short && Has(l, 0, Kind.Battery) && Lit(r, 1, 0.3);
        return lv;
    }

    static LevelState Wiring()
    {
        var lv = new LevelState
        {
            Title = "Connect with wires",
            Hint = "Drag from one dot to another to draw a wire. Tap a wire to remove it.",
            W = 9, H = 6,
        };
        int a = lv.Node(2, 1.5), b = lv.Node(7, 1.5), c = lv.Node(7, 4.5), d = lv.Node(2, 4.5);
        lv.Slots.Add(new Slot(d, a, new Part(Kind.Battery), true));
        lv.Slots.Add(new Slot(b, c, new Part(Kind.Lamp), true));
        lv.Goal = (l, r) => !r.Short && Lit(r, 1, 0.3);
        return lv;
    }

    // Top rail: switch slot, wire; right: lamp; left: battery.
    static LevelState Loop(string title, string hint, Kind? tool, out int a, out int b)
    {
        var lv = new LevelState { Title = title, Hint = hint, W = 9.5, H = 6 };
        a = lv.Node(1.5, 1.5);
        b = lv.Node(5, 1.5);
        int c = lv.Node(8, 1.5), d = lv.Node(8, 4.5), f = lv.Node(1.5, 4.5);
        lv.Slots.Add(new Slot(a, b));
        lv.Slots.Add(new Slot(c, d, new Part(Kind.Lamp), true));
        lv.Slots.Add(new Slot(f, a, new Part(Kind.Battery), true));
        lv.Wires.Add(new Wire(b, c, true));
        lv.Wires.Add(new Wire(d, f, true));
        if (tool is { } k) lv.Tools[k] = 1;
        return lv;
    }

    static LevelState Switch()
    {
        var lv = Loop("The switch", "Put the switch into the circuit and tap it to turn it on and off.", Kind.Switch, out _, out _);
        lv.Goal = (l, r) => !r.Short && Has(l, 0, Kind.Switch) && Lit(r, 1, 0.3);
        return lv;
    }

    static LevelState Meters()
    {
        var lv = new LevelState
        {
            Title = "Ammeter and voltmeter",
            Hint = "The ammeter goes in series, the voltmeter goes in parallel with the lamp. The needles show how much.",
            W = 11, H = 6,
        };
        int a = lv.Node(1.5, 1.5), b = lv.Node(4.5, 1.5), c = lv.Node(6.5, 1.5), g = lv.Node(9.5, 1.5);
        int f = lv.Node(1.5, 4.5), d = lv.Node(6.5, 4.5), h = lv.Node(9.5, 4.5);
        lv.Slots.Add(new Slot(a, b));
        lv.Slots.Add(new Slot(c, d, new Part(Kind.Lamp), true));
        lv.Slots.Add(new Slot(f, a, new Part(Kind.Battery), true));
        lv.Slots.Add(new Slot(g, h));
        lv.Wires.Add(new Wire(b, c, true));
        lv.Wires.Add(new Wire(c, g, true));
        lv.Wires.Add(new Wire(d, h, true));
        lv.Wires.Add(new Wire(d, f, true));
        lv.Tools[Kind.Ammeter] = 1;
        lv.Tools[Kind.Voltmeter] = 1;
        lv.Goal = (l, r) => !r.Short && Has(l, 0, Kind.Ammeter) && Has(l, 3, Kind.Voltmeter) && Lit(r, 1, 0.5);
        return lv;
    }

    static LevelState Ladder(string title, string hint, int lamps)
    {
        // Staggered lamps: series and parallel wiring never have to cross a dot by accident.
        var lv = new LevelState { Title = title, Hint = hint, W = 10, H = 7, HasGauge = true };
        int n1 = lv.Node(1.5, 1), n2 = lv.Node(5, 1), n3 = lv.Node(8.5, 3.25);
        int n4 = lv.Node(1.5, 5.5), n5 = lv.Node(5, 3.25), n6 = lv.Node(8.5, 5.5);
        lv.Slots.Add(new Slot(n4, n1, new Part(Kind.Battery), true));
        lv.Slots.Add(new Slot(n2, n5));
        lv.Slots.Add(new Slot(n3, n6));
        lv.Tools[Kind.Lamp] = lamps;
        lv.LuxSlots = new[] { 1, 2 };
        return lv;
    }

    static LevelState Series()
    {
        var lv = Ladder("Two lamps in series",
            "Connect the two lamps one after the other so the light meter stays in the green zone (dim light).", 2);
        lv.BandLo = 0.15; lv.BandHi = 0.45;
        lv.Goal = (l, r) => !r.Short && Lit(r, 1, 0.08) && Lit(r, 2, 0.08) && r.Lux >= l.BandLo && r.Lux <= l.BandHi;
        return lv;
    }

    static LevelState Parallel()
    {
        var lv = Ladder("Two lamps in parallel",
            "This time both lamps must shine at full power. How do you connect them?", 2);
        lv.BandLo = 0.7; lv.BandHi = 1.4;
        lv.Goal = (l, r) => !r.Short && Lit(r, 1, 0.6) && Lit(r, 2, 0.6) && r.Lux >= l.BandLo && r.Lux <= l.BandHi;
        return lv;
    }

    static LevelState TwoBatteries()
    {
        var lv = new LevelState
        {
            Title = "Two batteries",
            Hint = "Place both batteries. Tap a battery to flip it. Connect plus to minus!",
            W = 10, H = 6, HasGauge = true, BandLo = 0.7, BandHi = 1.4,
        };
        int a = lv.Node(2, 1.5), b = lv.Node(5, 1.5), c = lv.Node(8, 1.5);
        int d = lv.Node(8, 4.5), e = lv.Node(5, 4.5), f = lv.Node(2, 4.5);
        lv.Slots.Add(new Slot(a, b, new Part(Kind.Lamp), true));
        lv.Slots.Add(new Slot(b, c, new Part(Kind.Lamp), true));
        lv.Slots.Add(new Slot(d, e));
        lv.Slots.Add(new Slot(f, e));
        lv.Wires.Add(new Wire(c, d, true));
        lv.Wires.Add(new Wire(a, f, true));
        lv.Tools[Kind.Battery] = 2;
        lv.LuxSlots = new[] { 0, 1 };
        lv.Goal = (l, r) => !r.Short && Lit(r, 0, 0.6) && Lit(r, 1, 0.6) && r.Lux >= l.BandLo && r.Lux <= l.BandHi;
        return lv;
    }

    static LevelState Rheostat()
    {
        var lv = Loop("Rheostat", "Tap the rheostat to change the resistance. The light meter must be in the green zone.", Kind.Rheostat, out _, out _);
        lv.HasGauge = true;
        lv.LuxSlots = new[] { 1 };
        lv.BandLo = 0.3; lv.BandHi = 0.62;
        lv.Goal = (l, r) => !r.Short && Has(l, 0, Kind.Rheostat) && r.Lux >= l.BandLo && r.Lux <= l.BandHi;
        return lv;
    }

    static LevelState TwoSwitches()
    {
        var lv = new LevelState
        {
            Title = "Two switches",
            Hint = "Lamp 1 must shine while lamp 2 stays off. Switch 1 is shared by both lamps.",
            W = 10, H = 6,
        };
        int n1 = lv.Node(1.5, 1.5), n2 = lv.Node(5, 1.5), n3 = lv.Node(8.5, 1.5);
        int p1 = lv.Node(1.5, 4.5), p2 = lv.Node(5, 4.5), p3 = lv.Node(8.5, 4.5);
        lv.Slots.Add(new Slot(p1, n1, new Part(Kind.Battery), true));
        lv.Slots.Add(new Slot(n1, n2) { Label = "Switch 1" });
        lv.Slots.Add(new Slot(n2, n3) { Label = "Switch 2" });
        lv.Slots.Add(new Slot(n2, p2, new Part(Kind.Lamp), true) { Label = "Lamp 1" });
        lv.Slots.Add(new Slot(n3, p3, new Part(Kind.Lamp), true) { Label = "Lamp 2" });
        lv.Wires.Add(new Wire(p1, p2, true));
        lv.Wires.Add(new Wire(p2, p3, true));
        lv.Tools[Kind.Switch] = 2;
        lv.Goal = (l, r) => !r.Short && Has(l, 1, Kind.Switch) && Has(l, 2, Kind.Switch) && Lit(r, 3, 0.6) && r.Brightness[4] < 0.03;
        return lv;
    }

    static LevelState ShortCircuit()
    {
        var lv = new LevelState
        {
            Title = "Short circuit!",
            Hint = "Someone put a wire in the wrong place. Find it and tap it to remove it.",
            W = 11.5, H = 6,
        };
        int a = lv.Node(1.5, 1.5), b = lv.Node(5, 1.5), c = lv.Node(8, 1.5), d = lv.Node(8, 4.5), f = lv.Node(1.5, 4.5);
        int e = lv.Node(10.5, 1.5), g = lv.Node(10.5, 4.5);
        lv.Slots.Add(new Slot(a, b, new Part(Kind.Switch) { Closed = true }, true));
        lv.Slots.Add(new Slot(c, d, new Part(Kind.Lamp), true));
        lv.Slots.Add(new Slot(f, a, new Part(Kind.Battery), true));
        lv.Wires.Add(new Wire(b, c, true));
        lv.Wires.Add(new Wire(d, f, true));
        lv.Wires.Add(new Wire(c, e, true));
        lv.Wires.Add(new Wire(d, g, true));
        lv.Wires.Add(new Wire(e, g));
        lv.Goal = (l, r) => !r.Short && Lit(r, 1, 0.6);
        return lv;
    }

    static LevelState Mixed()
    {
        var lv = new LevelState
        {
            Title = "Mixed circuit",
            Hint = "Lamp 1 is on the main line. Connect lamps 2 and 3 in parallel with each other. Notice which one shines brightest!",
            W = 10, H = 6,
        };
        int n1 = lv.Node(1.5, 1.5), n2 = lv.Node(5, 1.5), n3 = lv.Node(8.5, 1.5);
        int p1 = lv.Node(1.5, 4.5), p2 = lv.Node(5, 4.5), p3 = lv.Node(8.5, 4.5);
        lv.Slots.Add(new Slot(p1, n1, new Part(Kind.Battery), true));
        lv.Slots.Add(new Slot(n1, n2, new Part(Kind.Lamp), true) { Label = "1" });
        lv.Slots.Add(new Slot(n2, p2, new Part(Kind.Lamp), true) { Label = "2" });
        lv.Slots.Add(new Slot(n3, p3, new Part(Kind.Lamp), true) { Label = "3" });
        lv.Goal = (l, r) => !r.Short && Lit(r, 2, 0.05) && Lit(r, 3, 0.05)
            && r.Brightness[1] > r.Brightness[2] * 1.5 && Math.Abs(r.Brightness[2] - r.Brightness[3]) < 0.03;
        return lv;
    }

    static LevelState Lab()
    {
        var lv = new LevelState
        {
            Title = "Laboratory",
            Hint = "Free play! Build any circuit you like and experiment.",
            W = 9, H = 9,
        };
        var id = new int[3, 3];
        for (int y = 0; y < 3; y++)
            for (int x = 0; x < 3; x++)
                id[y, x] = lv.Node(1.5 + 3 * x, 1.5 + 3 * y);
        for (int y = 0; y < 3; y++)
            for (int x = 0; x < 2; x++)
                lv.Slots.Add(new Slot(id[y, x], id[y, x + 1]));
        for (int y = 0; y < 2; y++)
            for (int x = 0; x < 3; x++)
                lv.Slots.Add(new Slot(id[y, x], id[y + 1, x]));
        lv.Tools[Kind.Battery] = 3;
        lv.Tools[Kind.Lamp] = 3;
        lv.Tools[Kind.Switch] = 2;
        lv.Tools[Kind.Rheostat] = 1;
        lv.Tools[Kind.Resistor] = 1;
        lv.Tools[Kind.Ammeter] = 1;
        lv.Tools[Kind.Voltmeter] = 1;
        return lv;
    }
}
