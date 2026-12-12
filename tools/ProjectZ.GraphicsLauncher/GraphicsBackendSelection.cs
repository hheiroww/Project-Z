using System;
using System.Collections.Generic;

namespace ProjectZ.GraphicsLauncher;

internal enum GraphicsBackend
{
    DirectX12,
    Vulkan
}

internal readonly record struct DisplayAdapterId(uint VendorId, uint DeviceId)
{
    public bool IsAmd => VendorId == 0x1002;

    public override string ToString() => $"{VendorId:X4}:{DeviceId:X4}";
}

internal sealed record GraphicsProbeResult(
    DisplayAdapterId? PrimaryAdapter,
    IReadOnlyList<DisplayAdapterId> VulkanAdapters,
    DisplayAdapterId? DefaultVulkanAdapter)
{
    public static GraphicsProbeResult Empty { get; } = new(null, Array.Empty<DisplayAdapterId>(), null);
}

internal sealed record GraphicsBackendDecision(GraphicsBackend Backend, string Reason);

internal static class GraphicsBackendSelection
{
    public static GraphicsBackendDecision Select(
        string? requestedBackend, bool directX12Bundled, bool vulkanBundled, GraphicsProbeResult hardware)
    {
        if (string.Equals(requestedBackend, "DirectX12", StringComparison.OrdinalIgnoreCase))
            return Explicit(GraphicsBackend.DirectX12, directX12Bundled);

        if (string.Equals(requestedBackend, "Vulkan", StringComparison.OrdinalIgnoreCase))
            return Explicit(GraphicsBackend.Vulkan, vulkanBundled);

        if (!string.IsNullOrEmpty(requestedBackend) &&
            !string.Equals(requestedBackend, "Auto", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"Unknown graphics backend '{requestedBackend}'. Use Auto, DirectX12, or Vulkan.");
        }

        if (vulkanBundled && hardware.PrimaryAdapter is { IsAmd: true } amd &&
            hardware.DefaultVulkanAdapter == amd)
        {
            return new(GraphicsBackend.Vulkan, $"The primary AMD display adapter {amd} supports Vulkan.");
        }

        if (directX12Bundled)
        {
            string reason = hardware.PrimaryAdapter is { IsAmd: true } primary
                ? vulkanBundled
                    ? $"Automatic Vulkan selection requires primary AMD adapter {primary} to be the default Vulkan device with presentation support."
                    : "The Vulkan variant is unavailable."
                : "The primary display adapter did not qualify for the AMD Vulkan preference.";
            return new(GraphicsBackend.DirectX12, reason);
        }

        if (vulkanBundled && hardware.DefaultVulkanAdapter is not null)
            return new(GraphicsBackend.Vulkan, "Vulkan is the only bundled backend available for this hardware.");

        throw new InvalidOperationException("No usable graphics variant is available.");
    }

    private static GraphicsBackendDecision Explicit(GraphicsBackend backend, bool bundled)
    {
        if (!bundled)
            throw new InvalidOperationException($"The requested {backend} graphics variant is missing.");

        return new(backend, "Selected by explicit override.");
    }
}
