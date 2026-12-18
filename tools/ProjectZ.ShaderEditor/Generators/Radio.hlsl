float4 PzRadio(float2 uv, float4 low, float4 high, float4 framing, float4 lighting,
    float4 motion, float4 response, float4 finish, float4 cycle, float pzClock, float4 design)
{
    PzContext c = PzBegin(uv, low, high, framing, lighting, motion, response, finish, cycle, pzClock);
    float2 p = c.p / c.scale;
    float t = c.time;
    float2 grid = abs(frac(p * 6) - .5);
    float chart = PzStroke(min(grid.x, grid.y), .012, .013) + 1.3 * PzGlow(length(grid), 15);
    float3 rgb = c.cool * .067 * chart * c.detail;
    float mask = 0;
    float sum = 0;
    int count = (int)clamp(round(design.x), 1, 6);
    [loop] for (int i = 0; i < count; i++)
    {
        float seed = PzHash(c.seed + 7 * i);
        float amp = PzSpectrum((i + .5) / count) * c.amplitude;
        float orbit = PzTau * i / count + .24 * sin(t * .8 + seed * 7) + c.phase * c.flow;
        float radius = count == 1 ? 0 : .65 + .2 * seed + .13 * sin(2 * orbit + t) + .1 * amp;
        float2 source = PzRotate(float2(radius, 0), orbit) * float2(1.39, .81);
        source += c.flow * float2(.21 * cos(1.14 * t + i), .14 * sin(t * .9 + 2 * i));
        float2 v = p - source;
        float d = length(v);
        float angle = atan2(v.y, v.x + .00001);
        float wave = d + .06 * c.warp * sin(v.y * 11 + t);
        wave += smoothstep(0, .38, d) * (.018 * c.flow + .022 * amp) * sin(5 * angle + 3 * d - 2 * t);
        float phase = wave / clamp(design.y, .08, .8) * c.density - t * 1.12 + seed - .18 * c.pulse;
        float offset = frac(phase) - .5;
        float width = clamp(design.z, .01, .48);
        float ring = PzStroke(offset, width, .021);
        float wake = PzGlow(offset + .16, 21) * .41 + PzGlow(offset, 8);
        float atten = exp(-d * clamp(design.w, .1, 4));
        float ray = frac((angle - t * 1.78 - seed * 5) / PzTau);
        float scan = exp2(-ray * 15);
        float3 color = lerp(c.cool, c.warm, .5 + .5 * cos(orbit + d * 1.9 - t));
        float power = .85 + .88 * amp + .42 * c.pulse;
        rgb += color * atten * ((ring + c.glow * .53 * wake) * power + scan * (.32 + ring));
        rgb += (color + .24) * c.light * (4 * PzGlow(d, 43) + PzGlow(d - .066, 140));
        sum += sin(PzTau * phase) * atten * power;
        mask += ring * atten;
    }
    // Intersections form bright constructive fringes between moving transmitters.
    rgb += c.warm * c.glow * .36 * sum * sum;
    rgb += c.cool * .14 * PzGlow(abs(sum) - .34, 16) * c.detail;
    return PzFinish(c, uv, lighting, finish, rgb, mask);
}
