float4 PzFireworks(float2 uv, float4 low, float4 high, float4 framing, float4 lighting,
    float4 motion, float4 response, float4 finish, float4 design)
{
    PzContext c = PzBegin(uv, low, high, framing, lighting, motion, response, finish);
    float2 p = c.p / c.scale;
    float3 rgb = 0;
    float mask = 0;
    int count = (int)clamp(round(design.x), 1, 9);
    float rays = clamp(round(design.y * c.density), 5, 96);
    // The most recent low-frequency attack launches a separate foreground shell.
    // Its age comes from the supplied history, independent of the display's frame rate.
    float attack = c.levels.w;
    float launchAge = 0;
    float previous = PzHistory(.23, 0);
    [loop] for(int j = 1; j < 16; j++)
    {
        float delayed = PzHistory(.23, j / 15.0);
        float strength = saturate((previous - delayed) * 3.5) * (1.0 - j / 16.0);
        if (strength > attack) { attack = strength; launchAge = j / 16.0; }
        previous = delayed;
    }
    float2 front = p + float2(.29, .19 - .28 * launchAge * launchAge);
    float f = atan2(front.y, front.x + .00001) / PzTau + .5;
    float d0 = length(front);
    float shell = (.12 + .7 * launchAge) * (.78 + .22 * PzHash(floor(f * rays) + c.seed));
    float streak = PzGlow((frac(f * rays) - .5) * d0, 34) * PzGlow(d0 - shell, 12);
    rgb += c.warm * attack * c.light * (streak * 4 + PzGlow(d0, 21) * c.glow);
    mask += attack * streak;
    [loop] for(int i = 0; i < count; i++)
    {
        float phase = c.time * .59 + i * .613;
        float age = frac(phase);
        float seed = c.seed + floor(phase) * 115 + i * 32;
        float2 origin = (float2(PzHash(seed), PzHash(seed + 31)) - .5) * float2(2.57, 1.36) - float2(0, .19);
        float2 q = p - origin;
        q.y -= clamp(design.z, 0, 2) * age * age;
        float a = atan2(q.y, q.x + .00001) / PzTau + .5;
        float radial = a * rays + c.warp * sin(age * 3 + a * 4);
        float key = floor(radial);
        float rand = PzHash(key + seed);
        float drive = c.levels.w + PzHistory(frac(i * .257), age) * .87;
        float radius = (1.0 - exp(-age * 3)) * (.39 + .4 * rand) * (1.0 + drive * c.amplitude * .32);
        float d = length(q);
        float arc = abs(frac(radial) - .5) * PzTau * max(.05, d) / rays;
        float head = PzGlow(length(float2(arc, radius - d)), 108);
        float tail = saturate(1.0 - (radius - d) / clamp(design.w, .01, .65)) * step(d, radius) * PzGlow(arc, 194);
        float pulse = .65 + .35 * sin(rand * 27 + c.time * 19);
        float sparks = (head * 3.0 + tail * pulse) * (1.0 - age * age) * (1.0 + drive);
        float3 color = lerp(c.cool, c.warm, PzHash(seed + 73));
        rgb += color * c.light * sparks * (1.0 + drive);
        rgb += c.glow * color * (PzGlow(d, 18) * exp(-age * 11) * 4 + .07 * PzGlow(d - radius, 12) * (1.0 - age));
        mask += sparks;
    }
    return PzFinish(c, uv, lighting, finish, rgb, mask);
}
