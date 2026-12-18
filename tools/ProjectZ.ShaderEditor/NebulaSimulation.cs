using System.Numerics;
using System.Runtime.InteropServices;

namespace ProjectZ.ShaderEditor;

/// <summary>
/// Fixed-timestep, periodic incompressible gas simulation for the Nebula generator. The video host
/// uploads the returned row-major (density, heat, velocity X, velocity Y) values as RGBA32F at t1.
/// Provide a distinct stream ID per clip/pass and project revision. Callbacks use local seconds, so
/// a backward seek can replay the original forces, automation and audio from the last checkpoint.
/// </summary>
public static class NebulaSimulation
{
    public const int Size = 128;
    public const int StepsPerSecond = 30;
    private const int Cells = Size * Size, Mask = Size - 1;
    private const int MaxStreams = 8, MaxCheckpoints = 8;
    private static readonly Dictionary<string, StreamState> Streams = new(StringComparer.Ordinal);
    private static long nextUse;

    public static void Release(string streamId)
    {
        lock (Streams) Streams.Remove(streamId);
    }

    /// <summary>Returns null outside simulation mode. The array can be uploaded directly to a GPU texture.</summary>
    public static float[]? Render(string? graphJson, float[]? automation, double seconds, string streamId,
        Func<double, float[]?>? sampleAutomation, Func<double, float[]?>? sampleAudio)
    {
        if (graphJson is null || !graphJson.Contains("PzGeneratorNebula", StringComparison.Ordinal)) return null;
        ArgumentException.ThrowIfNullOrWhiteSpace(streamId);
        if (!double.IsFinite(seconds)) throw new ArgumentOutOfRangeException(nameof(seconds));
        StreamState state;
        lock (Streams)
        {
            if (!Streams.TryGetValue(streamId, out state!) || state.Graph != graphJson)
            {
                state = new StreamState(graphJson);
                if (Streams.Count >= MaxStreams && !Streams.ContainsKey(streamId))
                    Streams.Remove(Streams.MinBy(item => item.Value.LastUse).Key);
                Streams[streamId] = state;
            }
            state.LastUse = ++nextUse;
        }
        lock (state)
        {
            if (state.Read(Setting.Mode, automation) < 1.5f) return null;
            int target = checked((int)Math.Floor(Math.Max(seconds, 0) * StepsPerSecond + .00001));
            return state.Seek(target, automation, sampleAutomation, sampleAudio);
        }
    }

    private enum Setting
    {
        Mode, Quality, Seed, Speed, Turbulence, Injection, VelocityX, VelocityY, Vorticity,
        Buoyancy, Dissipation, Drag, Diffusion, BassSensitivity, MidSensitivity, TrebleSensitivity, OnsetSensitivity
    }

    private readonly record struct Binding(int Slot, float Value, float Min, float Max);

    private sealed class StreamState
    {
        public readonly string Graph;
        public long LastUse;
        private readonly Binding[] settings = new Binding[Enum.GetValues<Setting>().Length];
        private readonly SortedDictionary<int, Vector4[]> checkpoints = new();
        private Vector4[]? gas;
        private Vector4[] next = [];
        private float[] curl = [], divergence = [], pressure = [], scratch = [];
        private int step;

        public StreamState(string json)
        {
            Graph = json;
            var graph = ShaderDocument.Parse(json);
            var slots = ShaderGenerator.GetVideoAutomationParameters(graph)
                .ToDictionary(p => (p.NodeId, p.ParameterIndex), p => p.Slot);
            var nebula = graph.Nodes.First(n => n.Kind == "PzGeneratorNebula");
            var connected = graph.Connections.Where(wire => wire.Target == nebula.Id).Select(wire => wire.Source).ToHashSet();
            foreach (var node in graph.Nodes.Where(n => connected.Contains(n.Id)))
            {
                var fields = ShaderNodes.Get(node.Kind).Parameters;
                for (var i = 0; i < fields.Count; i++)
                {
                    if (!Enum.TryParse<Setting>(fields[i].Name, out var setting)) continue;
                    settings[(int)setting] = new Binding(slots.GetValueOrDefault((node.Id, i), -1),
                        (float)node.Values[i], (float)fields[i].Minimum, (float)fields[i].Maximum);
                }
            }
        }

