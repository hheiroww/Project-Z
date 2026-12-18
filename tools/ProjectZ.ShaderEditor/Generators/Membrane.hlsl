float4 PzMembrane(float2 uv, float4 low, float4 high, float4 framing, float4 lighting,
    float4 motion, float4 response, float4 finish, float4 design)
{
    PzContext c = PzBegin(uv, low, high, framing, lighting, motion, response, finish);
    float2 p = c.p / c.scale;
    float2 q = p / float2(1.32, clamp(design.z, .25, 1));
    float t = c.time * clamp(design.y, .1, 2);
    float amp = (.16 + .15 * c.levels.x) * c.amplitude;
    // Invert the screen-space displacement to keep the lattice attached to the sheet.
    float z = 0;
    [unroll] for (int i = 0; i < 4; i++)
    {
        float2 v = q + float2(c.warp * .13, .72) * z;
        z = sin(length(v) * 11 - t * 4) * cos(v.x * 4 + v.y * 2 + t) * (1.0 - saturate(dot(v,v))) * amp;
    }
    q += float2(c.warp * .13, .72) * z;
    float r = length(q);
    float mask = 1.0 - smoothstep(.99, 1.0, r);
    float freq = clamp(round(design.x * c.density), 5, 64);
    float2 cell = abs(frac(q * freq) - .5);
    float dist = min(cell.x, cell.y);
    float edge = PzStroke(dist, clamp(design.w, .01, .25), min(.23, c.pixel * freq * .7));
    float rim = PzStroke(r - 1.0, .008, c.pixel);
    float intensity = saturate(.5 + 2.7 * z);
    float3 hue = lerp(c.cool, c.warm, intensity);
    float shine = PzGlow(z - .08, 70);
    float3 rgb = hue * (edge * c.light + .13 + .38 * shine + c.glow * PzGlow(dist, 11) * .32);
    return PzFinish(c, uv, lighting, finish, rgb * mask + c.warm * rim, mask * (.4 + edge) + rim);
}
