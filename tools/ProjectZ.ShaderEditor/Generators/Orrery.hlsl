float4 PzOrrery(float2 uv, float4 low, float4 high, float4 framing, float4 lighting,
    float4 motion, float4 response, float4 finish, float4 cycle, float pzClock, float4 design)
{
    PzContext c = PzBegin(uv, low, high, framing, lighting, motion, response, finish, cycle, pzClock);
    float2 p = c.p / c.scale;
    float r = length(p);
    float beat = c.pulse * c.amplitude;
    float t = c.time;
    float sunRadius = .12 + .048 * beat + .014 * sin(t * 4);
    float sun = 1.0 - smoothstep(sunRadius - .007, sunRadius, r);
    float corona = c.glow * PzGlow(r, 9) * (1.6 + c.levels.x * c.amplitude);
    float3 rgb = c.warm * (sun * 3 + corona);
    float2 sky = PzRotate(p, .31 * c.phase + 1.39 * exp(-r) * c.flow) * (1.39 + .18 * sin(c.phase));
    float dust = PzFractal(sky + float2(c.seed, t * .24));
    float2 grid = 23 * sky;
    float star = PzHash2(floor(grid));
    rgb += c.cool * (dust * dust * .54 + .19 * PzGlow(r - frac(t * .49) * 2, 12) * saturate(1 - r * .5));
    rgb += c.light * smoothstep(.86, 1, star) * PzGlow(length(frac(grid) - .5), 15) * (2 + sin(4 * t + 8 * star));
    float mask = sun + corona;
    int count = (int)clamp(round(design.x * c.density), 2, 15);
    [loop] for (int i = 1; i <= count; i++)
    {
        float f = (float)i / count;
        float hash = PzHash(c.seed + i * 71);
        float2 q = PzRotate(p, -.29 + .42 * hash + c.warp * f + .75 * c.flow * sin(.92 * t + f * 4));
        float radius = .12 + f * (1.48 + .14 * beat);
        float eccentricity = clamp(design.z, 0, .65) * hash;
        float tilt = clamp(design.y + .21 * c.flow * sin(f * 5 + 1.27 * t), .15, 1);
        q.x += radius * eccentricity;
        float2 elliptical = q / float2(1, tilt);
        float path = length(elliptical) - radius;
        float orbit = PzStroke(path, .0024, c.pixel) * .72;
        float phase = t * 2.1 / pow(abs(.34 + f * 1.5), 1.25) + hash * PzTau;
        float angle = atan2(elliptical.y, elliptical.x + .00001);
        float trail = exp2(-frac((phase - angle) / PzTau) * 6);
        float ticks = PzStroke(frac(angle * 80 / PzTau + t * .43) - .5, .081, .09);
        orbit += ticks * PzStroke(abs(path) - .024, .007, c.pixel) * .57;
        float2 center = radius * float2(cos(phase), sin(phase) * tilt);
        float2 delta = q - center;
        float size = .042 + .067 * hash + .012 * beat;
        float d = length(delta);
        float planet = 1.0 - smoothstep(size - c.pixel, size + c.pixel, d);
        float lit = saturate(.43 - dot(delta / size, normalize(center + .00001)) * .65);
        float2 satellite = delta - PzRotate(float2(size + .042, 0), c.time * 2 + i);
        float moon = 1.0 - smoothstep(.008 * design.w, .008 * design.w + c.pixel, length(satellite));
        float3 hue = lerp(c.cool, c.warm, hash);
        rgb += hue * (orbit * .84 + c.glow * .68 * PzGlow(d - size, 29));
        rgb += hue * (trail * (2.3 + beat) + .09) * PzGlow(path, 42) * c.light;
        rgb = lerp(rgb, hue * (.08 + 2 * lit), planet) + moon * c.light;
        rgb += hue * PzGlow(length(satellite), 41) * c.glow * design.w;
        mask += orbit + planet + moon + trail * PzGlow(path, 42);
    }
    return PzFinish(c, uv, lighting, finish, rgb, mask);
}
