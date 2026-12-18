float4 PzPrism(float2 uv, float4 low, float4 high, float4 framing, float4 lighting,
    float4 motion, float4 response, float4 finish, float4 design)
{
    PzContext c = PzBegin(uv, low, high, framing, lighting, motion, response, finish);
    float r = length(c.p);
    float a = atan2(c.p.y, c.p.x + .00001);
    float n = clamp(round(design.x), 3, 18);
    float wedge = PzTau / n;
    a = abs(frac((a + c.time * design.w) / wedge + .5) - .5) * wedge;
    float2 q = PzRotate(float2(r,0), a + c.warp * sin(r * 4 + c.time));
    q = PzRotate(q, c.time * .25 + c.seed) * (2.8 + c.density) / c.scale;
    q.x += q.y * .57735;
    float2 tile = floor(q);
    float2 f = frac(q);
    float facetId = step(1.0, f.x + f.y);
    float h = PzHash2(tile + c.seed + facetId * .65);
    float edge = min(abs(f.x + f.y - 1), min(min(f.x, f.y), 1.0 - max(f.x, f.y)));
    float facet = smoothstep(0, clamp(design.y, .01, .4), edge);
    float wave = dot(f, float2(.89, -.54)) + h * 4 + c.time * .25 + c.amplitude * c.levels.y;
    float3 glass = lerp(c.cool, c.warm, .5 + .5 * sin(wave * 2 + h));
    float3 spectrum = .5 + .5 * cos(wave * 4 + float3(0, 2.1, 4.2));
    float sparkle = pow(saturate(cos(wave * 6 + c.time)), 23);
    float3 rgb = lerp(glass, spectrum, saturate(design.z)) * (.25 + h * .85) * (.4 + .6 * facet);
    rgb += glass * c.glow * PzGlow(edge, 56) + c.light * sparkle * (1 - facet * .6);
    return PzFinish(c, uv, lighting, finish, rgb, .67 + .33 * sparkle);
}
