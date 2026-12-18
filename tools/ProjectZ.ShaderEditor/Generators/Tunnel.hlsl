float4 PzTunnel(float2 uv, float4 low, float4 high, float4 framing, float4 lighting,
    float4 motion, float4 response, float4 finish, float4 cycle, float pzClock, float4 design)
{
    PzContext c = PzBegin(uv, low, high, framing, lighting, motion, response, finish, cycle, pzClock);
    float t = c.time;
    // Move the vanishing point and bend the tunnel axis. Depth is evaluated
    // in camera space so moving the camera never resets the spectral history.
    float2 bend = c.flow * float2(.29 * sin(c.phase * 2), .18 * cos(c.phase * 3));
    float2 p = c.p - bend;
    p += c.flow * smoothstep(0, 1.5, length(p)) * float2(.12 * sin(1.2 * t), .15 * cos(1.4 * t));
    float r = max(.015, length(p));
    float a = atan2(p.y, p.x + .000001) / PzTau;
    float depth = clamp(design.x, .2, 3.0) / r;
    float z = depth + t * 1.56 + .23 * c.pulse;
    a += .044 * clamp(design.y, -3, 3) * z + .058 * c.warp * sin(6 * r - t);
    a += c.flow * .033 * sin(.93 * depth + t * 1.1);
    float f = 1.0 - abs(2.0 * frac(a + .5) - 1.0);
    float age = saturate((depth - .42) * .135);
    float amp = PzHistory(f, age) * c.amplitude;
    float ripple = c.flow * (.12 * sin(6 * PzTau * a - 2 * t) + .08 * cos(3 * PzTau * a + depth));
    float radial = z + amp * .44 + ripple;
    float rings = frac(radial) - .5;
    float spokeCount = clamp(round(design.z * c.scale), 4, 160);
    float spokes = frac(a * spokeCount) - .5;
    float aa = min(.4, .65 * c.pixel * depth / r);
    float ridge = PzStroke(rings, clamp(design.w, .005, .12) * c.density, aa);
    float lines = PzStroke(spokes, .016 + .024 * c.detail, min(.4, .68 * c.pixel * spokeCount / (r * PzTau)));
    float beam = pow(.5 + .5 * cos(5 * PzTau * a + 2.2 * t - .65 * depth), 4);
    float streak = PzGlow(frac(.29 * z + .21 * t + .37 * sin(6 * PzTau * a)) - .5, 14);
    float3 tone = lerp(c.cool, c.warm, saturate(.5 + .43 * sin(3 * PzTau * a + depth * .53 - c.phase) + .19 * amp));
    float ribs = ridge + .3 * c.detail * PzGlow(rings - .13, 49);
    float rails = lines * (.27 + .92 * beam + 1.1 * streak);
    float bloom = .65 * PzGlow(rings, 11) + .25 * PzGlow(spokes, 9) + .13 * beam;
    float lights = ribs + rails + c.glow * bloom;
    float3 rgb = tone * lights * (.73 + 1.42 * amp + .32 * c.pulse);
    rgb += (tone + .42) * c.light * (ridge * lines + streak * PzGlow(spokes, 6) * 1.3);
    float fog = smoothstep(.055, .44, r) * (1 - smoothstep(1.53, 2.94, r));
    rgb *= fog;
    rgb += c.cool * c.glow * .39 * PzGlow(r - .105, 8);
    return PzFinish(c, uv, lighting, finish, rgb, lights * fog);
}
