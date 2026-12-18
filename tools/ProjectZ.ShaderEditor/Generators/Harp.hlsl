float4 PzHarp(float2 uv, float4 low, float4 high, float4 framing, float4 lighting,
    float4 motion, float4 response, float4 finish, float4 cycle, float pzClock, float4 design)
{
    PzContext c = PzBegin(uv, low, high, framing, lighting, motion, response, finish, cycle, pzClock);
    float2 p = c.p / c.scale;
    float t = c.time;
    // The two rails counter-rotate. Bow the entire string bed between them,
    // then solve for the nearest string before applying its local vibration.
    float tilt = .12 * c.flow * sin(c.phase + .6);
    float y = (p.y - p.x * tilt) / (1.74 + .1 * sin(t * .84)) + .5;
    float v = saturate(y);
    float span = sin(v * PzTau * .5);
    float fan = max(.16, 1.0 - saturate(design.y) * (1.0 - v));
    float sweep = c.flow * (.25 * sin(t * .8 + 2.6 * v) + .12 * sin(c.phase - 4 * v));
    sweep += span * (.12 + .26 * c.warp + .08 * c.pulse) * sin(4.2 * v - 2.1 * t + c.seed);
    float n = clamp(round(design.x * c.density), 4, 96);
    float x = ((p.x - sweep) / (3.54 * fan) + .5) * n;
    float f = (floor(x) + .5) / n;
    float amp = PzSpectrum(f) * c.amplitude;
    float harmonic = sin(v * PzTau * .5 * round(design.w));
    float wave = (.11 + .27 * amp) * harmonic * sin(9.4 * t - f * 23 + c.seed);
    wave += .07 * span * sin(6 * t + f * 16 + v * 8);
    float d = abs(frac(x) - .5 - clamp(wave, -.4, .4));
    float extent = step(0, f) * step(f, 1) * step(0, y) * step(y, 1);
    float aa = clamp(c.pixel * n / (5.4 * fan * c.scale), .004, .36);
    float beam = PzStroke(d, clamp(design.z, .003, .16), aa);
    float pickup = PzHash(f * 113 + c.seed);
    float pulse = abs(frac(v - t * (.42 + .15 * pickup) + .22 * sin(f * 9 - t) + pickup * .4) - .5);
    float crest = PzGlow(pulse, 32) + .32 * PzGlow(pulse - .07, 64);
    float chase = pow(.5 + .5 * cos(10 * f - 3.2 * t), 6);
    float hot = .54 + 1.8 * amp + chase * (.72 + c.pulse);
    float3 color = lerp(c.cool, c.warm, .5 + .5 * sin(f * 4.1 - 1.94 + .72 * sin(4 * v - t)));
    float3 rgb = color * (beam * hot + c.glow * PzGlow(d, 7) * (.4 + .52 * hot));
    rgb += (color + .38) * c.light * crest * PzGlow(d, 6) * (1.35 + amp + c.pulse);
    rgb *= extent;
    float railDist = abs(abs(y - .5) - .5);
    float rail = PzStroke(railDist, .0045, c.pixel) + c.glow * .4 * PzGlow(railDist, 65);
    float sockets = PzGlow(railDist, 121) * PzGlow(d, 9) * (2.5 + hot);
    rgb += (rail * (.42 + chase) + sockets * c.light) * c.warm * step(0, f) * step(f, 1);
    float haze = PzNoise(float2(x * .38, v * 2.6 - t * .6));
    rgb += color * c.glow * haze * (.048 + .12 * chase) * PzGlow(p.x - sweep, .72);
    return PzFinish(c, uv, lighting, finish, rgb, extent * beam + rail * step(0, f) * step(f, 1));
}
