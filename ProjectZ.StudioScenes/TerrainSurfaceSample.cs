using System.Numerics;

namespace ProjectZ.StudioScenes;

internal struct TerrainSurfaceSample(Vector2 world, Vector2 slope, double scale, int seed,
    StudioTerrainSurfaceDetail detail, TerrainMaterialAssets? assets)
{
    private static readonly Vector3 Light = Vector3.Normalize(new Vector3(-.48f, .77f, .42f));
    private static readonly Vector3 View = Vector3.Normalize(new Vector3(.11f, .82f, .56f));
    private static readonly Vector3 Half = Vector3.Normalize(Light + View);
    private Vector4 _color;
    private Vector2 _normal;
    private float _roughness;
    private float _metallic;
    private float _occlusion;

    internal void Add(StudioTerrainTextureLayer layer, Vector4 fallback, float weight)
    {
        if (weight <= 0) return;
        var color = fallback;
        var normal = Vector2.Zero;
        var roughness = Math.Clamp(detail.Roughness + (layer == StudioTerrainTextureLayer.Rock ? .15f : 0), .045f, 1);
        var metallic = detail.Metallic;
        var occlusion = 1f;
        if (weight >= .015f && assets?.Layer(layer) is { } maps)
        {
            var uv = world * ((float)scale / maps.TileSize);
            var warp = new Vector2(TerrainGeometry.Noise(uv.X * .29 + 4, uv.Y * .29, seed + 95),
                TerrainGeometry.Noise(uv.X * .29, uv.Y * .29 - 3, seed + 139)) - new Vector2(.5f);
            var first = uv + warp * detail.AntiTiling * .6f;
            var second = new Vector2(uv.X * .68f - uv.Y * .73f, uv.X * .73f + uv.Y * .68f) * .89f +
                new Vector2(.37f, .67f) - warp * .52f;
            var blend = detail.AntiTiling * (.21f + .62f * TerrainGeometry.Noise(uv.X * .42, uv.Y * .42, seed + 357));
            if (maps.Maps[(int)StudioTerrainTextureChannel.BaseColor] is { } albedo)
            {
                var sampled = Vector4.Lerp(albedo.Sample(first), albedo.Sample(second), blend);
                color = new Vector4(sampled.X, sampled.Y, sampled.Z, fallback.W);
            }
            if (maps.Maps[(int)StudioTerrainTextureChannel.Normal] is { } normalMap)
            {
                var one = DecodeNormal(normalMap.Sample(first), maps.InvertNormalGreen);
                var two = DecodeNormal(normalMap.Sample(second), maps.InvertNormalGreen);
                two = new Vector2(two.X * .68f + two.Y * .73f, -two.X * .73f + two.Y * .68f);
                normal = Vector2.Lerp(one, two, blend);
            }
            roughness = Scalar(maps, StudioTerrainTextureChannel.Roughness, first, second, blend, roughness);
            metallic = Scalar(maps, StudioTerrainTextureChannel.Metallic, first, second, blend, metallic);
            occlusion = Scalar(maps, StudioTerrainTextureChannel.AmbientOcclusion, first, second, blend, 1);
            if (maps.Maps[(int)StudioTerrainTextureChannel.Height] is { } height && detail.HeightStrength > 0)
            {
                const float step = .006f;
                var dx = new Vector2(step, 0);
                var dz = new Vector2(0, step);
                var primary = new Vector2(height.Sample(first - dx).X - height.Sample(first + dx).X,
                    height.Sample(first - dz).X - height.Sample(first + dz).X);
                var secondary = new Vector2(height.Sample(second - dx).X - height.Sample(second + dx).X,
                    height.Sample(second - dz).X - height.Sample(second + dz).X);
                secondary = new Vector2(secondary.X * .68f + secondary.Y * .73f, -secondary.X * .73f + secondary.Y * .68f);
                normal += Vector2.Lerp(primary, secondary, blend) * (detail.HeightStrength * 3f);
            }
        }
        _color += color * weight;
        _normal += normal * weight;
        _roughness += roughness * weight;
        _metallic += metallic * weight;
        _occlusion += occlusion * weight;
    }

    internal Vector4 Shade(Vector4 baseColor, float strength, bool dynamicLighting)
    {
        var x = world.X * scale * 26;
        var z = world.Y * scale * 26;
        var grain = new Vector2(
            TerrainGeometry.Noise(x - .15, z, seed + 751) - TerrainGeometry.Noise(x + .15, z, seed + 751),
            TerrainGeometry.Noise(x, z - .15, seed + 751) - TerrainGeometry.Noise(x, z + .15, seed + 751));
        var tangent = slope + (_normal + grain * (detail.HeightStrength * .75f)) * detail.NormalStrength;
        var normal = Vector3.Normalize(new Vector3(tangent.X, 1, tangent.Y));
        var color = Vector4.Lerp(baseColor, _color, strength);
        if (dynamicLighting)
        {
            var contact = 1 - detail.AmbientOcclusion * (1 - _occlusion);
            var microSlope = Vector2.Distance(slope, tangent);
            var material = MathF.Sqrt(Math.Clamp(contact * (1 - .11f * microSlope * _roughness) *
                (1 - .14f * _metallic), .18f, 1));
            return new Vector4(color.X * material, color.Y * material, color.Z * material, color.W);
        }
        // Evaluate a GGX response for the preview's broad light rig while baking the terrain tile.
        var diffuse = Math.Max(0, Vector3.Dot(normal, Light));
        var viewer = Math.Max(.05f, Vector3.Dot(normal, View));
        var half = Math.Max(0, Vector3.Dot(normal, Half));
        var roughness = Math.Clamp(_roughness, .045f, 1);
        var alpha2 = roughness * roughness * roughness * roughness;
        var denominator = half * half * (alpha2 - 1) + 1;
        var distribution = alpha2 / Math.Max(.00001f, MathF.PI * denominator * denominator);
        var k = (roughness + 1) * (roughness + 1) * .125f;
        var visibility = 1 / Math.Max(.05f, 4 * (viewer * (1 - k) + k) * (diffuse * (1 - k) + k));
        var linear = new Vector3(color.X * color.X, color.Y * color.Y, color.Z * color.Z);
        var f0 = Vector3.Lerp(new Vector3(.04f), linear, _metallic);
        var fresnel = f0 + (Vector3.One - f0) * MathF.Pow(1 - Vector3.Dot(View, Half), 5);
        var ambient = .20f * (1 - detail.AmbientOcclusion * (1 - _occlusion));
        var radiance = linear * (ambient + diffuse * .76f * (1 - _metallic)) +
            fresnel * Math.Min(.42f, distribution * visibility * diffuse * .6f);
        return new Vector4(MathF.Sqrt(radiance.X), MathF.Sqrt(radiance.Y), MathF.Sqrt(radiance.Z), color.W);
    }

    private static float Scalar(TerrainLayerMaps maps, StudioTerrainTextureChannel channel, Vector2 first, Vector2 second,
        float amount, float missing)
    {
        if (maps.Maps[(int)channel] is not { } image) return missing;
        var value = image.Sample(first).X;
        return value + (image.Sample(second).X - value) * amount;
    }

    private static Vector2 DecodeNormal(Vector4 color, bool invertGreen) => new(color.X * 2 - 1,
        (invertGreen ? 1 - color.Y * 2 : color.Y * 2 - 1));
}
