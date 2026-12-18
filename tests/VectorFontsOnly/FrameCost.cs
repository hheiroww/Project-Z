using System.Diagnostics;
using Microsoft.Xna.Framework;
using ProjectZ.Shared.Content;
using ProjectZ.Shared.Drawing;
using ProjectZ.Shared.Drawing.UI;

internal static class FrameCost
{
    private sealed class Probe : SceneElement
    {
        public Probe(Probe? parent = null) => Parent = parent;
        public bool Hit(int x, int y) => ContainsPoint(new Point(x, y));
        protected override void Draw(GameTime gameTime) { }
    }

    internal static void Verify(VectorFont font, Action<bool, string> require)
    {
        var isEcho = typeof(SceneManager).GetMethod("IsResizeEcho",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!
            .CreateDelegate<Func<Point, Point, Point, Point, bool>>();
        var client = new Point(1296, 736);
        var buffer = new Point(1280, 720);
        require(isEcho(client, buffer, client, buffer) &&
            !isEcho(new Point(1312, 752), buffer, client, buffer) &&
            !isEcho(client, new Point(1272, 712), client, buffer),
            "post-reset client notifications are ignored until client or backbuffer dimensions change");

        var root = new Probe();
        var child = new Probe(root) { Rectangle = new Rectangle(10, 10, 40, 20) };
        require(child.Hit(15, 15) && !child.Hit(50, 15), "plain hit testing respects rectangle bounds");
        root.RenderRotation = 90;
        child.RenderRotation = 90;
        child.RenderRotationCenter = new Vector2(10, 10);
        require(child.Hit(-15, 5) && !child.Hit(15, 15), "inverse rotations run from parent to child");
        root.RenderRotation = child.RenderRotation = 0;

        const string label = "Settings and display quality";
        var aligned = font.Measure(label, true);
        var ideal = font.Measure(label, false);
        Measure("cached label measurement", i =>
            font.Measure(label, i % 2 == 0) == (i % 2 == 0 ? aligned : ideal), require);
        Measure("unrotated hit test", i => child.Hit(10 + i % 40, 15), require);

        for (int i = 0; i < 1100; ++i)
        {
            font.Measure(i.ToString(), i % 2 == 0);
            if (font.Measure(label, true) != aligned) throw new InvalidOperationException("Corrupt cached layout");
        }
        require(font.Measure(label, false) == ideal, "evicting cold labels preserves both layout modes");
    }

    private static void Measure(string name, Func<int, bool> operation, Action<bool, string> require)
    {
        for (int i = 0; i < 10_000; ++i) operation(i);
        const int count = 100_000;
        long start = Stopwatch.GetTimestamp();
        long before = GC.GetAllocatedBytesForCurrentThread();
        int successes = 0;
        for (int i = 0; i < count; ++i)
            if (operation(i)) ++successes;
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        var elapsed = Stopwatch.GetElapsedTime(start);
        Console.WriteLine($"{name}, {count} calls, {allocated:N0} bytes, {elapsed.TotalMilliseconds:F2} ms");
        require(successes == count, name + " preserves results");
        require(allocated <= 1024, name + " avoids steady-state allocation per call");
    }
}
