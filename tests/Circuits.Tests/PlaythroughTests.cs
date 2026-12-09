using System.Text;
using Xunit;

namespace Circuits.Tests;

// One test per level: plays the level the way a student would, and writes a Markdown
// walkthrough with an SVG schematic after every step to docs/playthrough/.
public class PlaythroughTests
{
    sealed record Step(string Text, Action<LevelState> Act);

    static Step Place(string text, int slot, Kind kind) => new(text, lv =>
    {
        Assert.Null(lv.Slots[slot].Part);
        Assert.True(lv.Tools[kind] > 0);
        lv.Slots[slot].Part = new Part(kind);
        lv.Tools[kind]--;
    });

    static Step Remove(string text, int slot) => new(text, lv =>
    {
        var part = lv.Slots[slot].Part!;
        lv.Slots[slot].Part = null;
        lv.Tools[part.Kind]++;
    });

    static Step Tap(string text, int slot) => new(text, lv => lv.Slots[slot].Part!.Tap());

    static Step Wire(string text, int a, int b) => new(text, lv => lv.Wires.Add(new Wire(a, b)));

    // Draws a wire the way the player does, so wires crossing a dot are split at it.
    static Step Draw(string text, int a, int b) => new(text, lv => lv.ToggleWire(a, b));

    static Step Unwire(string text, int a, int b) => new(text, lv =>
        Assert.Equal(1, lv.Wires.RemoveAll(w => !w.Locked && ((w.A == a && w.B == b) || (w.A == b && w.B == a)))));

