float4 PzScope(float2 uv, float4 low, float4 high, float4 framing, float4 lighting,
    float4 motion, float4 response, float4 finish, float4 cycle, float pzClock, float4 design)
{
    PzContext c = PzBegin(uv, low, high, framing, lighting, motion, response, finish, cycle, pzClock);
    float2 p = c.p / c.scale;
    float t = c.time;
    float r = length(p);
    float aa = c.pixel / c.scale;
    float angle = atan2(p.y, p.x + .000001);
    float grid = PzStroke(r - .84, .003, aa) + .54 * PzStroke(r - .42, .002, aa);
    grid += .42 * PzStroke(min(abs(p.x), abs(p.y)), .002, aa);
    grid += .5 * PzStroke(abs(p.x) - abs(p.y), .0025, aa);
    float ticks = abs(frac(angle * 72 / PzTau) - .5);
    grid += PzStroke(ticks, .058, .025) * PzStroke(r - .815, .016, aa);
    grid *= saturate(design.z) * (1.0 - smoothstep(.84, .86, r));

    // Preserve the actual signed stereo plot even in silence. Keep motion
    // in the sweep, phosphor lighting and separate left/right edge monitors.
    float gain = clamp(design.x, .1, 3) * .58 * c.amplitude;
    float w = clamp(design.y, .001, .08) * max(.01, c.density);
    float d = 10;
    float age = 0;
    [branch] if (r < 1.42 * gain + .25 + w)
    {
        float2 previous = PzWave(0) * gain;
        float2 q = PzRotate(p, -.78539816);
        [loop] for (int i = 1; i < 128; i++)
        {
            float2 xy = PzWave(i / 127.0) * gain;
            float dist = PzSegment(q, previous, xy);
            if (dist <= d) { d = dist; age = i / 127.0; }
            previous = xy;
        }
    }
    float trace = PzStroke(d, w, aa) * (1.0 + c.light);
    trace += c.glow * (.63 * PzGlow(d, 24) + .21 * PzGlow(d, 9));
    trace *= lerp(age * age, 1.0, saturate(design.w));

    float scan = frac((angle - t * 1.9 - c.phase) / PzTau);
    float sweep = exp2(-scan * 13) * smoothstep(.02, .54, r) * (1 - smoothstep(.84, .88, r));
    float amp = PzSpectrum(abs(angle) * 2 / PzTau) * c.amplitude;
    float ring = .89 + c.flow * .03 * sin(8 * angle + 3 * t) + .12 * amp;
    float rim = PzGlow(r - ring, 71) + .28 * PzGlow(r - ring, 16);
    float beacon = pow(.5 + .5 * cos(4 * angle + 3 * t), 7);
    float3 rgb = c.cool * (.42 * grid + c.flow * sweep * (.22 + .34 * grid));
    rgb += lerp(c.cool, c.warm, age * .59) * trace;
    rgb += lerp(c.cool, c.warm, beacon) * rim * (.35 + .71 * beacon + .42 * c.pulse);

    float v = p.y * .54 + .5;
    float2 pair = PzWave(v);
    float channel = p.x < 0 ? pair.x : pair.y;
    float dx = abs(p.x) - 1.32;
    float side = PzGlow(dx - channel * gain * .52, 63);
    float blip = PzGlow(frac(v - .54 * t) - .5, 23);
    float mask = smoothstep(0, .12, v) * (1 - smoothstep(.88, 1, v)) * smoothstep(.88, 1.05, abs(p.x));
    rgb += mask * c.detail * (c.cool * (.11 * PzGlow(dx, 6) + side * .49) + c.warm * blip * side * 1.7);
    return PzFinish(c, uv, lighting, finish, rgb, grid * .4 + trace + rim * .45);
}
