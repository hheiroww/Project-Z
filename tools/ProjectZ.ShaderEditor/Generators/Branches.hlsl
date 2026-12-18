float4 PzBranches(float2 uv, float4 low, float4 high, float4 framing, float4 lighting,
    float4 motion, float4 response, float4 finish, float4 design)
{
    PzContext c = PzBegin(uv, low, high, framing, lighting, motion, response, finish);
    float2 p = c.p / c.scale;
    float frame = floor(c.time * clamp(design.w, 1, 25));
    float x = p.x / 1.5;
    float id = c.seed + frame;
    float jitter = (.22 + c.warp) * clamp(design.y, 0, 2) * c.amplitude * (1.0 + c.levels.w);
    float arc = (PzFractal(float2(x * 5.2, id)) - .5) * jitter * 2.7 * saturate(1.0 - x*x);
    float d = abs(p.y - arc);
    float width = clamp(design.z, .001, .05);
    float trunk = PzStroke(d, width, c.pixel) + c.glow * (.54 * PzGlow(d, 35) + .2 * PzGlow(d, 7));
    float forks = 0;
    int count = (int)clamp(round(design.x * c.density), 1, 22);
    [loop] for(int i = 0; i < count; i++)
    {
        float seed = PzHash(id * .73 + 19 * i);
        float root = seed * 1.75 - .88;
        float v = (x - root) / (.12 + .43 * PzHash(seed * 97));
        float base = (PzFractal(float2(root * 5.2, id)) - .5) * jitter * 2.7 * saturate(1.0 - root*root);
        float side = ((i & 1) == 0 ? 1.0 : -1.0);
        float y = base + side * v * (.27 + .35 * seed) + (PzNoise(float2(x * 35, id + i)) - .5) * jitter * saturate(v);
        float taper = saturate(1.0 - v) * step(0, v);
        forks += taper * PzGlow(p.y - y, 125);
    }
    float extent = 1.0 - smoothstep(.98, 1.0, abs(x));
    float contact = PzGlow(length(float2(abs(p.x) - 1.5, p.y)), 21);
    float3 rgb = c.cool * (trunk + forks * c.light) * extent + c.warm * (contact * 8 + extent * PzGlow(d, 125) * 2);
    return PzFinish(c, uv, lighting, finish, rgb, (trunk + forks) * extent + contact);
}
