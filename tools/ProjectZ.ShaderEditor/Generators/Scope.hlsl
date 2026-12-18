float4 PzScope(float2 uv, float4 low, float4 high, float4 framing, float4 lighting,
    float4 motion, float4 response, float4 finish, float4 design)
{
    PzContext c = PzBegin(uv, low, high, framing, lighting, motion, response, finish);
    // The diagonal is mono, a horizontal trace indicates opposite phase.
    float2 p = c.p / c.scale;
    float r = length(p);
    float grid = PzStroke(r - .86, .002, c.pixel) + .38 * PzStroke(r - .43, .002, c.pixel);
    grid += .32 * PzStroke(min(abs(p.x), abs(p.y)), .002, c.pixel);
    grid += .5 * PzStroke(abs(p.x) - abs(p.y), .0025, c.pixel);
    float ticks = abs(frac(atan2(p.y, p.x + .000001) * 48 / PzTau) - .5);
    grid += PzStroke(ticks, .038, .022) * PzStroke(r - .84, .019, c.pixel);
    grid *= saturate(design.z) * (1.0 - smoothstep(.86, .88, r));
    float d = 10.0;
    float age = 0;
    float gain = clamp(design.x, .1, 3) * .58 * c.amplitude;
    float2 previous = PzWave(0) * gain;
    float2 q = PzRotate(p, -.78539816);
    [loop] for (int i = 1; i < 128; i++)
    {
        float2 xy = PzWave(i / 127.0) * gain;
        float dist = PzSegment(q, previous, xy);
        if (dist <= d) { d = dist; age = i / 127.0; }
        previous = xy;
    }
    float w = clamp(design.y, .001, .08) * max(.01, c.density);
    float trace = PzStroke(d, w, c.pixel) * (1.0 + c.light);
    trace += .45 * c.glow * PzGlow(d, 27);
    trace *= lerp(age * age, 1.0, saturate(design.w));
    float3 rgb = c.cool * .27 * grid + lerp(c.cool, c.warm, age * .45) * trace;
    return PzFinish(c, uv, lighting, finish, rgb, grid * .4 + trace);
}
