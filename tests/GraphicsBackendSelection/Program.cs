using ProjectZ.GraphicsLauncher;

var amd = new DisplayAdapterId(0x1002, 0x66AF);
var otherAmd = new DisplayAdapterId(0x1002, 0x1638);
var nvidia = new DisplayAdapterId(0x10DE, 0x1C82);
var intel = new DisplayAdapterId(0x8086, 0x56A0);

Expect("AMD primary with Vulkan", GraphicsBackend.Vulkan, "Auto", true, true, amd, amd);
Expect("AMD primary second in Vulkan order", GraphicsBackend.DirectX12, null, true, true, amd, nvidia, amd);
var incompatibleFirstDevice = GraphicsBackendSelection.Select(null, true, true, new(amd, [amd], null));
if (incompatibleFirstDevice.Backend != GraphicsBackend.DirectX12)
    throw new InvalidOperationException("An unusable first Vulkan adapter must keep the DirectX12 default.");
Expect("AMD primary without Vulkan", GraphicsBackend.DirectX12, null, true, true, amd);
Expect("different AMD device is not a match", GraphicsBackend.DirectX12, null, true, true, amd, otherAmd);
Expect("NVIDIA primary with AMD secondary", GraphicsBackend.DirectX12, null, true, true, nvidia, amd, nvidia);
Expect("Intel primary with Vulkan", GraphicsBackend.DirectX12, null, true, true, intel, intel);
Expect("no primary identity", GraphicsBackend.DirectX12, null, true, true, null, amd);
Expect("missing Vulkan bundle", GraphicsBackend.DirectX12, null, true, false, amd, amd);
Expect("only usable Vulkan bundle", GraphicsBackend.Vulkan, null, false, true, intel, intel);
Expect("forced DirectX", GraphicsBackend.DirectX12, "directx12", true, true, amd, amd);
Expect("forced Vulkan ignores automatic preference", GraphicsBackend.Vulkan, "Vulkan", true, true, nvidia);
ExpectFailure<InvalidOperationException>("missing explicit Vulkan bundle", "Vulkan", true, false);
ExpectFailure<InvalidOperationException>("missing explicit DirectX bundle", "DirectX12", false, true);
ExpectFailure<InvalidOperationException>("no usable variant", null, false, true);
ExpectFailure<ArgumentException>("unknown explicit backend", "1", true, true);

if (WindowsGraphicsProbe.ParsePciId(@"PCI\VEN_1002&DEV_66AF&SUBSYS_081E1002&REV_C1") != amd ||
    WindowsGraphicsProbe.ParsePciId(@"pci\ven_10de&dev_1c82") != nvidia ||
    WindowsGraphicsProbe.ParsePciId(@"ROOT\BasicDisplay") is not null ||
    WindowsGraphicsProbe.ParsePciId(@"PCI\VEN_1002&DEV_66AFA") is not null)
{
    throw new InvalidOperationException("PCI display identity parsing failed.");
}

Console.WriteLine("Graphics backend selection policy passed.");

if (args.Contains("--probe", StringComparer.Ordinal))
{
    var hardware = WindowsGraphicsProbe.Capture();
    Console.WriteLine($"Primary: {hardware.PrimaryAdapter}; Vulkan default: {hardware.DefaultVulkanAdapter}; usable Vulkan: {string.Join(", ", hardware.VulkanAdapters)}");
    if (args.Contains("--expect-radeon-vii", StringComparer.Ordinal) &&
        (hardware.PrimaryAdapter != amd || hardware.DefaultVulkanAdapter != amd))
    {
        throw new InvalidOperationException("The Radeon VII was not detected as the primary Vulkan-capable display adapter.");
    }
    Console.WriteLine($"Auto: {GraphicsBackendSelection.Select("Auto", true, true, hardware)}");
}

static void Expect(
    string test, GraphicsBackend expected, string? requested, bool directX, bool vulkan,
    DisplayAdapterId? primary, params DisplayAdapterId[] devices)
{
    var actual = GraphicsBackendSelection.Select(requested, directX, vulkan, new(primary, devices, devices.Length == 0 ? null : devices[0]));
    if (actual.Backend != expected || string.IsNullOrWhiteSpace(actual.Reason))
        throw new InvalidOperationException($"{test} expected {expected}, got {actual}.");
}

static void ExpectFailure<TException>(string test, string? requested, bool directX, bool vulkan)
    where TException : Exception
{
    try
    {
        GraphicsBackendSelection.Select(requested, directX, vulkan, GraphicsProbeResult.Empty);
    }
    catch (TException)
    {
        return;
    }
    throw new InvalidOperationException($"{test} did not reject the unavailable request.");
}
