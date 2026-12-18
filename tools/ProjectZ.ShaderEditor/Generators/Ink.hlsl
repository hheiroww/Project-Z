float4 PzInk(float2 uv, float4 low, float4 high, float4 framing, float4 lighting,
    float4 motion, float4 response, float4 finish, float4 design)
{
    PzContext c = PzBegin(uv, low, high, framing, lighting, motion, response, finish);
    float2 p = c.p / c.scale;
    float t = .23 * c.time;
    float2 q = p * (2.2 / clamp(design.x, .1, 2));
    float2 curl = float2(PzFractal(q + float2(c.seed, t)), PzFractal(q.yx + float2(-t, 19.5))) - .5;
    q += (c.warp + clamp(design.y, 0, 2)) * curl * 3;
    float2 drift = float2(.35 * sin(t * 2 + p.y), t);
    float l = PzFractal(q * 1.74 - drift);
    float r = PzFractal(q.yx * 1.81 + drift + 27);
    float2 v = p + curl * .58;
    float spread = (c.density + c.levels.x * c.amplitude * .25) * .55;
    float2 dye = float2(l + spread - length(v + float2(.43, -.14)), r + spread - length(v - float2(.42, -.16)));
    dye = smoothstep(.16, .76, dye);
    float2 pools = pow(dye, clamp(design.w, .2, 3));
    float fiber = PzHash2(floor(uv / max(.00001, TexelSize)));
    float3 paper = float3(1, .94, .82) * saturate(design.z) * (1.47 + .14 * fiber);
    float3 rgb = lerp(paper, c.cool * (.35 + c.light * l), pools.x);
    rgb = lerp(rgb, c.warm * (.22 + r), pools.y * .92);
    rgb += c.glow * .15 * (PzGlow(dye.x - .52, 41) + PzGlow(dye.y - .52, 41));
    float mask = max(dye.x, dye.y);
    if (finish.x >= .5) rgb *= mask;
    return PzFinish(c, uv, lighting, finish, rgb, mask);
}
