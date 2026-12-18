float4 PzRibbon(float2 uv, float4 low, float4 high, float4 framing, float4 lighting,
    float4 motion, float4 response, float4 finish, float4 cycle, float pzClock, float4 design)
{
    PzContext c = PzBegin(uv, low, high, framing, lighting, motion, response, finish, cycle, pzClock);
    float2 p = c.p / c.scale;
    float x = p.x * .273 + .5;
    float t = c.time;
    float2 wave = PzWave(x) * (.52 * c.amplitude);
    float curl = sin(8.2 * x - 1.8 * t + .82 * cos(x * 4.8 + c.phase));
    float arch = (.19 * c.flow + .23 * c.warp) * curl + .09 * c.flow * sin(17 * x + t * 2.6);
    float spread = saturate(design.x) * (.57 + .27 * c.pulse);
    float twist = cos(x * 11 - t * 1.8 + .53 * curl);
    float2 a = wave + float2(-1, 1) * spread * (1.0 + c.flow * 1.78 * twist) + arch;
    float width = max(.0001, abs(a.y - a.x));
    float across = saturate((p.y - min(a.x, a.y)) / width);
    if (a.x > a.y) across = 1 - across;
    float2 edges = abs(a - p.y);
    float aa = c.pixel / c.scale;
    float inside = smoothstep(-aa, aa, min(p.y - min(a.x, a.y), max(a.x, a.y) - p.y));
    float count = clamp(round(design.y * c.density), 2, 64);
    float weave = across * count + .33 * sin(26 * x - 2.41 * t + 6 * across);
    float threads = inside * PzStroke(frac(weave) - .5, .083, clamp(aa * count / width, .04, .5));
    float w = clamp(design.z, .001, .08);
    float2 trace = 1.0 - smoothstep(w - aa, w + aa, edges);
    trace += c.glow * .72 * exp2(-edges * 23);
    float3 glass = lerp(c.cool, c.warm, across);
    float satin = .5 + .5 * cos(11 * across - 14 * x + t * 2.3);
    float shining = pow(.5 + .5 * sin(36 * x - 6 * t + 4 * across), 9);
    float3 rgb = glass * (inside * saturate(design.w) * (.39 + .73 * satin) + c.light * threads * (.34 + shining));
    rgb += (c.cool * trace.x + c.warm * trace.y) * (.72 + .6 * c.pulse + .79 * shining);
    // Soft echoes wrap around the live stereo traces at a slower tempo.
    float2 trail = a * float2(-.89, -.76) + .2 * sin(9 * x + t * 1.47) + float2(-.26, .26);
    float2 halo = exp2(-abs(p.y - trail) * 36);
    rgb += c.flow * c.glow * (c.cool * halo.y + c.warm * halo.x) * (.26 + .37 * satin);
    rgb += glass * c.glow * .14 * PzGlow(p.y - arch, 3);
    float mask = smoothstep(0, .035, x) * (1.0 - smoothstep(.965, 1, x));
    return PzFinish(c, uv, lighting, finish, rgb * mask, mask * (.34 * inside + trace.x + trace.y));
}
