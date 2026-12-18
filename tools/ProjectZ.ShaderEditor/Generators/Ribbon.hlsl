float4 PzRibbon(float2 uv, float4 low, float4 high, float4 framing, float4 lighting,
    float4 motion, float4 response, float4 finish, float4 design)
{
    PzContext c = PzBegin(uv, low, high, framing, lighting, motion, response, finish);
    float2 p = c.p;
    float x = p.x * .29 / c.scale + .5;
    float2 wave = PzWave(x);
    float arch = sin(x * PzTau + c.time) * c.warp * .23;
    float2 a = wave * c.amplitude * .62 + float2(-1, 1) * saturate(design.x) * .5 + arch;
    float across = (p.y - min(a.x, a.y)) / max(.0001, abs(a.y - a.x));
    float inside = step(0, across) * step(across, 1.0);
    float threadCount = clamp(round(design.y * c.density), 2, 64);
    float weave = abs(frac(across * threadCount - .17 * c.time) - .5);
    float threads = inside * PzStroke(weave, .065, .06);
    float2 edges = abs(a - p.y);
    float w = clamp(design.z, .001, .08);
    float2 trace = 1.0 - smoothstep(w - c.pixel, w + c.pixel, edges);
    trace += c.glow * .6 * exp2(-edges * 31);
    float3 glass = lerp(c.cool, c.warm, saturate(across));
    float3 rgb = glass * (inside * saturate(design.w) + c.light * threads * .5) + c.cool * trace.x + c.warm * trace.y;
    float mask = smoothstep(0, .03, x) * (1.0 - smoothstep(.97, 1, x));
    return PzFinish(c, uv, lighting, finish, rgb * mask, mask * (.34 * inside + trace.x + trace.y));
}
