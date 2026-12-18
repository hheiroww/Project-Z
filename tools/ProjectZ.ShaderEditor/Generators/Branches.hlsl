float4 PzBranches(float2 uv, float4 low, float4 high, float4 framing, float4 lighting,
    float4 motion, float4 response, float4 finish, float4 cycle, float pzClock, float4 design)
{
    PzContext c = PzBegin(uv, low, high, framing, lighting, motion, response, finish, cycle, pzClock);
    float2 p = c.p / c.scale;
    float t = c.time;
    float beat = c.pulse * c.amplitude;
    float frame = t * clamp(design.w, 1, 25) * .26;
    p = PzRotate(p, .29 * c.flow * sin(t * 1.54));
    float x = p.x / 1.5;
    float id = c.seed + frame;
    float jitter = (.5 + c.warp) * clamp(design.y, 0, 2) * c.amplitude * (1.0 + .31 * beat);
    float arc = ((PzFractal(float2(x * 5.2, id)) - .5) * jitter * 2.7 + .29 * c.flow * sin(x * 6 - t * 4)) * saturate(1.0 - x*x);
    float d = abs(p.y - arc);
    float width = clamp(design.z, .001, .05);
    float trunk = PzStroke(d, width, c.pixel) + c.glow * (.9 * PzGlow(d, 29) + .52 * PzGlow(d, 6));
    float sheath = PzGlow(d - abs(sin(x * 16 + t * 5)) * .13 * (1 - saturate(x*x)), 93);
    trunk += sheath * .83;
    float forks = 0;
    int count = (int)clamp(round(design.x * c.density), 1, 22);
    [loop] for(int i = 0; i < count; i++)
    {
        float seed = PzHash(c.seed * .73 + 19 * i);
        float root = seed * 1.66 - .85 + .095 * sin(frame + i);
        float v = (x - root) / (.12 + .43 * PzHash(seed * 97));
        float base = ((PzFractal(float2(root * 5.2, id)) - .5) * jitter * 2.7 + .29 * c.flow * sin(root * 6 - t * 4)) * saturate(1.0 - root*root);
        float side = ((i & 1) == 0 ? 1.0 : -1.0);
        float y = base + side * v * (.47 + .53 * seed) + (PzNoise(float2(x * 35, id + i)) - .5) * jitter * saturate(v);
        float taper = saturate(1.0 - v) * step(0, v);
        float branch = p.y - y;
        float twig = branch + side * max(0, v - .41) * (.78 + .49 * cos(id * 2 + i));
        forks += taper * (PzGlow(branch, 93) + .56 * PzGlow(branch, 16) + .91 * PzGlow(twig, 87));
    }
    float extent = 1.0 - smoothstep(.98, 1.0, abs(x));
    float contact = PzGlow(length(float2(abs(p.x) - 1.5, p.y)), 21);
    float3 rgb = c.cool * (trunk + forks * c.light) * extent + c.warm * (contact * 8 + extent * PzGlow(d, 125) * 2);
    float2 storm = p * 1.83 + float2(.63 * t, -.39 * t);
    float billow = PzFractal(storm + 2.5 * PzFractal(storm.yx * 1.6 + .45 * t));
    float flare = pow(saturate(.5 + .5 * cos(x * 8 - t * 8)), 5);
    rgb += lerp(c.cool, c.warm, billow * .67) * billow * billow * (.21 + 1.07 * PzGlow(d, 2.9) + .27 * beat);
    rgb += c.warm * extent * (trunk + forks) * (.31 + .74 * flare + .29 * beat);
    return PzFinish(c, uv, lighting, finish, rgb, (trunk + forks) * extent + contact);
}
