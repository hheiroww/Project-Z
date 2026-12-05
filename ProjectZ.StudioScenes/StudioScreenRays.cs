using System.Numerics;

namespace ProjectZ.StudioScenes;

/// <summary>Traces short secondary rays through the current raster depth buffer.</summary>
internal sealed class StudioScreenRays
{
    private static readonly ParallelOptions Workers = new() { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 8) };
    private Probe[] _probes = [];
    private Probe[] _filtered = [];
    private AxisSample[] _horizontal = [];
    private int _horizontalStride;

    private readonly record struct Probe(float Depth, Vector3 Offset, float Attenuation, bool Water);
    private readonly record struct AxisSample(int Lower, int Upper, float Fraction);

    internal static uint Pack(Vector3 normal, bool water)
    {
        var value = Vector3.Clamp(normal * 511f + new Vector3(512), Vector3.Zero, new Vector3(1023));
        return (uint)value.X | (uint)value.Y << 10 | (uint)value.Z << 20 | (water ? 1u << 30 : 0);
    }

    private static Vector3 Unpack(uint packed)
    {
        var normal = new Vector3(packed & 1023, packed >> 10 & 1023, packed >> 20 & 1023) - new Vector3(512);
        return normal / MathF.Sqrt(MathF.Max(1, normal.LengthSquared()));
    }

    internal void Apply(Memory<int> color, ReadOnlyMemory<float> depth, uint[] normals, int width, int height,
        Matrix4x4 viewProjection, Vector3 eye, StudioSky sky, StudioDirectLighting lighting)
    {
        if (!lighting.UsesRays || !Matrix4x4.Invert(viewProjection, out var inverse)) return;
        var settings = lighting.Settings;
        var gridLimit = settings.RayQuality switch { StudioRayQuality.High => 344, StudioRayQuality.Balanced => 224, _ => 124 };
        var steps = settings.RayQuality switch { StudioRayQuality.High => 23, StudioRayQuality.Balanced => 17, _ => 10 };
        var stride = Math.Max(2, (Math.Max(width, height) + gridLimit - 1) / gridLimit);
        var columns = (width + stride - 1) / stride;
        var rows = (height + stride - 1) / stride;
        if (_probes.Length != columns * rows)
        {
            _probes = new Probe[columns * rows];
            _filtered = new Probe[columns * rows];
        }
        if (_horizontal.Length != width || stride != _horizontalStride)
        {
            _horizontalStride = stride;
            _horizontal = new AxisSample[width];
            for (var x = 0; x < width; x++) _horizontal[x] = AxisAt(x, columns, stride);
        }
        var context = new RayView(depth, width, height, viewProjection, inverse, steps);
        var skyTop = sky.Enabled ? Rgb(sky.TopColor) : new Vector3(.12f, .15f, .20f);
        var skyHorizon = sky.Enabled ? Rgb(sky.HorizonColor) : new Vector3(.20f, .24f, .29f);

        Parallel.For(0, rows, Workers, row =>
        {
            var frame = color.Span;
            var zBuffer = depth.Span;
            var y = Math.Min(height - 1, row * stride + stride / 2);
            for (var column = 0; column < columns; column++)
            {
                var x = Math.Min(width - 1, column * stride + stride / 2);
                var pixel = y * width + x;
                var z = zBuffer[pixel];
                var address = row * columns + column;
                if (!float.IsFinite(z))
                {
                    _probes[address] = new Probe(float.PositiveInfinity, Vector3.Zero, 1, false);
                    continue;
                }
                var point = context.WorldAt(x, y, z);
                var normal = Unpack(normals[pixel]);
                var water = (normals[pixel] & (1u << 30)) != 0;
                var origin = point + normal * .055f;
                var lightPower = new Vector3(settings.AmbientStrength);
                var shadowedPower = Vector3.Zero;
                foreach (var light in lighting.Lamps)
                {
                    var facing = MathF.Max(0, Vector3.Dot(light.Direction, normal));
                    if (facing <= .015f) continue;
                    var power = light.Radiance * facing;
                    lightPower += power;
                    if (light.Shadows && context.Trace(origin, light.Direction, pixel) >= 0)
                        shadowedPower += power;
                }
                var attenuation = 1 - (water ? .42f : .72f) * Math.Clamp(
                    (shadowedPower.X + shadowedPower.Y + shadowedPower.Z) /
                    MathF.Max(.001f, lightPower.X + lightPower.Y + lightPower.Z), 0, 1);
                var offset = Vector3.Zero;
                if (settings.Reflections > 0)
                {
                    var incident = Unit(point - eye);
                    var reflected = Vector3.Reflect(incident, normal);
                    if (Vector3.Dot(reflected, normal) > .01f)
                    {
                        var reflectedPixel = context.Trace(origin, reflected, pixel);
                        var reflectedColor = reflectedPixel >= 0 ? Rgb(frame[reflectedPixel]) :
                            Vector3.Lerp(skyHorizon, skyTop, Math.Clamp(reflected.Y * .9f, 0, 1));
                        var edge = 1 - Math.Clamp(-Vector3.Dot(incident, normal), 0, 1);
                        var fresnel = .04f + .96f * edge * edge * edge * edge * edge;
                        var blend = settings.Reflections * (water ? .12f + fresnel * .68f : .025f + fresnel * .16f);
                        offset += (reflectedColor - Rgb(frame[pixel])) * blend;
                    }
                }
                if (!water && settings.BounceStrength > 0)
                {
                    var tangent = Unit(Vector3.Cross(MathF.Abs(normal.Y) > .95f ? Vector3.UnitX : Vector3.UnitY, normal));
                    var bitangent = Vector3.Cross(normal, tangent);
                    var sign = ((column ^ row) & 1) == 0 ? 1 : -1;
                    var bounceRay = Unit(normal * .55f + tangent * (.7f * sign) + bitangent * .39f);
                    var hit = context.Trace(origin, bounceRay, pixel);
                    var incoming = hit >= 0 ? Rgb(frame[hit]) * .29f : skyHorizon * .033f;
                    if (settings.RayQuality >= StudioRayQuality.Balanced)
                    {
                        hit = context.Trace(origin, Unit(normal * .55f - tangent * (.7f * sign) - bitangent * .39f), pixel);
                        incoming = (incoming + (hit >= 0 ? Rgb(frame[hit]) * .29f : skyHorizon * .033f)) * .5f;
                    }
                    offset += incoming * Vector3.Lerp(new Vector3(.28f), Rgb(frame[pixel]), .67f) * settings.BounceStrength;
                }
                _probes[address] = new Probe(z, offset, attenuation, water);
            }
        });

        Parallel.For(0, rows, Workers, y =>
        {
            var row = y * columns;
            for (var x = 0; x < columns; x++)
            {
                var index = row + x;
                var center = _probes[index];
                if (!float.IsFinite(center.Depth))
                {
                    _filtered[index] = center;
                    continue;
                }
                var tolerance = MathF.Max(.0002f, (1 - center.Depth) * .12f);
                var blend = new Vector4(center.Offset, center.Attenuation) * 2;
                var weight = 2f;
                if (x > 0) Accumulate(_probes[index - 1], center.Depth, tolerance, center.Water, 1, ref blend, ref weight);
                if (x + 1 < columns) Accumulate(_probes[index + 1], center.Depth, tolerance, center.Water, 1, ref blend, ref weight);
                if (y > 0) Accumulate(_probes[index - columns], center.Depth, tolerance, center.Water, 1, ref blend, ref weight);
                if (y + 1 < rows) Accumulate(_probes[index + columns], center.Depth, tolerance, center.Water, 1, ref blend, ref weight);
                blend /= weight;
                _filtered[index] = new Probe(center.Depth, new Vector3(blend.X, blend.Y, blend.Z), blend.W, center.Water);
            }
        });

        Parallel.For(0, height, Workers, y =>
        {
            var frame = color.Span;
            var zBuffer = depth.Span;
            Span<Probe> row = stackalloc Probe[columns];
            var vertical = AxisAt(y, rows, stride);
            var top = vertical.Lower * columns;
            var bottom = vertical.Upper * columns;
            var fractionY = vertical.Fraction;
            for (var column = 0; column < columns; column++)
            {
                var a = _filtered[top + column];
                var b = _filtered[bottom + column];
                var tolerance = MathF.Max(.0001f, (1 - a.Depth) * .065f);
                row[column] = a.Water == b.Water && MathF.Abs(b.Depth - a.Depth) < tolerance
                    ? new Probe(a.Depth + (b.Depth - a.Depth) * fractionY, Vector3.Lerp(a.Offset, b.Offset, fractionY),
                        a.Attenuation + (b.Attenuation - a.Attenuation) * fractionY, a.Water)
                    : new Probe(float.PositiveInfinity, Vector3.Zero, 1, false);
            }
            for (var x = 0; x < width; x++)
            {
                var index = y * width + x;
                var z = zBuffer[index];
                if (!float.IsFinite(z)) continue;
                var water = (normals[index] & (1u << 30)) != 0;
                var horizontal = _horizontal[x];
                var left = horizontal.Lower;
                var right = horizontal.Upper;
                var fractionX = horizontal.Fraction;
                var tolerance = MathF.Max(.00016f, (1 - z) * .14f);
                var a = row[left];
                var b = row[right];
                Vector4 blend;
                if (a.Water == water && b.Water == water &&
                    MathF.Abs(a.Depth - z) < tolerance * .41f && MathF.Abs(b.Depth - z) < tolerance * .41f)
                    blend = Vector4.Lerp(new Vector4(a.Offset, a.Attenuation), new Vector4(b.Offset, b.Attenuation), fractionX);
                else
                {
                    var weight = 0f;
                    blend = Vector4.Zero;
                    Accumulate(_filtered[top + left], z, tolerance, water, (1 - fractionX) * (1 - fractionY), ref blend, ref weight);
                    Accumulate(_filtered[top + right], z, tolerance, water, fractionX * (1 - fractionY), ref blend, ref weight);
                    Accumulate(_filtered[bottom + left], z, tolerance, water, (1 - fractionX) * fractionY, ref blend, ref weight);
                    Accumulate(_filtered[bottom + right], z, tolerance, water, fractionX * fractionY, ref blend, ref weight);
                    if (weight < .0001f) continue;
                    blend /= weight;
                }
                var alpha = (uint)frame[index] >> 24;
                var rgb = Vector3.Clamp(Rgb(frame[index]) * MathF.Sqrt(blend.W) +
                    new Vector3(blend.X, blend.Y, blend.Z) * (alpha / 255f), Vector3.Zero, new Vector3(alpha / 255f));
                frame[index] = StudioColor.EncodeStraight(new Vector4(rgb, alpha / 255f));
            }
        });
    }

    private static AxisSample AxisAt(int coordinate, int count, int stride)
    {
        var sample = Math.Clamp((coordinate + .5f) / stride - .5f, 0, count - 1);
        var lower = (int)sample;
        return new AxisSample(lower, Math.Min(count - 1, lower + 1), sample - lower);
    }

    private static void Accumulate(Probe probe, float depth, float tolerance, bool water, float scale, ref Vector4 blend, ref float weight)
    {
        if (probe.Water != water || !float.IsFinite(probe.Depth)) return;
        var similarity = Math.Clamp(1 - MathF.Abs(probe.Depth - depth) / tolerance, 0, 1);
        var amount = scale * similarity * similarity;
        blend += new Vector4(probe.Offset, probe.Attenuation) * amount;
        weight += amount;
    }

    private static Vector3 Unit(Vector3 value) => value / MathF.Sqrt(MathF.Max(.00001f, value.LengthSquared()));
    private static Vector3 Rgb(int value) => new Vector3((value >> 16) & 255, (value >> 8) & 255, value & 255) / 255;

    private readonly record struct RayView(ReadOnlyMemory<float> Depth, int Width, int Height,
        Matrix4x4 Projection, Matrix4x4 Inverse, int Steps)
    {
        internal Vector3 WorldAt(int x, int y, float depth)
        {
            var sample = Vector4.Transform(new Vector4((x + .5f) * 2 / Width - 1, 1 - (y + .5f) * 2 / Height, depth, 1),
                Inverse);
            return new Vector3(sample.X, sample.Y, sample.Z) / sample.W;
        }

        internal int Trace(Vector3 origin, Vector3 direction, int source)
        {
            var first = Vector4.Transform(new Vector4(origin, 1), Projection);
            var delta = Vector4.Transform(new Vector4(direction, 0), Projection);
            var depth = Depth.Span;
            var increment = .075f;
            var distance = 0f;
            var last = source;
            for (var sample = 0; sample < Steps; sample++)
            {
                distance += increment;
                increment *= 1.24f;
                var clip = first + delta * distance;
                if (clip.W < .001f) return -1;
                var x = clip.X / clip.W;
                var y = clip.Y / clip.W;
                var z = clip.Z / clip.W;
                if (MathF.Abs(x) >= 1 || MathF.Abs(y) >= 1 || z is < 0 or > 1) return -1;
                var u = Math.Min(Width - 1, (int)((x + 1) * Width * .5f));
                var v = Math.Min(Height - 1, (int)((1 - y) * Height * .5f));
                var index = v * Width + u;
                if (index == last || index == source) continue;
                last = index;
                var surface = depth[index];
                if (!float.IsFinite(surface) || surface >= z) continue;
                var surfaceReciprocal = x * Inverse.M14 + y * Inverse.M24 + surface * Inverse.M34 + Inverse.M44;
                if (surfaceReciprocal <= .000001f) continue;
                var penetration = clip.W - 1 / surfaceReciprocal;
                if (penetration >= .012f && penetration <= MathF.Min(.44f, .065f + distance * .085f))
                    return index;
            }
            return -1;
        }
    }
}
