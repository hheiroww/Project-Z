float4 PzWaterfall(float2 uv, float4 low, float4 high, float4 framing, float4 lighting,
    float4 motion, float4 response, float4 finish, float4 design)
{
    PzContext c = PzBegin(uv, low, high, framing, lighting, motion, response, finish);
    float3 rgb = 0;
    float opacity = 0;
    float2 p = c.p / c.scale;
    float edgeWidth = clamp(design.z, .001, .04);
    [unroll] for (int i = 15; i >= 0; i--)
    {
        float z = i / 15.0;
        float k = 1.0 - saturate(design.x) * z;
        float x = (p.x - c.warp * .34 * z) * .29 / max(.15, k) + .5;
        float amp = PzHistory(x, z);
        float baseY = .87 - 1.2 * z + (x - .5) * clamp(design.y, -.4, .4);
        float d = p.y - baseY + (.045 + amp * .75 * c.amplitude) * k;
        float extent = smoothstep(0, .015, x) * (1.0 - smoothstep(.985, 1.0, x));
        float solid = smoothstep(-c.pixel, c.pixel, d) * step(p.y, baseY) * extent;
        float ridge = PzStroke(d, edgeWidth * c.density, c.pixel);
        float lineLight = ridge * c.light + c.glow * .51 * PzGlow(d, 34);
        float3 color = lerp(c.cool, c.warm, saturate(amp * 1.7 + .17 * z));
        rgb = lerp(rgb, color * (.085 + .2 * amp), solid * .94);
        rgb += color * lineLight * extent * (1.0 - z * saturate(design.w));
        opacity = max(opacity, extent * max(ridge, .75 * solid));
    }
    return PzFinish(c, uv, lighting, finish, rgb, opacity);
}
