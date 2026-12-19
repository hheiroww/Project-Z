using ProjectZ.Displays;

int checks = 0;
void Check(bool ok, string title)
{
    if (!ok) throw new InvalidOperationException(title);
    Console.WriteLine("PASS " + title);
    checks++;
}
void Throws<T>(Action action, string title) where T : Exception
{
    try { action(); }
    catch (T) { Check(true, title); return; }
    throw new InvalidOperationException(title);
}

using var display = new VirtualMonitor(6, 4);
long a = 0, b = 0;
var preview = new byte[3 * 2 * 4];
Check(!display.TryCopyPreview(preview, 3, 2, ref a), "No preview until the first presentation");
var input = Enumerable.Repeat((byte)255, 6 * 4 * 4).ToArray();
var output = display.Present(input, 6, 4);
Check(output.SequenceEqual(input) && output != input, "Native pixels are exact and independently owned");
Array.Clear(input);
Check(display.TryCopyPreview(preview, 3, 2, ref a) && preview.All(x => x == 255),
    "A preview comes from the display, independent of the source");
Check(!display.TryCopyPreview(preview, 3, 2, ref a) && display.TryCopyPreview(preview, 3, 2, ref b),
    "Multiple readers track frames independently");
byte[] small = [1, 2, 3, 255, 4, 5, 6, 255, 7, 8, 9, 255, 10, 11, 12, 255];
Check(display.Present(small, 2, 2) == output, "Successive frames reuse the display allocation");
var expected = new byte[6 * 4 * 4];
for (int i = 3; i < expected.Length; i += 4) expected[i] = 255;
Array.Copy(small, 0, expected, (1 * 6 + 2) * 4, 8);
Array.Copy(small, 8, expected, (2 * 6 + 2) * 4, 8);
Check(output.SequenceEqual(expected), "A smaller frame is centered with fresh opaque black borders");
var wide = Enumerable.Repeat((byte)255, 12 * 4 * 4).ToArray();
display.Present(wide, 12, 4);
Check(output[0] == 0 && output[24] == 255 && output[48] == 255 && output[72] == 0,
    "Oversized content scales to fit its aspect ratio");
using var second = new VirtualMonitor(1, 1);
var sample = second.Present(small, 2, 2);
Check(sample.SequenceEqual(small.Skip(12)), "Nearest center sample keeps BGRA order");
Throws<ArgumentOutOfRangeException>(() => new VirtualMonitor(int.MaxValue, 1), "Reject overflow dimensions");
Throws<ArgumentException>(() => display.Present(new byte[1], 1, 1), "Reject truncated input");
Throws<ArgumentException>(() => display.Present(output, 6, 4), "Reject feedback into the borrowed buffer");
Throws<ArgumentException>(() => display.TryCopyPreview(output, 6, 4, ref a), "Reject preview into the borrowed buffer");
Throws<ArgumentException>(() => display.TryCopyPreview(preview, 4, 3, ref a), "Reject incomplete preview buffers");
display.Dispose();
display.Dispose();
Check(output.All(x => x == 0) && !display.TryCopyPreview(preview, 3, 2, ref b),
    "Dispose erases the borrowed display and stops previews");
Throws<ObjectDisposedException>(() => display.Present(small, 2, 2), "A closed display cannot be reopened");
Check(sample.SequenceEqual(small.Skip(12)), "Closing one display does not affect another");
Console.WriteLine($"{checks} virtual monitor checks passed.");
