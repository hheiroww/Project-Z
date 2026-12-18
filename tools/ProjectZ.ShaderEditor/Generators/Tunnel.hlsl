float4 PzTunnel(float2 uv, float4 low, float4 high, float4 framing, float4 lighting,
    float4 motion, float4 response, float4 finish, float4 design)
{
    PzContext c = PzBegin(uv, low, high, framing, lighting, motion, response, finish);
    float2 p = c.p;
    float r = max(.015, length(p));
    float a = atan2(p.y, p.x + .000001) / PzTau;
    float z = clamp(design.x, .2, 3.0) / r + c.time * (.78 + .18 * c.levels.x);
    a += .042 * clamp(design.y, -3, 3) * z + .05 * c.warp * sin(6 * r - c.time);
    float f = 1.0 - abs(2.0 * frac(a + .5) - 1.0);
    float age = frac(floor(z) / 16);
    float amp = PzHistory(f, age) * c.amplitude;
    float radial = z + amp * .41;
    float rings = abs(frac(radial) - .5);
    float spokeCount = clamp(round(design.z * c.scale), 4.0, 160.0);
    float spokes = abs(frac(a * spokeCount) - .5);
    float aa = min(.35, c.pixel * .5 / (r * r));
    float ridge = PzStroke(rings, clamp(design.w, .005, .12) * c.density, aa);
    float lines = PzStroke(spokes, .009 + .017 * c.detail, min(.4, aa * spokeCount * r / PzTau));
    float lights = ridge + .4 * lines + c.glow * (.5 * PzGlow(rings, 12) + .17 * PzGlow(spokes, 9));
    float3 tone = lerp(c.cool, c.warm, saturate(.52 + .42 * sin(3 * PzTau * a + z * .27) + .3 * amp));
    float3 rgb = lights * tone * (.5 + 1.8 * amp) + ridge * lines * c.light * (1.0 + amp);
    float fog = smoothstep(.06, .56, r) * (1 - smoothstep(1.22, 2.7, r));
    return PzFinish(c, uv, lighting, finish, rgb * fog, lights * fog);
}
