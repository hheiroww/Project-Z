float4 PzHarp(float2 uv, float4 low, float4 high, float4 framing, float4 lighting,
    float4 motion, float4 response, float4 finish, float4 design)
{
    PzContext c = PzBegin(uv, low, high, framing, lighting, motion, response, finish);
    float2 p = c.p / c.scale;
    float y = (p.y + .84) / 1.68;
    float taper = max(.16, 1.0 - saturate(design.y) * (1.0 - y));
    float n = clamp(round(design.x * c.density), 4, 96);
    float x = (p.x / taper * .30 + .5) * n;
    float f = (floor(x) + .5) / n;
    float amp = PzSpectrum(f) * c.amplitude;
    float displacement = sin(saturate(y) * 3.14159265 * round(design.w)) * (.02 + .33 * amp);
    float d = abs(frac(x) - .5 - displacement * sin(c.time * 22 + f * 13) * (1.0 + .5 * c.warp));
    float extent = step(0, y) * step(y, 1) * step(0, f) * step(f, 1);
    float laser = PzStroke(d, clamp(design.z, .003, .16), c.pixel * n * .19);
    float pointGlow = PzGlow(y - frac(c.time * .43 + PzHash(f * 113 + c.seed)), 49);
    float light = laser * (.52 + 2 * amp) + c.glow * PzGlow(d, 7) * (.19 + amp + pointGlow * c.light);
    float rail = PzStroke(abs(p.y) - .84, .009, c.pixel) * step(abs(p.x), 1.72 * taper);
    float3 rgb = lerp(c.cool, c.warm, f) * extent * light + c.warm * rail * (.4 + amp);
    return PzFinish(c, uv, lighting, finish, rgb, extent * laser + rail);
}
