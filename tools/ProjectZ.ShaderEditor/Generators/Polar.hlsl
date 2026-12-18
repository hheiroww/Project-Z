float4 PzPolar(float2 uv, float4 low, float4 high, float4 framing, float4 lighting,
    float4 motion, float4 response, float4 finish, float4 cycle, float pzClock, float4 design)
{
    PzContext c = PzBegin(uv, low, high, framing, lighting, motion, response, finish, cycle, pzClock);
    float2 p = c.p / c.scale;
    float t = c.time;
    float r = length(p);
    float angle = atan2(p.x, -p.y + .000001);
    float spin = t * design.w * .43;
    float a = frac(angle / PzTau + spin + 1);
    float n = clamp(round(design.y * .5) * 2, 12, 192);
    float sector = a * n;
    float f = abs((floor(sector) + .5) / n * 2 - 1);
    float amp = PzSpectrum(f) * c.amplitude;
    float memory = PzHistory(f, .45) * c.amplitude;
    float core = clamp(design.x, .05, .85);
    float petal = sin(6 * angle + 2 * t + .82 * sin(3 * angle - c.phase));
    float ripple = .5 + .5 * cos(9 * angle - 2.3 * t + petal);
    float breath = sin(3 * angle + c.phase * 2 + c.seed);
    float base = core * (1.0 + .1 * c.pulse + .085 * c.flow * breath);
    base += (.028 * c.flow + .036 * c.warp) * petal;
    float len = .072 + .67 * amp + c.flow * (.12 * ripple + .052 * (breath + 1));
    float h = r - base;
    float cell = abs(frac(sector) - .5) - .5 * (1 - saturate(design.z));
    float d = max(cell * PzTau * max(.03, r) / n, max(-h, h - len));
    float aa = c.pixel / c.scale;
    float shape = 1 - smoothstep(-aa, aa, d);
    float steps = lerp(1, .48 + .52 * smoothstep(.06, .34, frac(h * 44 * c.density)), c.detail);
    float3 color = lerp(c.cool, c.warm, saturate(h * 1.84 + amp * .43 + ripple * .2));
    float3 rgb = color * (shape * steps + .4 * c.glow * PzGlow(max(d, 0), 34));
    float rim = PzGlow(h - len, 88) * (.67 + amp) + PzGlow(h + .025, 94);
    float bead = PzGlow(h - len - .055 - .32 * memory, 117) * PzGlow(frac(sector) - .5, 6);
    rgb += (c.warm + .16) * (rim + 3 * bead * c.detail) * c.light;
    // Ribbons orbit in both directions outside the bars, like a long exposure.
    float orbit = .79 + .12 * sin(5 * angle - t + petal) + .19 * breath + .12 * memory;
    float halo = PzGlow(h - orbit * .62, 42) + .51 * PzGlow(h - orbit, 35);
    float rays = pow(.5 + .5 * sin(18 * angle + r * 6 - t * 2.3), 5);
    float haze = smoothstep(-.2, .12, h) * PzGlow(h - .24, 2.2);
    rgb += c.cool * c.glow * haze * (.17 + .28 * rays + halo);
    rgb += color * halo * (.24 + .32 * c.pulse) * c.flow;
    return PzFinish(c, uv, lighting, finish, rgb, shape + rim + bead);
}
