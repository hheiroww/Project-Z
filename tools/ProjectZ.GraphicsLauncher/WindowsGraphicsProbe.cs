using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;

namespace ProjectZ.GraphicsLauncher;

internal static class WindowsGraphicsProbe
{
    private const string VulkanLibrary = "vulkan-1.dll";
    private const uint AttachedToDesktop = 0x1;
    private const uint PrimaryDevice = 0x4;
    private const uint GraphicsQueue = 0x1;
    private const uint IntegratedGpu = 1;
    private const uint VirtualGpu = 3;
    private const int VulkanSuccess = 0;
    private const uint MinimumLoaderApiVersion = (1u << 22) | (1u << 12); // Vulkan 1.1
    private const int MaximumEnumerationCount = 4096;
    private static readonly (DisplayAdapterId? Default, IReadOnlyList<DisplayAdapterId> Usable) NoVulkanAdapters =
        (null, Array.Empty<DisplayAdapterId>());

    public static GraphicsProbeResult Capture()
    {
        if (!OperatingSystem.IsWindows())
            return GraphicsProbeResult.Empty;

        var primary = FindPrimaryDisplayAdapter();
        var vulkan = FindVulkanAdapters();
        return new(primary, vulkan.Usable, vulkan.Default);
    }

    private static DisplayAdapterId? FindPrimaryDisplayAdapter()
    {
        for (uint index = 0; ; ++index)
        {
            var display = new DisplayDevice { Size = (uint)Marshal.SizeOf<DisplayDevice>() };
            if (!EnumDisplayDevices(null, index, ref display, 0))
                return null;

            const uint activePrimary = AttachedToDesktop | PrimaryDevice;
            if ((display.StateFlags & activePrimary) == activePrimary)
                return ParsePciId(display.DeviceId);
        }
    }

    internal static DisplayAdapterId? ParsePciId(string? deviceId)
    {
        if (deviceId is null || !deviceId.StartsWith("PCI\\", StringComparison.OrdinalIgnoreCase))
            return null;

        return TryReadId(deviceId, "VEN_", out uint vendorId) &&
               TryReadId(deviceId, "DEV_", out uint productId)
            ? new(vendorId, productId)
            : null;
    }

