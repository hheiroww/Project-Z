float4 PzPolar(float2 uv, float4 low, float4 high, float4 framing, float4 lighting,
    float4 motion, float4 response, float4 finish, float4 design)
{
    PzContext c = PzBegin(uv, low, high, framing, lighting, motion, response, finish);
    float r = length(c.p);
    float a = frac(atan2(c.p.x, -c.p.y + .000001) / PzTau + c.time * design.w * .15 + 1);
    float n = clamp(round(design.y * .5) * 2, 12, 192);
    float sector = a * n;
    float f = abs((floor(sector) + .5) / n * 2 - 1);
    float amp = PzSpectrum(f);
    float core = clamp(design.x, .05, .85) * c.scale;
    float len = (.07 + amp * .64 * c.amplitude) * c.scale;
    float base = core + .034 * c.warp * sin(a * PzTau * 6 + c.time * 2);
    float bar = max(abs(frac(sector) - .5) - .5 * (1 - saturate(design.z)), abs(r - base - len * .5) - len * .5);
    float shape = 1.0 - smoothstep(-c.pixel, c.pixel, bar);
    float steps = lerp(1.0, .64 + .36 * smoothstep(.06, .26, frac((r - base) * 42 * c.density)), c.detail);
    float3 color = lerp(c.cool, c.warm, saturate((r - base) * 1.7 + amp * .37));
    float neon = PzGlow(r - base - len, 67) * c.light + PzGlow(r - base + .032, 120);
    float3 rgb = color * (shape * steps + .4 * c.glow * PzGlow(max(bar, 0), 27)) + neon * c.warm;
    return PzFinish(c, uv, lighting, finish, rgb, shape + neon);
}
