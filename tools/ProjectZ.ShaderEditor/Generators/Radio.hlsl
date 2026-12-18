float4 PzRadio(float2 uv, float4 low, float4 high, float4 framing, float4 lighting,
    float4 motion, float4 response, float4 finish, float4 design)
{
    PzContext c = PzBegin(uv, low, high, framing, lighting, motion, response, finish);
    float2 p = c.p / c.scale;
    float2 grid = abs(frac(p * 6) - .5);
    float3 rgb = c.cool * .085 * PzStroke(min(grid.x, grid.y), .007, .008);
    float mask = 0;
    float sum = 0;
    int count = (int)clamp(round(design.x), 1, 6);
    [loop] for (int i = 0; i < count; i++)
    {
        float seed = PzHash(c.seed + 7 * i);
        float2 source = PzRotate(float2(count == 1 ? 0.0 : .63 + .2 * seed, 0), PzTau * i / count + .18 * sin(c.time * .58 + seed));
        float2 v = p - source;
        float d = length(v);
        float radius = d + .07 * c.warp * sin(v.y * 11 + c.time);
        float phase = radius / clamp(design.y, .08, .8) * c.density - c.time * .76 + seed;
        float ring = PzStroke(frac(phase) - .5, clamp(design.z, .01, .48), .018);
        float atten = exp(-d * clamp(design.w, .1, 4));
        float3 color = lerp(c.cool, c.warm, seed);
        float pulse = (.78 + c.amplitude * c.levels.x) * ring;
        rgb += color * atten * (pulse + c.light * 4 * PzGlow(d, 54));
        sum += sin(PzTau * phase) * atten;
        mask += ring * atten;
    }
    rgb += c.warm * c.glow * .32 * sum * sum;
    return PzFinish(c, uv, lighting, finish, rgb, mask);
}
