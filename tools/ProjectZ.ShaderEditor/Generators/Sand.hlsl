float4 PzSand(float2 uv, float4 low, float4 high, float4 framing, float4 lighting,
    float4 motion, float4 response, float4 finish, float4 design)
{
    PzContext c = PzBegin(uv, low, high, framing, lighting, motion, response, finish);
    float2 p = c.p / c.scale;
    float2 q = p * 1.63 + .06 * c.warp * sin(p.yx * 5 + c.time);
    float m = clamp(round(design.x), 1, 16);
    float n = clamp(round(design.y), 1, 16);
    float phase = .18 * c.time + c.seed;
    float a = sin(q.x * m + phase) * sin(q.y * n);
    float b = sin(q.y * m) * sin(q.x * n - phase);
    float eigen = a - b * (1.0 - .46 * c.levels.y) + .16 * sin(phase + q.x * q.y * 4);
    float nodes = exp2(-abs(eigen) / max(.01, design.z * .42 * (1.0 + c.levels.x * c.amplitude)));
    float count = 145 * (1 + c.detail) / max(.3, design.w);
    float2 cells = p * count + c.seed;
    float2 cell = floor(cells);
    float toss = PzHash2(cell);
    float2 jitter = float2(PzHash2(cell + 34), PzHash2(cell + 91)) - .5;
    float d = length(frac(cells) - .5 - jitter * .56);
    float grains = (1.0 - smoothstep(.15, .48, d)) * step(toss, c.density * (.016 + 1.45 * nodes));
    float spark = .58 + .42 * cos(toss * 61 + c.time * 4);
    float brushed = PzHash2(floor(p * float2(32, 1700)));
    float3 rgb = c.cool * (.032 + brushed * .036 + .21 * nodes * c.glow);
    rgb += c.warm * (grains * c.light * (1.1 + spark) + .26 * nodes);
    return PzFinish(c, uv, lighting, finish, rgb, grains + nodes * .36);
}