        public float Read(Setting key, float[]? automation)
        {
            var binding = settings[(int)key];
            float value = automation != null && (uint)binding.Slot < automation.Length
                ? automation[binding.Slot] : binding.Value;
            return Math.Clamp(float.IsFinite(value) ? value : binding.Value, binding.Min, binding.Max);
        }

        public float[] Seek(int target, float[]? automation, Func<double, float[]?>? sampleAutomation, Func<double, float[]?>? sampleAudio)
        {
            if (gas is null)
            {
                gas = new Vector4[Cells];
                next = new Vector4[Cells];
                curl = new float[Cells];
                divergence = new float[Cells];
                pressure = new float[Cells];
                scratch = new float[Cells];
                Initialize(Read(Setting.Seed, sampleAutomation?.Invoke(0) ?? automation));
            }

            // Snapshot state contains every persistent field. Pressure is re-solved from zero each step.
            if (target < step || (checkpoints.Count != 0 && target >= step + StepsPerSecond))
            {
                var prior = checkpoints.LastOrDefault(pair => pair.Key <= target);
                if (target < step || prior.Key > step)
                {
                    step = prior.Key;
                    if (prior.Value != null) prior.Value.CopyTo(gas, 0);
                    else Initialize(Read(Setting.Seed, sampleAutomation?.Invoke(0) ?? automation));
                }
            }
            while (step < target)
            {
                double t = (step + 1) / (double)StepsPerSecond;
                Advance((float)t, sampleAutomation?.Invoke(t) ?? automation, sampleAudio?.Invoke(t));
                if (++step % (StepsPerSecond * 2) == 0)
                {
                    checkpoints[step] = (Vector4[])gas.Clone();
                    while (checkpoints.Count > MaxCheckpoints) checkpoints.Remove(checkpoints.Keys.First());
                }
            }
            return MemoryMarshal.Cast<Vector4, float>(gas.AsSpan()).ToArray();
        }

        private void Initialize(float seed)
        {
            var rng = new Random((int)MathF.Round(seed));
            Array.Clear(gas!);
            for (int cloud = 0; cloud < 14; cloud++)
            {
                float cx = (.2f + .6f * rng.NextSingle()) * Size;
                float cy = (.2f + .6f * rng.NextSingle()) * Size;
                float radius = 6 + 15 * rng.NextSingle();
                float spin = 2 * rng.NextSingle() - 1;
                for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    float dx = x - cx, dy = y - cy;
                    float weight = MathF.Exp(-(dx * dx + dy * dy) / (radius * radius));
                    gas![y * Size + x] += new Vector4(.32f, .35f + .29f * spin, -dy * spin, dx * spin) * weight;
                }
            }
        }

        private static int Cell(int x, int y) => (x & Mask) + (y & Mask) * Size;
        private static float Level(float[]? audio, int index) =>
            audio != null && (uint)index < audio.Length && float.IsFinite(audio[index]) ? Math.Clamp(audio[index], 0, 1) : 0;

