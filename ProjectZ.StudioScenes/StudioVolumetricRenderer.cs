using System.Numerics;

namespace ProjectZ.StudioScenes;

/// <summary>Marches the cloud and atmosphere at bounded resolution and composites against scene depth.</summary>
internal sealed class StudioVolumetricRenderer
{
    private readonly record struct Sample(Vector4 Transport, float Depth);
    private readonly record struct Axis(int First, int Second, float Weight);

    private static readonly Vector4 ClearAir = new(0, 0, 0, 1);
    private static readonly ParallelOptions Workers = new()
    {
        MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount - 1, 1, 12)
    };
    private static readonly float[] LinearChannels = Enumerable.Range(0, 256)
        .Select(static channel => Linear(channel / 255f)).ToArray();
    private static readonly int[] DisplayChannels = Enumerable.Range(0, 4097)
        .Select(static channel => (int)(255 * Display(channel / 4096f) + .5f)).ToArray();
    private Sample[] _samples = [];
    private Vector4[] _environment = [];
    private (int Width, int Height) _environmentSize;
    private bool _useEnvironment;
    private Axis[] _horizontal = [], _vertical = [];
    private int _columns, _rows;
    private (int Width, int Height) _size;

    internal void Composite(Memory<int> pixels, ReadOnlyMemory<float> depth, int width, int height,
        Matrix4x4 viewProjection, Vector3 eye, StudioScene scene, double seconds, bool highQuality)
    {
        if (!StudioVolumetricField.IsActive(scene.Sky.Volumetrics) ||
            !Matrix4x4.Invert(viewProjection, out var inverse))
            return;

        Prepare(width, height, highQuality);
        var field = new StudioVolumetricField(scene, seconds, highQuality);
        var sky = scene.Sky.Enabled;
        Parallel.For(0, _rows, Workers, row =>
        {
            var sceneDepth = depth.Span;
            var y = (row + .5f) * height / _rows;
            var v = 1 - 2 * y / height;
            for (var column = 0; column < _columns; column++)
            {
                var x = (column + .5f) * width / _columns;
                var u = 2 * x / width - 1;
                var z = sceneDepth[(int)y * width + (int)x];
                var geometry = float.IsFinite(z);
                var far = Unproject(u, v, 1, inverse);
                var ray = Vector3.Normalize(far - eye);
                var limit = geometry ? Vector3.Distance(Unproject(u, v, z, inverse), eye) : StudioVolumetricField.MaximumDistance;
                var result = geometry || sky ? field.Trace(eye, ray, limit) : ClearAir;
                _samples[row * _columns + column] = new(result, z);
            }
        });

        Parallel.For(0, height, Workers, y =>
        {
            var target = pixels.Span;
            var sceneDepth = depth.Span;
            for (var x = 0; x < width; x++)
            {
                var index = y * width + x;
                if ((target[index] >>> 24) == 0)
                    continue;
                var transport = Interpolate(x, y, sceneDepth[index]);
                if (transport != ClearAir)
                    target[index] = Blend(target[index], transport);
            }
        });
    }

    internal void PrepareOcean(int width, int height, Vector3 eye, Vector3 forward, Vector3 horizontal,
        Vector3 vertical, StudioScene scene, double seconds, bool highQuality)
    {
        Prepare(width, height, highQuality);
        var field = new StudioVolumetricField(scene, seconds, highQuality);
        eye /= StudioVolumetricField.OceanMetresPerUnit;
        var sky = scene.Sky.Enabled;
        Parallel.For(0, _rows, Workers, row =>
        {
            var rowRay = forward + vertical * (1 - 2 * (row + .5f) / _rows);
            for (var column = 0; column < _columns; column++)
            {
                var ray = Vector3.Normalize(rowRay + horizontal * (2 * (column + .5f) / _columns - 1));
                var water = ray.Y < -.0008f;
                var limit = water ? MathF.Max(0, -eye.Y / ray.Y) : StudioVolumetricField.MaximumDistance;
                var result = water || sky ? field.Trace(eye, ray, limit) : ClearAir;
                _samples[row * _columns + column] = new(result, water ? 0 : float.PositiveInfinity);
            }
        });
        _useEnvironment = StudioVolumetricField.HasClouds(scene.Sky.Volumetrics);
        if (_useEnvironment)
            PrepareEnvironment(eye, field, highQuality);
    }

    internal Vector3 OceanColor(int x, int y, bool water, Vector3 background)
    {
        var transport = Interpolate(x, y, water ? 0 : float.PositiveInfinity);
        return background * transport.W + new Vector3(transport.X, transport.Y, transport.Z);
    }

    internal Vector3 ReflectClouds(Vector3 direction, Vector3 background)
    {
        if (!_useEnvironment)
            return background;
        var (width, height) = _environmentSize;
        var u = (MathF.Atan2(direction.X, direction.Z) / float.Tau + .5f) * width - .5f;
        var v = Math.Clamp(MathF.Asin(Math.Clamp(direction.Y, 0, 1)) * (2 / MathF.PI) * height - .5f, 0, height - 1);
        var left = (int)MathF.Floor(u);
        var top = (int)v;
        var bottom = Math.Min(top + 1, height - 1);
        var right = (left + 1) % width;
        var amount = u - left;
        left = (left + width) % width;
        var upper = Vector4.Lerp(_environment[top * width + left], _environment[top * width + right], amount);
        var lower = Vector4.Lerp(_environment[bottom * width + left], _environment[bottom * width + right], amount);
        var transport = Vector4.Lerp(upper, lower, v - top);
        return background * transport.W + new Vector3(transport.X, transport.Y, transport.Z);
    }

    private void PrepareEnvironment(Vector3 eye, StudioVolumetricField field, bool highQuality)
    {
        var width = highQuality ? 160 : 96;
        var height = highQuality ? 80 : 48;
        if (_environmentSize != (width, height))
        {
            _environmentSize = (width, height);
            _environment = new Vector4[width * height];
        }
        Parallel.For(0, height, Workers, row =>
        {
            var (sinElevation, cosElevation) = MathF.SinCos((row + .5f) * (.5f * MathF.PI / height));
            for (var column = 0; column < width; column++)
            {
                var (sinAzimuth, cosAzimuth) = MathF.SinCos(((column + .5f) / width - .5f) * float.Tau);
                var ray = new Vector3(sinAzimuth * cosElevation, sinElevation, cosAzimuth * cosElevation);
                _environment[row * width + column] = field.Trace(eye, ray, StudioVolumetricField.MaximumDistance, includeHaze: false);
            }
        });
    }

    internal static (int Columns, int Rows) Resolution(int width, int height, bool highQuality)
    {
        var longest = Math.Max(width, height);
        var scale = Math.Min(highQuality ? 336 : 176, longest) / (float)longest;
        return (Math.Max(1, (int)MathF.Round(width * scale)), Math.Max(1, (int)MathF.Round(height * scale)));
    }

    private void Prepare(int width, int height, bool highQuality)
    {
        var (columns, rows) = Resolution(width, height, highQuality);
        if (_size == (width, height) && _columns == columns && _rows == rows)
            return;
        _size = (width, height);
        _columns = columns;
        _rows = rows;
        _samples = new Sample[columns * rows];
        _horizontal = Enumerable.Range(0, width).Select(index => Locate(index, width, columns)).ToArray();
        _vertical = Enumerable.Range(0, height).Select(index => Locate(index, height, rows)).ToArray();
    }

    private Vector4 Interpolate(int x, int y, float depth)
    {
        var a = _horizontal[x];
        var b = _vertical[y];
        var upperLeft = _samples[b.First * _columns + a.First];
        var upperRight = _samples[b.First * _columns + a.Second];
        var lowerLeft = _samples[b.Second * _columns + a.First];
        var lowerRight = _samples[b.Second * _columns + a.Second];
        var top = 1 - b.Weight;
        var left = 1 - a.Weight;
        var w1 = top * left * DepthWeight(depth, upperLeft.Depth);
        var w2 = top * a.Weight * DepthWeight(depth, upperRight.Depth);
        var w3 = b.Weight * left * DepthWeight(depth, lowerLeft.Depth);
        var w4 = b.Weight * a.Weight * DepthWeight(depth, lowerRight.Depth);
        var total = w1 + w2 + w3 + w4;
        return total <= 1e-5f ? ClearAir : (w1 * upperLeft.Transport + w2 * upperRight.Transport +
            w3 * lowerLeft.Transport + w4 * lowerRight.Transport) / total;
    }

    private static float DepthWeight(float depth, float shadingDepth)
    {
        if (depth == shadingDepth)
            return 1;
        if (!float.IsFinite(depth) || !float.IsFinite(shadingDepth))
            return 0;
        var local = MathF.Max(.001f, .28f * (1 - depth));
        var separation = MathF.Abs(shadingDepth - depth) / local;
        return 1 / (1 + separation * separation);
    }

    private static Axis Locate(int index, int size, int samples)
    {
        var location = Math.Clamp((index + .5f) * samples / size - .5f, 0, samples - 1);
        var first = (int)location;
        return new(first, Math.Min(first + 1, samples - 1), location - first);
    }

    private static Vector3 Unproject(float x, float y, float depth, Matrix4x4 inverse)
    {
        var position = Vector4.Transform(new Vector4(x, y, depth, 1), inverse);
        return new Vector3(position.X, position.Y, position.Z) / position.W;
    }

    private static int Blend(int destination, Vector4 medium)
    {
        var alpha = destination >>> 24;
        var red = Channel((destination >>> 16) & 255, alpha, medium.X, medium.W);
        var green = Channel((destination >>> 8) & 255, alpha, medium.Y, medium.W);
        var blue = Channel(destination & 255, alpha, medium.Z, medium.W);
        return (alpha << 24) | (red << 16) | (green << 8) | blue;
    }

    private static int Channel(int premultiplied, int alpha, float scatter, float transmission)
    {
        var straight = alpha == 255 ? premultiplied : Math.Min(255, (premultiplied * 255 + alpha / 2) / alpha);
        var linear = Math.Clamp(scatter + LinearChannels[straight] * transmission, 0, 1);
        var encoded = DisplayChannels[(int)(linear * 4096 + .5f)];
        return (encoded * alpha + 127) / 255;
    }

    private static float Linear(float value) => value <= .04045f ? value / 12.92f : MathF.Pow((value + .055f) / 1.055f, 2.4f);
    private static float Display(float value) => value <= .0031308f ? 12.92f * value : 1.055f * MathF.Pow(value, 1 / 2.4f) - .055f;
}