    private static bool TryReadId(string deviceId, string marker, out uint value)
    {
        value = 0;
        foreach (string part in deviceId[4..].Split('&'))
        {
            if (part.Length == 8 && part.StartsWith(marker, StringComparison.OrdinalIgnoreCase))
                return uint.TryParse(part.AsSpan(4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value);
        }

        return false;
    }

    private static (DisplayAdapterId? Default, IReadOnlyList<DisplayAdapterId> Usable) FindVulkanAdapters()
    {
        try
        {
            return EnumerateVulkanAdapters();
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            return NoVulkanAdapters;
        }
    }

    private static (DisplayAdapterId? Default, IReadOnlyList<DisplayAdapterId> Usable) EnumerateVulkanAdapters()
    {
        // MonoGame calls the loader's vkEnumerateInstanceVersion even when requesting a Vulkan 1.0 instance.
        if (vkEnumerateInstanceVersion(out uint apiVersion) != VulkanSuccess || apiVersion < MinimumLoaderApiVersion)
            return NoVulkanAdapters;

        // VK_STRUCTURE_TYPE_INSTANCE_CREATE_INFO, using Vulkan 1.0 when pApplicationInfo is null.
        var createInfo = new InstanceCreateInfo { StructureType = 1 };
        nint surface = Marshal.StringToCoTaskMemUTF8("VK_KHR_surface");
        nint win32Surface = Marshal.StringToCoTaskMemUTF8("VK_KHR_win32_surface");
        nint extensionNames = Marshal.AllocHGlobal(2 * IntPtr.Size);
        nint instance = 0;

        try
        {
            Marshal.WriteIntPtr(extensionNames, 0, surface);
            Marshal.WriteIntPtr(extensionNames, IntPtr.Size, win32Surface);
            createInfo.ExtensionCount = 2;
            createInfo.ExtensionNames = extensionNames;
            if (vkCreateInstance(ref createInfo, 0, out nint createdInstance) != VulkanSuccess)
                return NoVulkanAdapters;
            instance = createdInstance;

            nint presentFunction = vkGetInstanceProcAddr(instance, "vkGetPhysicalDeviceWin32PresentationSupportKHR");
            if (presentFunction == 0)
                return NoVulkanAdapters;

            var supportsWin32 = Marshal.GetDelegateForFunctionPointer<Win32PresentationSupport>(presentFunction);
            uint count = 0;
            if (vkEnumeratePhysicalDevices(instance, ref count, null) != VulkanSuccess || !IsValidCount(count))
                return NoVulkanAdapters;

            var devices = new nint[count];
            if (vkEnumeratePhysicalDevices(instance, ref count, devices) != VulkanSuccess)
                return NoVulkanAdapters;

            // The Vulkan 1.0 properties structure includes limits and sparse properties.
            // This fixed scratch buffer reserves the whole structure; only its identity header is read.
            nint properties = Marshal.AllocHGlobal(4096);
            try
            {
                var adapters = new List<DisplayAdapterId>();
                DisplayAdapterId? defaultAdapter = null;
                for (int index = 0; index < count; ++index)
                {
                    nint device = devices[index];
                    vkGetPhysicalDeviceProperties(device, properties);
                    var identity = Marshal.PtrToStructure<PhysicalDeviceIdentity>(properties);
                    if (identity.DeviceType is >= IntegratedGpu and <= VirtualGpu &&
                        HasPresentationQueue(device, supportsWin32) &&
                        HasSwapchainSupport(device))
                    {
                        var adapter = new DisplayAdapterId(identity.VendorId, identity.DeviceId);
                        adapters.Add(adapter);
                        // MonoGame assigns the first enumerated physical device to GraphicsAdapter.DefaultAdapter.
                        if (index == 0)
                            defaultAdapter = adapter;
                    }
                }

                return (defaultAdapter, adapters);
            }
            finally
            {
                Marshal.FreeHGlobal(properties);
            }
        }
        finally
        {
            if (instance != 0)
                vkDestroyInstance(instance, 0);

            Marshal.FreeHGlobal(extensionNames);
            Marshal.FreeCoTaskMem(win32Surface);
            Marshal.FreeCoTaskMem(surface);
        }
    }

    private static bool HasPresentationQueue(nint device, Win32PresentationSupport supportsWin32)
    {
        uint count = 0;
        vkGetPhysicalDeviceQueueFamilyProperties(device, ref count, null);
        if (!IsValidCount(count))
            return false;

        var queues = new QueueFamilyProperties[count];
        vkGetPhysicalDeviceQueueFamilyProperties(device, ref count, queues);
        for (uint index = 0; index < count; ++index)
        {
            // MonoGame creates its device on the first queue family with VK_QUEUE_GRAPHICS_BIT.
            if ((queues[index].Flags & GraphicsQueue) != 0)
                return queues[index].Count != 0 && supportsWin32(device, index) != 0;
        }

        return false;
    }

    private static bool HasSwapchainSupport(nint device)
    {
        uint count = 0;
        if (vkEnumerateDeviceExtensionProperties(device, 0, ref count, null) != VulkanSuccess || !IsValidCount(count))
            return false;

        var extensions = new ExtensionProperties[count];
        if (vkEnumerateDeviceExtensionProperties(device, 0, ref count, extensions) != VulkanSuccess)
            return false;

        for (int index = 0; index < count; ++index)
        {
            if (extensions[index].Name == "VK_KHR_swapchain")
                return true;
        }

        return false;
    }

    private static bool IsValidCount(uint count) => count is > 0 and <= MaximumEnumerationCount;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DisplayDevice
    {
        public uint Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
        public uint StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceId;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct InstanceCreateInfo
    {
        public uint StructureType;
        public nint Next;
        public uint Flags;
        public nint ApplicationInfo;
        public uint LayerCount;
        public nint LayerNames;
        public uint ExtensionCount;
        public nint ExtensionNames;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PhysicalDeviceIdentity
    {
        public uint ApiVersion;
        public uint DriverVersion;
        public uint VendorId;
        public uint DeviceId;
        public uint DeviceType;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct QueueFamilyProperties
    {
        public uint Flags;
        public uint Count;
        public uint TimestampValidBits;
        public uint MinimumImageTransferWidth;
        public uint MinimumImageTransferHeight;
        public uint MinimumImageTransferDepth;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
    private struct ExtensionProperties
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Name;
        public uint SpecVersion;
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate uint Win32PresentationSupport(nint physicalDevice, uint queueFamilyIndex);

    [DllImport("user32.dll", EntryPoint = "EnumDisplayDevicesW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplayDevices(string? device, uint index, ref DisplayDevice info, uint flags);

    [DllImport(VulkanLibrary, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int vkEnumerateInstanceVersion(out uint apiVersion);

    [DllImport(VulkanLibrary, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int vkCreateInstance(ref InstanceCreateInfo info, nint allocator, out nint instance);

    [DllImport(VulkanLibrary, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern void vkDestroyInstance(nint instance, nint allocator);

    [DllImport(VulkanLibrary, ExactSpelling = true, CharSet = CharSet.Ansi)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint vkGetInstanceProcAddr(nint instance, string name);

    [DllImport(VulkanLibrary, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int vkEnumeratePhysicalDevices(nint instance, ref uint count, [Out] nint[]? devices);

    [DllImport(VulkanLibrary, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern void vkGetPhysicalDeviceProperties(nint device, nint properties);

    [DllImport(VulkanLibrary, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern void vkGetPhysicalDeviceQueueFamilyProperties(nint device, ref uint count, [Out] QueueFamilyProperties[]? properties);

    [DllImport(VulkanLibrary, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int vkEnumerateDeviceExtensionProperties(nint device, nint name, ref uint count, [Out] ExtensionProperties[]? properties);
}
