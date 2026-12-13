using System.Reflection;
using System.Runtime.InteropServices;
using ProjectZ.WpfCompatibility;
using ProjectZ.WpfCompatibility.Controls;
using ProjectZ.WpfCompatibility.Media;

// Run with --layered-soak on a Windows desktop with a DirectX 12 device.
internal sealed class LayeredWindowSoak : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        var window = new Window
        {
            AllowsTransparency = true, WindowStyle = WindowStyle.None,
            Width = 320, Height = 192, ShowActivated = false, ShowInTaskbar = false,
            Title = "Project-Z layered presentation test"
        };
        MainWindow = window;
        var cells = new Canvas();
        for (int i = 0; i < 80; i++)
        {
            var text = new TextBlock { Text = $"#{i}", FontSize = 12, Foreground = Brushes.White };
            Canvas.SetLeft(text, i % 8 * 40);
            Canvas.SetTop(text, i / 8 * 18);
            cells.Children.Add(text);
        }
        window.Content = cells;
        window.Show();
        Dispatcher.BeginInvoke(new Action(() =>
        {
            const BindingFlags fields = BindingFlags.NonPublic | BindingFlags.Instance;
            var surface = (NativeWindowSurface)typeof(Window).GetField("surface", fields)!.GetValue(window)!;
            var renderer = (IntPtr)typeof(NativeWindowSurface).GetField("rendererHandle", fields)!.GetValue(surface)!;
            // Exceed the DX12 per-frame descriptor budget many times across
            // frames. A readback alone does not retire the native frame.
            const int count = 1200;
            int start = surface.FrameCount;
            for (int i = 0; i < count; i++) surface.RenderFrame();
            if (surface.FrameCount - start != count) throw new InvalidOperationException("Dropped layered frames.");
            if (renderer == surface.Handle || IsWindowVisible(renderer) || !IsWindowVisible(surface.Handle))
                throw new InvalidOperationException("Only the layered presentation window should be visible.");
            var pixels = surface.CaptureFrame();
            if (!pixels.Any(p => p.A == 0) || pixels.Count(p => p.A > 128) < 500)
                throw new InvalidOperationException("Expected a transparent frame with visible text.");
            Console.WriteLine($"PASS {count} layered frames with transparent background, visible text and hidden renderer");
            Shutdown(0);
        }));
    }

    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr handle);
}
