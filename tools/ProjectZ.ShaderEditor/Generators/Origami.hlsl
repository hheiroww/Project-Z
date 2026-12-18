float4 PzOrigami(float2 uv, float4 low, float4 high, float4 framing, float4 lighting,
    float4 motion, float4 response, float4 finish, float4 design)
{
    PzContext c = PzBegin(uv, low, high, framing, lighting, motion, response, finish);
    float2 p = c.p / c.scale;
    float r = length(p);
    float a = atan2(p.y, p.x + .00001) + c.warp * r;
    float3 rgb = 0;
    float alpha = 0;
    int count = (int)clamp(round(design.y * c.density), 1, 10);
    [loop] for (int i = 0; i < count; i++)
    {
        float layer = i / (float)count;
        float n = clamp(round(design.x) - floor(3 * layer), 3, 20);
        float turn = a / PzTau + i * .077 + c.time * (.018 + .022 * layer);
        float x = frac(turn * n + .5) - .5;
        float opening = saturate(design.w + .14 * sin(c.time + layer * 5) + c.levels.x * c.amplitude * .27);
        float blade = r / ((.38 + .78 * opening) * (1.0 - layer * .82));
        float side = abs(x) * 2.0;
        float boundary = max(blade + side * .39 - 1.0, side - .66 - blade * .7);
        float mask = 1.0 - smoothstep(-c.pixel, c.pixel, boundary);
        float fold = saturate(design.z) * sign(x) * (.36 + .22 * sin(floor(turn * n) + i));
        float crease = PzGlow(side, 17) + .58 * PzGlow(blade + side * .4 - .78, 29);
        float3 paper = lerp(c.cool, c.warm, saturate(layer + .27 * blade));
        float3 face = paper * (.32 + .68 * blade + fold + crease * .28 * c.light);
        face += c.warm * c.glow * PzGlow(boundary, 84) * .32;
        rgb = lerp(rgb * (1 - .48 * PzGlow(boundary, 13)), max(face, 0), mask);
        alpha = max(alpha, mask);
    }
    return PzFinish(c, uv, lighting, finish, rgb + c.warm * PzGlow(r, 23), alpha);
}