        private void Advance(float time, float[]? controls, float[]? audio)
        {
            float Get(Setting key) => Read(key, controls);
            float dt = Get(Setting.Speed) / StepsPerSecond;
            if (dt <= 0) return;
            float bass = Level(audio, 0) * Get(Setting.BassSensitivity);
            float mids = Level(audio, 1) * Get(Setting.MidSensitivity);
            float high = Level(audio, 2) * Get(Setting.TrebleSensitivity);
            float onset = Level(audio, 3) * Get(Setting.OnsetSensitivity);
            float injection = Get(Setting.Injection) * (1 + bass + onset);
            float windX = Get(Setting.VelocityX) * 33, windY = Get(Setting.VelocityY) * 33;
            float buoyancy = Get(Setting.Buoyancy) * 38;
            float turbulence = Get(Setting.Turbulence) * (1 + mids) * 9;
            float vorticity = Get(Setting.Vorticity) * (1 + high) * 6;
            float diffusion = Math.Clamp(Get(Setting.Diffusion) * dt * 12, 0, .68f);
            int iterations = 6 + 4 * (int)MathF.Round(Get(Setting.Quality));
            float phase = time * .52f + Get(Setting.Seed);
            float sx = Size * (.5f + .21f * MathF.Sin(phase)), sy = Size * (.5f + .18f * MathF.Cos(phase * 1.37f));
            float fade = MathF.Exp(-Get(Setting.Dissipation) * dt);
            float drag = MathF.Exp(-Get(Setting.Drag) * dt);
            var decay = new Vector4(fade, fade * fade, drag, drag);
            var data = gas!;
            Span<float> forceX = stackalloc float[Size], forceY = stackalloc float[Size];
            for (int i = 0; i < Size; i++)
            {
                forceX[i] = turbulence * MathF.Sin(i * .18f + phase);
                forceY[i] = turbulence * MathF.Cos(i * .19f - phase);
            }
            // Semi-Lagrangian backtracing of both transported scalars and the velocity field.
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                int k = y * Size + x;
                float u = x - data[k].Z * dt, v = y - data[k].W * dt;
                int a = (int)MathF.Floor(u), b = (int)MathF.Floor(v);
                var advected = Vector4.Lerp(
                    Vector4.Lerp(data[Cell(a, b)], data[Cell(a + 1, b)], u - a),
                    Vector4.Lerp(data[Cell(a, b + 1)], data[Cell(a + 1, b + 1)], u - a), v - b);
                var neighbors = data[Cell(x + 1, y)] + data[Cell(x - 1, y)] + data[Cell(x, y - 1)] + data[Cell(x, y + 1)];
                var field = Vector4.Lerp(advected, neighbors * .25f, diffusion) * decay;
                float dx = x - sx, dy = y - sy;
                float plume = Math.Max(0, 1 - (dx * dx + dy * dy) * .012f);
                plume *= plume;
                float mass = dt * plume * injection;
                field.X = Math.Min(4, field.X + mass * 2.2f);
                field.Y = Math.Min(3, field.Y + mass * 3.2f);
                field.Z += dt * (windX * plume + forceX[y] * field.X);
                field.W += dt * (windY * plume - buoyancy * field.Y + forceY[x] * field.X);
                next[k] = field;
            }
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
                curl[y * Size + x] = .5f * (next[Cell(x + 1, y)].W - next[Cell(x - 1, y)].W
                    - next[Cell(x, y + 1)].Z + next[Cell(x, y - 1)].Z);

            // Vorticity confinement offsets numerical diffusion near plume edges.
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                int k = y * Size + x;
                float gx = MathF.Abs(curl[Cell(x + 1, y)]) - MathF.Abs(curl[Cell(x - 1, y)]);
                float gy = MathF.Abs(curl[Cell(x, y + 1)]) - MathF.Abs(curl[Cell(x, y - 1)]);
                float v = dt * vorticity * curl[k] / MathF.Sqrt(.0001f + gx * gx + gy * gy);
                next[k].Z += gy * v;
                next[k].W -= gx * v;
            }
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
                divergence[y * Size + x] = .5f * (next[Cell(x + 1, y)].Z - next[Cell(x - 1, y)].Z
                    + next[Cell(x, y + 1)].W - next[Cell(x, y - 1)].W);
            Array.Clear(pressure);
            for (int n = 0; n < iterations; n++)
            {
                for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    int k = y * Size + x;
                    scratch[k] = .25f * (pressure[Cell(x + 1, y)] + pressure[Cell(x - 1, y)]
                        + pressure[Cell(x, y + 1)] + pressure[Cell(x, y - 1)] - divergence[k]);
                }
                (pressure, scratch) = (scratch, pressure);
            }
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                int k = y * Size + x;
                next[k].Z = Math.Clamp(next[k].Z - .5f * (pressure[Cell(x + 1, y)] - pressure[Cell(x - 1, y)]), -80, 80);
                next[k].W = Math.Clamp(next[k].W - .5f * (pressure[Cell(x, y + 1)] - pressure[Cell(x, y - 1)]), -80, 80);
            }
            gas = next;
            next = data;
        }
    }
}
