float4 PzDiffraction(float2 uv, float4 low, float4 high, float4 framing, float4 lighting,
    float4 motion, float4 response, float4 finish, float4 cycle, float pzClock, float4 design)
{
    PzContext c = PzBegin(uv, low, high, framing, lighting, motion, response, finish, cycle, pzClock);
    float t = c.time;
    float2 p = c.p / c.scale + float2(1.23, 0);
    p -= c.flow * float2(.14 * sin(c.phase * 2), .24 * cos(c.phase + .6));
    float r = max(.0001, length(p));
    float angle = atan2(p.y, p.x + .00001);
    float arc = c.flow * (.17 * sin(r * 1.85 - 1.7 * t) + .09 * sin(4 * r - 2.3 * t + c.phase));
    float a = angle - arc - c.warp * .31 * sin(r * 2 - t) - .11 * c.pulse * sin(r * 3 - t);
    float aperture = clamp(design.w, .1, 1) * (1.22 + .09 * c.pulse);
    float opening = 1.0 - smoothstep(.62 * aperture, aperture, abs(a));
    float k = sin(a);
    float n = clamp(round(design.x * c.density), 2, 20);
    float frequency = clamp(design.y, 1, 18) + .75 * sin(t * .91) + c.amplitude * c.levels.y;
    float dispersion = saturate(design.z);
    float spectrum = PzSpectrum(saturate(.5 + .5 * a / aperture)) * c.amplitude;
    // Finite diffraction grating, with the removable singularity at each
    // principal maximum evaluated explicitly instead of leaving a dark seam.
    float3 phase = .5 * PzTau * k * frequency / (1.0 + float3(.26, 0, -.24) * dispersion);
    float3 denominator = abs(sin(phase));
    float3 energy = sin(n * phase) / max(.0001, n * denominator);
    energy = lerp(1.0, energy * energy, smoothstep(.0001, .001, denominator));
    float3 mantle = exp2(-denominator * (n * .94));
    float crest = pow(.5 + .5 * cos(r * 9 - t * 7.2 + 3 * k), 6);
    float ripple = sin(r * 26 - t * 12 + k * 7);
    float fog = PzFractal(float2(r * 1.6 - t * .8, k * 10 + .9 * sin(r - t)) + c.seed);
    float3 color = lerp(c.cool, c.warm, .5 + .5 * sin(6 * a + c.phase - r * 1.45));
    float3 rgb = (energy * 1.8 + mantle * c.glow * .86) * (.32 + color);
    rgb *= (.46 + .96 * fog + .67 * crest + spectrum) * (1.0 + .32 * c.pulse);
    rgb += color * fog * (.16 + c.detail * .14 * (1.0 + ripple)) * c.glow;
    rgb *= opening * exp(-.28 * r);
    // The incoming laser and its starburst anchor the source in the frame.
    float laser = step(p.x, 0) * (PzStroke(p.y, .006, c.pixel) + .34 * c.glow * PzGlow(p.y, 39));
    float flare = 7 * PzGlow(r, 32) + 1.45 * PzGlow(r, 8) * c.glow;
    rgb += (c.warm + .32) * (laser + flare) * c.light * (.89 + c.pulse);
    return PzFinish(c, uv, lighting, finish, rgb, laser + opening * max(energy.x, max(energy.y, energy.z)));
}
