float4 PzSkyline(float2 uv, float4 low, float4 high, float4 framing, float4 lighting,
    float4 motion, float4 response, float4 finish, float4 cycle, float pzClock, float4 design)
{
    PzContext c = PzBegin(uv, low, high, framing, lighting, motion, response, finish, cycle, pzClock);
    float2 p = float2(c.p.x, -c.p.y);
    float t = c.time;
    float baseLine = -1.0 + 2.0 * clamp(design.z, .05, .45);
    float h = p.y - baseLine;
    float ripple = sin(h * 97 + t * 3 + p.x * 2) * .006 + sin(h * 259 - t * 6) * .004;
    if (h < 0) p.x += ripple * (1.0 + 4.0 * c.warp) * (1.0 - 6.0 * h);
    float y = abs(h);
    float n = clamp(round(design.x * c.scale), 6, 128);
    float drift = c.flow * .23 * sin(c.phase);
    float column = (p.x * .275 + .5) * n;
    float id = floor(column);
    float pitch = frac((id + .5) / n);
    float amp = PzSpectrum(pitch) * c.amplitude;
    float rand = PzHash(id + c.seed);
    float pulse = .5 + .5 * sin(pitch * 18 - t * 1.73 + 1.3 * rand);
    float height = .13 + .27 * rand + .29 * pulse * c.flow + 1.26 * amp;
    float2 q = float2(frac(column), y);
    float edge = max((abs(q.x - .5) - .45) * 3.6 / n, y - height);
    float tower = 1.0 - smoothstep(-c.pixel, c.pixel, edge);
    float2 windows = q * float2(3, clamp(design.y, 5, 48) * c.density);
    float2 cell = abs(frac(windows) - .5);
    float room = PzHash2(floor(windows) + id * 37 + c.seed);
    float lit = smoothstep(.32, .51, room + .25 * sin(room * 19 + t * 2 + id));
    float light = (1.0 - smoothstep(.17, .41, max(cell.x, cell.y))) * lit;
    float3 color = lerp(c.cool, c.warm, saturate(rand + .36 * amp + .13 * pulse - .26));
    float antenna = PzGlow(length(float2((q.x - .5) / n * 3.5, y - height - .034)), 104) * step(.63, rand);
    float roof = PzGlow(y - height, 92) * (.77 + c.levels.z);

    // A second bank of buildings moves slowly in parallax beneath the aurora.
    float back = (p.x + drift) * n * .53;
    float backHeight = .18 + .55 * PzHash(floor(back) + 91 + c.seed) + .17 * sin(.7 * t + floor(back));
    float backdrop = (1 - smoothstep(-c.pixel, c.pixel, y - backHeight)) * step(.065, frac(back));
    float sky = PzFractal(float2(.86 * p.x - .17 * t + c.seed, y * 2.1 + .14 * sin(t)));
    float arc = y - 1.14 - .22 * sin(p.x * 1.76 - t * .73) - .42 * (sky - .5);
    float3 rgb = c.cool * (.41 * exp(-1.8 * y) + .07 * sky + .31 * PzGlow(arc, 6) * sky * c.flow);
    rgb += c.warm * .24 * PzGlow(y - .58 + .28 * sky, 4) * c.glow;
    rgb = lerp(rgb, c.cool * (.073 + .16 * PzGlow(y - backHeight, 48)), backdrop * .89);
    float border = PzGlow(q.x - .1, 18) * (.13 + .28 * pulse);
    rgb = lerp(rgb, color * (.056 + border + c.light * light * (.92 + amp) + roof), tower);
    rgb += c.warm * 4 * antenna * c.light * (.3 + pulse);
    rgb += color * c.glow * (.52 * roof + .12 * PzGlow(y - height, 9));
    rgb += c.warm * (.52 + c.pulse) * PzGlow(h, 115);
    if (h < 0) rgb *= saturate(design.w) * exp(h * 1.5) * (.92 + ripple * 29);
    return PzFinish(c, uv, lighting, finish, rgb, tower * (h < 0 ? .48 : .92));
}
