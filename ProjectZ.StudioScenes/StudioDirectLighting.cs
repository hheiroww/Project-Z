using System.Numerics;

namespace ProjectZ.StudioScenes;

internal sealed class StudioDirectLighting
{
    internal readonly record struct Lamp(Vector3 Direction, Vector3 Radiance, bool Shadows);

    internal StudioSceneLighting Settings { get; }
    internal Lamp[] Lamps { get; }
    private readonly Vector3 _eye;
    private readonly float _exposure;

    internal StudioDirectLighting(StudioSceneLighting settings, Vector3 eye)
    {
        Settings = settings;
        _eye = eye;
        _exposure = MathF.Pow(2, settings.Exposure);
        Lamps = settings.DirectionalLights.Where(light => light.Enabled && light.Intensity > 0).Select(light =>
        {
            var color = StudioColor.Decode(light.Color);
            var rgb = new Vector3(color.X, color.Y, color.Z);
            return new Lamp(light.Direction, rgb * rgb * light.Intensity, settings.Shadows && light.CastShadows);
        }).ToArray();
    }

    internal bool UsesRays => Settings.RayQuality != StudioRayQuality.Disabled &&
        (Settings.Reflections > 0 || Settings.BounceStrength > 0 || Lamps.Any(light => light.Shadows));

    internal Vector4 Shade(Vector4 color, Vector3 normal, Vector3 point, SurfaceLighting surface)
    {
        var ambient = Settings.AmbientStrength * (.67f + .33f * MathF.Max(0, normal.Y));
        var diffuse = new Vector3(ambient * .84f, ambient * .94f, ambient);
        var specular = Vector3.Zero;
        var view = _eye - point;
        view /= MathF.Sqrt(MathF.Max(.0001f, view.LengthSquared()));
        foreach (var light in Lamps)
        {
            var cosine = Vector3.Dot(normal, light.Direction);
            if (cosine <= 0) continue;
            diffuse += light.Radiance * (cosine * .82f);
            var half = light.Direction + view;
            var alignment = MathF.Max(0, Vector3.Dot(normal, half) / MathF.Sqrt(MathF.Max(.0001f, half.LengthSquared())));
            var highlight = alignment * alignment;
            highlight *= highlight;
            highlight *= highlight;
            if (surface is SurfaceLighting.Model or SurfaceLighting.Water) highlight *= highlight;
            if (surface == SurfaceLighting.Water) { highlight *= highlight; highlight *= highlight; }
            specular += light.Radiance * (.075f * cosine * highlight);
        }
        var rgb = new Vector3(color.X, color.Y, color.Z);
        var shaded = (rgb * rgb * diffuse + specular) * _exposure;
        return new Vector4(MathF.Sqrt(shaded.X), MathF.Sqrt(shaded.Y), MathF.Sqrt(shaded.Z), color.W);
    }

}
