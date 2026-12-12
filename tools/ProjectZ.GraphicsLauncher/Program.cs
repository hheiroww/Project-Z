using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace ProjectZ.GraphicsLauncher;

internal static partial class Program
{
    private const string BackendOverride = "PROJECTZ_GRAPHICS_BACKEND";

    public static int Main(string[] arguments)
    {
        try
        {
            var entryPoint = Path.GetFileName(Environment.ProcessPath)
                ?? throw new InvalidOperationException("The launcher executable path is unavailable.");
            var directX = Path.Combine(AppContext.BaseDirectory, "DirectX12", entryPoint);
            var vulkan = Path.Combine(AppContext.BaseDirectory, "Vulkan", entryPoint);
            var requested = Environment.GetEnvironmentVariable(BackendOverride);
            bool hasDirectX = File.Exists(directX);
            bool hasVulkan = File.Exists(vulkan);
            bool auto = string.IsNullOrEmpty(requested) || string.Equals(requested, "Auto", StringComparison.OrdinalIgnoreCase);
            var hardware = auto && hasVulkan ? WindowsGraphicsProbe.Capture() : GraphicsProbeResult.Empty;
            var selection = GraphicsBackendSelection.Select(requested, hasDirectX, hasVulkan, hardware);
            var start = new ProcessStartInfo
            {
                FileName = selection.Backend == GraphicsBackend.Vulkan ? vulkan : directX,
                WorkingDirectory = Environment.CurrentDirectory,
                UseShellExecute = false
            };
            foreach (var argument in arguments)
                start.ArgumentList.Add(argument);

            using var app = Process.Start(start)
                ?? throw new InvalidOperationException("Windows did not start the selected application.");
            app.WaitForExit();
            return app.ExitCode;
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or IOException or Win32Exception)
        {
            MessageBox(0, error.Message, "Project-Z graphics startup", 0x10);
            return 1;
        }
    }

    [LibraryImport("user32.dll", EntryPoint = "MessageBoxW", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int MessageBox(nint window, string message, string title, uint type);
}