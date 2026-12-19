// Project-Z application display. This module has no dependency on a window system.
using System;
using System.Runtime.InteropServices;

namespace ProjectZ.Displays;

/// <summary>
/// A fixed-resolution, application-owned BGRA32 display with one producer and
/// independent preview readers. Supply opaque, top-down, tightly packed pixels.
/// The display has no access to other windows or to the operating system desktop.
/// </summary>
public sealed class VirtualMonitor : IDisposable
{
    private readonly object gate = new();
    private readonly byte[] surface;
    private long version;
    private bool disposed;

    public int Width { get; }
    public int Height { get; }

    public VirtualMonitor(int width, int height)
    {
        surface = new byte[ByteCount(width, height)];
        Width = width;
        Height = height;
    }

    /// <summary>
    /// Centers a frame at native resolution, scaling down only if necessary.
    /// The returned display buffer is borrowed, for synchronous read-only use
    /// until the next Present or Dispose. Copy it before retaining it.
    /// </summary>
    public byte[] Present(ReadOnlySpan<byte> bgra, int width, int height)
    {
        if (bgra.Length != ByteCount(width, height) || bgra.Overlaps(surface))
            throw new ArgumentException("Supply one complete, independent BGRA frame.", nameof(bgra));
        lock (gate)
        {
            if (disposed) throw new ObjectDisposedException(nameof(VirtualMonitor));
            Fit(bgra, width, height, surface, Width, Height);
            version++;
            return surface;
        }
    }

    /// <summary>
    /// Copies a scaled snapshot if a newer frame exists. Each reader starts
    /// with a version of zero. A false result leaves the destination unchanged.
    /// </summary>
    public bool TryCopyPreview(Span<byte> bgra, int width, int height, ref long lastVersion)
    {
        if (bgra.Length != ByteCount(width, height) || bgra.Overlaps(surface))
            throw new ArgumentException("Supply one independent BGRA preview buffer.", nameof(bgra));
        lock (gate)
        {
            if (disposed || version == 0 || lastVersion == version) return false;
            Fit(surface, Width, Height, bgra, width, height);
            lastVersion = version;
            return true;
        }
    }

    private static int ByteCount(int width, int height)
    {
        if (width <= 0 || width > 8192) throw new ArgumentOutOfRangeException(nameof(width));
        if (height <= 0 || height > 8192) throw new ArgumentOutOfRangeException(nameof(height));
        return width * height * 4;
    }

    private static void Fit(ReadOnlySpan<byte> source, int sw, int sh, Span<byte> target, int tw, int th)
    {
        if (sw == tw && sh == th)
        {
            source.CopyTo(target);
            return;
        }

        int width = Math.Min(sw, Math.Min(tw, Math.Max(1, th * sw / sh)));
        int height = Math.Min(sh, Math.Min(th, Math.Max(1, tw * sh / sw)));
        int left = (tw - width) / 2, top = (th - height) / 2;
        var src = MemoryMarshal.Cast<byte, uint>(source);
        var dst = MemoryMarshal.Cast<byte, uint>(target);
        if (width < tw || height < th)
            dst.Fill(BitConverter.IsLittleEndian ? 0xff000000u : 0xffu);
        for (int y = 0; y < height; y++)
        {
            int rowIndex = (2 * y + 1) * sh / (2 * height);
            var row = src.Slice(rowIndex * sw, sw);
            var output = dst.Slice((top + y) * tw + left, width);
            if (width == sw) row.CopyTo(output);
            else for (int x = 0; x < width; x++)
                output[x] = row[(2 * x + 1) * sw / (2 * width)];
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            disposed = true;
            Array.Clear(surface, 0, surface.Length);
        }
    }
}