    static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Model.cs"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found");
    }

    static string Slug(int index) => $"level-{index + 1:00}";

    // Plays the steps; the level must be solved by the last step and not before.
    static void Play(int index, params Step[] steps)
    {
        var lv = Levels.All[index]();
        string root = Path.Combine(RepoRoot(), "docs", "playthrough");
        string imgDir = Path.Combine(root, Slug(index));
        if (Directory.Exists(imgDir)) Directory.Delete(imgDir, true);
        Directory.CreateDirectory(imgDir);

        var md = new StringBuilder();
        md.AppendLine($"# Level {index + 1}: {lv.Title}");
        md.AppendLine();
        md.AppendLine($"> {lv.Hint}");
        md.AppendLine();

        var res = Sim.Run(lv);
        Save(md, imgDir, Slug(index), 0, "Start", lv, res, SolvedState(lv, res));

        for (int i = 0; i < steps.Length; i++)
        {
            steps[i].Act(lv);
            res = Sim.Run(lv);
            bool solved = SolvedState(lv, res);
            Save(md, imgDir, Slug(index), i + 1, steps[i].Text, lv, res, solved);
            if (lv.Goal != null)
            {
                if (i < steps.Length - 1) Assert.False(solved, $"Level solved too early at step {i + 1}: {steps[i].Text}");
                else Assert.True(solved, $"Level not solved after the last step: {steps[i].Text}");
            }
        }

        File.WriteAllText(Path.Combine(root, Slug(index) + ".md"), md.ToString());
    }

    static bool SolvedState(LevelState lv, SimResult res) => lv.Goal?.Invoke(lv, res) ?? false;

    static void Save(StringBuilder md, string imgDir, string slug, int n, string text, LevelState lv, SimResult res, bool solved)
    {
        string file = $"step-{n}.svg";
        File.WriteAllText(Path.Combine(imgDir, file), SvgRenderer.Render(lv, res, n == 0 ? "Start" : $"Step {n}: {text}"));
        md.AppendLine(n == 0 ? "## Start" : $"## Step {n}: {text}");
        md.AppendLine();
        md.AppendLine($"![{text}]({slug}/{file})");
        md.AppendLine();
        if (res.Short) md.AppendLine("**Short circuit!** The battery is connected straight to itself.");
        if (solved) md.AppendLine("**Level solved!**");
        if (res.Short || solved) md.AppendLine();
    }

    [Fact]
    public void Level01_FirstCircuit() => Play(0,
        Place("Drag the battery into the left place", 0, Kind.Battery),
        Place("Drag the lamp into the right place – it lights up", 1, Kind.Lamp));

    [Fact]
    public void Level02_Wiring() => Play(1,
        Wire("Mistake: a wire across the battery", 0, 3),
        Unwire("Tap the wire to remove it", 0, 3),
        Wire("Connect the top dots", 0, 1),
        Wire("Connect the bottom dots – the circuit is closed", 2, 3));

    [Fact]
    public void Level03_Switch() => Play(2,
        Place("Put the switch into the gap – it starts open", 0, Kind.Switch),
        Tap("Tap the switch to close it", 0));

    [Fact]
    public void Level04_Meters() => Play(3,
        Place("Mistake: a voltmeter in series blocks the current", 0, Kind.Voltmeter),
        Remove("Take the voltmeter out", 0),
        Place("Mistake: an ammeter in parallel is a short circuit", 3, Kind.Ammeter),
        Remove("Take the ammeter out", 3),
        Place("Ammeter in series with the lamp", 0, Kind.Ammeter),
        Place("Voltmeter in parallel with the lamp", 3, Kind.Voltmeter));

    [Fact]
    public void Level05_SeriesLamps() => Play(4,
        Place("Place the first lamp", 1, Kind.Lamp),
        Place("Place the second lamp", 2, Kind.Lamp),
        Draw("Battery plus to the first lamp", 0, 1),
        Draw("First lamp to the second lamp", 4, 2),
        Draw("Second lamp back to the battery – both glow dimly", 5, 3));

    [Fact]
    public void Level06_ParallelLamps() => Play(5,
        Place("Place the first lamp", 1, Kind.Lamp),
        Place("Place the second lamp", 2, Kind.Lamp),
        Draw("Battery plus to the first lamp", 0, 1),
        Draw("Continue the top wire to the second lamp", 1, 2),
        Draw("Battery minus along the bottom to the second lamp", 3, 5),
        Draw("Join the bottom of the first lamp – both shine fully", 4, 5));

    [Fact]
    public void Level07_TwoBatteries() => Play(6,
        Place("Place the first battery", 2, Kind.Battery),
        Place("Place the second battery – they work against each other", 3, Kind.Battery),
        Tap("Flip the second battery: plus meets minus", 3));

    [Fact]
    public void Level08_Rheostat() => Play(7,
        Place("Place the rheostat – maximum resistance", 0, Kind.Rheostat),
        Tap("Tap: less resistance", 0),
        Tap("Tap again: the light meter enters the green zone", 0));

    [Fact]
    public void Level09_TwoSwitches() => Play(8,
        Place("Place switch 1", 1, Kind.Switch),
        Place("Place switch 2", 2, Kind.Switch),
        Tap("Close switch 1: only lamp 1 shines", 1));

    [Fact]
    public void Level10_ShortCircuit() => Play(9,
        Unwire("Tap the wire across the lamp to remove it", 5, 6));

    [Fact]
    public void Level11_MixedCircuit() => Play(10,
        Wire("Join the tops of lamps 2 and 3", 1, 2),
        Wire("Join the bottoms of lamps 2 and 3", 4, 5),
        Wire("Return to the battery – lamp 1 shines brightest", 3, 4));

    [Fact]
    public void Level12_Laboratory()
    {
        Play(11,
            Place("A battery on the left", 6, Kind.Battery),
            Place("A lamp on top", 0, Kind.Lamp),
            Place("A switch on the right", 7, Kind.Switch),
            Wire("A wire along the bottom closes the loop", 3, 4),
            Tap("Close the switch – the lamp shines", 7));

        // Free play has no goal, so check the physics directly.
        var lv = Levels.All[11]();
        lv.Slots[6].Part = new Part(Kind.Battery);
        lv.Slots[0].Part = new Part(Kind.Lamp);
        lv.Slots[7].Part = new Part(Kind.Switch) { Closed = true };
        lv.Wires.Add(new Wire(3, 4));
        var res = Sim.Run(lv);
        Assert.False(res.Short);
        Assert.True(res.Brightness[0] > 0.5);
    }

    [Fact]
    public void Physics_SeriesIsDimmerThanParallel()
    {
        var series = Levels.All[4]();
        foreach (var s in new[] { 1, 2 }) series.Slots[s].Part = new Part(Kind.Lamp);
        foreach (var (a, b) in new[] { (0, 1), (4, 2), (5, 3) }) series.ToggleWire(a, b);
        var parallel = Levels.All[5]();
        foreach (var s in new[] { 1, 2 }) parallel.Slots[s].Part = new Part(Kind.Lamp);
        foreach (var (a, b) in new[] { (0, 1), (1, 2), (3, 5), (4, 5) }) parallel.ToggleWire(a, b);
        Assert.True(Sim.Run(series).Lux < Sim.Run(parallel).Lux / 2);
    }

    [Fact]
    public void WireAcrossIntermediateDot_ConnectsIt()
    {
        var lv = Levels.All[11]();
        lv.ToggleWire(0, 2);
        Assert.Equal(2, lv.Wires.Count);
        lv.ToggleWire(0, 2);
        Assert.Empty(lv.Wires);
    }

    [Fact]
    public void WriteIndex()
    {
        var sb = new StringBuilder("# Level playthroughs\n\nGenerated by `dotnet test`. Each page solves one level step by step.\n\n");
        for (int i = 0; i < Levels.All.Length; i++)
            sb.AppendLine($"{i + 1}. [{Levels.All[i]().Title}](playthrough/{Slug(i)}.md)");
        string docs = Path.Combine(RepoRoot(), "docs");
        Directory.CreateDirectory(docs);
        File.WriteAllText(Path.Combine(docs, "PLAYTHROUGH.md"), sb.ToString());
    }
}
