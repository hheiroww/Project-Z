float4 PzSand(float2 uv, float4 low, float4 high, float4 framing, float4 lighting,
    float4 motion, float4 response, float4 finish, float4 cycle, float pzClock, float4 design)
{
    PzContext c = PzBegin(uv, low, high, framing, lighting, motion, response, finish, cycle, pzClock);
    float t = c.time;
    float beat = c.pulse * c.amplitude;
    float2 p = c.p / c.scale;
    float r = length(p);
    float wave = sin(r * 8 - t * 4 + c.seed);
    float2 plate = PzRotate(p, c.flow * (.38 * sin(c.phase) + .11 * wave));
    float2 ripple = sin(plate.yx * 4 + t * float2(1.7, -1.9)) * (.7 + .3 * wave);
    float2 q = plate * (1.84 + .18 * beat) + ripple * (.09 * c.warp + .12 * c.flow);
    float m = clamp(round(design.x), 1, 16);
    float n = clamp(round(design.y), 1, 16);
    float phase = 1.19 * t + c.seed;
    float a = sin(q.x * m + phase) * sin(q.y * n - .71 * phase);
    float b = sin(q.y * m + .37 * phase) * sin(q.x * n - phase);
    float eigen = a - b * (1.0 - .41 * c.levels.y) + .19 * sin(phase + q.x * q.y * 4);
    float resonance = cos((n + 1) * q.x) * cos((m + 1) * q.y);
    eigen += resonance * (.38 * c.flow * sin(2.7 * t) + .34 * beat);
    float width = max(.01, design.z * .46 * (1 + c.levels.x * c.amplitude));
    float nodes = exp2(-abs(eigen) / width);
    float bands = PzGlow(abs(eigen) - width * (2.8 + wave), 22);
    float count = 106 * (1 + c.detail) / max(.3, design.w);
    float2 cells = (p + c.flow * (.08 * ripple + .025 * plate * wave)) * count + c.seed;
    float2 cell = floor(cells);
    float toss = PzHash2(cell);
    float2 jitter = float2(PzHash2(cell + 34), PzHash2(cell + 91)) - .5;
    float d = length(frac(cells) - .5 - jitter * .56);
    float grains = (1 - smoothstep(.1, .53, d)) * smoothstep(toss - .08, toss + .08, c.density * (.03 + 1.58 * nodes + .2 * bands));
    float spark = .6 + .4 * cos(toss * 61 + t * 6);
    float brushed = PzHash2(floor(p * float2(32, 1700)));
    float3 rgb = c.cool * (.044 + brushed * .057 + (bands * .82 + nodes * .52 + .14 * wave) * c.glow);
    rgb += c.warm * (grains * c.light * (1.6 + spark + beat) + .48 * nodes);
    rgb += c.light * PzGlow(eigen, 48) * (.11 + .3 * saturate(wave));
    return PzFinish(c, uv, lighting, finish, rgb, grains + nodes * .42 + .22 * bands);
}
