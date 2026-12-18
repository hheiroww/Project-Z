float4 PzWaterfall(float2 uv, float4 low, float4 high, float4 framing, float4 lighting,
    float4 motion, float4 response, float4 finish, float4 cycle, float pzClock, float4 design)
{
    PzContext c = PzBegin(uv, low, high, framing, lighting, motion, response, finish, cycle, pzClock);
    float2 p = c.p / c.scale;
    float t = c.time;
    float edgeWidth = clamp(design.z, .001, .04);
    float aa = c.pixel / c.scale;
    float3 rgb = c.cool * c.glow * (.13 * PzGlow(p.y + .48, 4) + .04 * PzGlow(p.x, 2));
    float opacity = 0;
    // Build the surface back-to-front. Sample the spectrum at the displaced
    // row position to keep the mesh travelling even between audio updates.
    [loop] for (int i = 15; i >= 0; i--)
    {
        float age = i / 15.0;
        float z = age + .016 * c.flow * sin(7 * age - 2.2 * t);
        float k = max(.15, 1.0 - saturate(design.x) * z);
        float sway = z * (.34 * c.warp + .21 * c.flow * sin(c.phase * 2));
        float x = (p.x - sway) * .272 / k + .5;
        float amp = PzHistory(x, z) * c.amplitude;
        float baseY = .97 - 1.39 * z + (x - .5) * clamp(design.y, -.4, .4);
        float swell = sin(x * 11 - 1.9 * t + 5.8 * z + c.seed);
        float swell2 = sin(x * 23 + 2.1 * t - 8 * z + swell);
        float tide = c.flow * (.16 + .124 * swell + .072 * swell2);
        float height = (.045 + .73 * amp + tide + .083 * c.pulse * (1 + swell)) * k;
        float d = p.y - baseY + height;
        float extent = smoothstep(0, .05, x) * (1.0 - smoothstep(.95, 1.0, x));
        float solid = smoothstep(-aa, aa, d) * step(p.y, baseY + .026) * extent;
        float ridge = PzStroke(d, edgeWidth * c.density, aa);
        float sparkle = PzGlow(frac(x * 7 - t * .59 + z * 1.7) - .5, 14);
        float lines = PzGlow(frac(x * 48) - .5, 12) * c.detail * PzGlow(d, 13);
        float light = ridge * c.light * (1.12 + sparkle) + c.glow * (.57 * PzGlow(d, 31) + .21 * lines);
        float hot = saturate(amp * 1.37 + .27 * z + tide * 1.28 - .12);
        float3 color = lerp(c.cool, c.warm, hot);
        float fade = 1.0 - z * saturate(design.w);
        rgb = lerp(rgb, color * (.051 + .18 * amp + .15 * lines), solid * .91);
        rgb += (color + .1 * sparkle) * light * extent * fade;
        opacity = max(opacity, extent * max(ridge, .75 * solid));
    }
    return PzFinish(c, uv, lighting, finish, rgb, opacity);
}
