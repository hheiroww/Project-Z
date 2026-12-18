float4 PzOrigami(float2 uv, float4 low, float4 high, float4 framing, float4 lighting,
    float4 motion, float4 response, float4 finish, float4 cycle, float pzClock, float4 design)
{
    PzContext c = PzBegin(uv, low, high, framing, lighting, motion, response, finish, cycle, pzClock);
    float2 p = c.p / c.scale;
    float r = length(p);
    float t = c.time;
    float beat = c.pulse * c.amplitude;
    float a = atan2(p.y, p.x + .00001) + c.warp * r + c.flow * .24 * sin(4.4 * r - 2.3 * t);
    float folds = cos(16 * a - 3 * t) * sin(12 * r - 2.2 * t);
    float3 rgb = lerp(c.cool, c.warm, .38 + .28 * folds) * (.18 + .12 * folds + .19 * PzGlow(folds, 11));
    float2 flakes = PzRotate(p, c.phase) * 5 + t * float2(.6, 1.23);
    float2 chip = PzRotate(frac(flakes) - .5, sin(3 * t + 7 * PzHash2(floor(flakes))));
    rgb += c.warm * smoothstep(.63, 1, PzHash2(floor(flakes))) * PzGlow(abs(chip.x) + .5 * abs(chip.y), 13);
    float alpha = 0;
    int count = (int)clamp(round(design.y * c.density), 1, 10);
    [loop] for (int i = 0; i < count; i++)
    {
        float layer = i / (float)count;
        float n = clamp(round(design.x) - floor(3 * layer), 3, 20);
        float wave = sin(t * 2.4 - 6 * layer);
        float turn = a / PzTau + i * .077 + t * (.057 + .109 * layer) + c.flow * .072 * wave;
        float x = frac(turn * n + .5) - .5;
        float opening = saturate(design.w + .31 * wave * c.flow + .27 * beat);
        float blade = r / ((.59 + 1.08 * opening) * (1.0 - layer * .92));
        float side = abs(x) * 2.0;
        float boundary = max(blade + side * .39 - 1.0, side - .66 - blade * .7);
        float mask = 1.0 - smoothstep(-c.pixel, c.pixel, boundary);
        float fold = saturate(design.z) * sign(x) * (.32 + .31 * cos(floor(turn * n + .5) * PzTau / n + i + t * 2.5));
        float crease = PzGlow(side, 17) + .58 * PzGlow(blade + side * .4 - .78, 29);
        float3 paper = lerp(c.cool, c.warm, saturate(.78 * layer + .24 * blade + .24 * sin(5 * blade + 3 * t + layer * 7)));
        float pinch = abs(side + .87 * blade - .96 - wave * .1);
        float3 face = paper * (.25 + .7 * blade + fold + crease * .45 * c.light);
        face += (1 - paper * .7) * c.light * (.49 * PzGlow(pinch, 31) + .29 * step(.51, pinch));
        face += c.warm * c.glow * PzGlow(boundary, 84) * .32;
        rgb = lerp(rgb * (1 - .48 * PzGlow(boundary, 13)), max(face, 0), mask);
        alpha = max(alpha, mask);
    }
    return PzFinish(c, uv, lighting, finish, rgb + c.warm * PzGlow(r, 23), alpha);
}
