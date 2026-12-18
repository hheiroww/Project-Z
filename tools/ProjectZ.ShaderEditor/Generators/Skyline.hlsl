float4 PzSkyline(float2 uv, float4 low, float4 high, float4 framing, float4 lighting,
    float4 motion, float4 response, float4 finish, float4 design)
{
    PzContext c = PzBegin(uv, low, high, framing, lighting, motion, response, finish);
    float2 p = float2(c.p.x, -c.p.y);
    float baseLine = -1.0 + 2.0 * clamp(design.z, .05, .45);
    float h = p.y - baseLine;
    float ripple = sin(h * 97 + c.time * 3 + p.x * 2) * .006 + sin(h * 259 - c.time * 6) * .004;
    if (h < 0) p.x += ripple * (1.0 + 4.0 * c.warp) * (1.0 - 6.0 * h);
    float n = clamp(round(design.x * c.scale), 6, 128);
    float column = (p.x * .285 + .5) * n;
    float id = floor(column);
    float pitch = frac((id + .5) / n);
    float amp = PzSpectrum(pitch);
    float rand = PzHash(id + c.seed);
    float height = .08 + .14 * rand + 1.44 * c.amplitude * amp;
    float2 q = float2(frac(column), abs(h));
    float edge = max(abs(q.x - .5) - .46, q.y - height);
    float tower = 1.0 - smoothstep(-c.pixel, c.pixel, edge);
    float2 windows = q * float2(3, clamp(design.y, 5, 48) * c.density);
    float2 cell = abs(frac(windows) - .5);
    float lit = step(.32, PzHash2(floor(windows) + id * 37 + c.seed));
    float light = (1.0 - smoothstep(.23, .39, max(cell.x, cell.y))) * lit;
    float3 color = lerp(c.cool, c.warm, saturate(rand + .38 * amp - .21));
    float antenna = PzGlow(length(float2((q.x - .5) / n * 3.5, q.y - height - .035)), 130) * step(.63, rand);
    float roof = PzGlow(q.y - height, 80) * (.7 + c.levels.z);
    float3 rgb = color * tower * (.12 + c.light * light * (1.0 + amp) + roof) + antenna * c.warm * 5;
    rgb += c.cool * c.glow * (.1 * exp(-3 * q.y) + .35 * roof);
    if (h < 0) rgb *= saturate(design.w) * exp(h * 2) * (.8 + ripple * 23);
    return PzFinish(c, uv, lighting, finish, rgb, tower * (h < 0 ? .48 : .92));
}
