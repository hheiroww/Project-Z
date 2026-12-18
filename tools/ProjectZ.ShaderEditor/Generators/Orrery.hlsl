float4 PzOrrery(float2 uv, float4 low, float4 high, float4 framing, float4 lighting,
    float4 motion, float4 response, float4 finish, float4 design)
{
    PzContext c = PzBegin(uv, low, high, framing, lighting, motion, response, finish);
    float2 p = c.p / c.scale;
    float r = length(p);
    float sun = 1.0 - smoothstep(.088, .095, r);
    float corona = c.glow * PzGlow(r, 9) * (1.6 + c.levels.x * c.amplitude);
    float3 rgb = c.warm * (sun * 3 + corona);
    float mask = sun + corona;
    int count = (int)clamp(round(design.x * c.density), 2, 15);
    [loop] for (int i = 1; i <= count; i++)
    {
        float f = (float)i / count;
        float hash = PzHash(c.seed + i * 71);
        float2 q = PzRotate(p, -.29 + .36 * hash + c.warp * f);
        float radius = .12 + f * 1.32;
        float eccentricity = clamp(design.z, 0, .65) * hash;
        float tilt = clamp(design.y, .15, 1);
        q.x += radius * eccentricity;
        float path = length(q / float2(1, tilt)) - radius;
        float orbit = PzStroke(path, .0018, c.pixel) * .49;
        float phase = c.time * .88 / pow(abs(radius + .13), 1.5) + hash * PzTau;
        float2 center = radius * float2(cos(phase), sin(phase) * tilt);
        float2 delta = q - center;
        float size = .026 + .045 * hash;
        float d = length(delta);
        float planet = 1.0 - smoothstep(size - c.pixel, size + c.pixel, d);
        float lit = saturate(.43 - dot(delta / size, normalize(center + .00001)) * .65);
        float2 satellite = delta - PzRotate(float2(size + .042, 0), c.time * 2 + i);
        float moon = 1.0 - smoothstep(.008 * design.w, .008 * design.w + c.pixel, length(satellite));
        float3 hue = lerp(c.cool, c.warm, hash);
        rgb += hue * (orbit * .7 + c.glow * .26 * PzGlow(d - size, 46));
        rgb = lerp(rgb, hue * (.08 + 2 * lit), planet) + moon * c.light;
        mask += orbit + planet + moon;
    }
    return PzFinish(c, uv, lighting, finish, rgb, mask);
}
