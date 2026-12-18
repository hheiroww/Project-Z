float4 PzDiffraction(float2 uv, float4 low, float4 high, float4 framing, float4 lighting,
    float4 motion, float4 response, float4 finish, float4 design)
{
    PzContext c = PzBegin(uv, low, high, framing, lighting, motion, response, finish);
    float2 p = c.p / c.scale + float2(1.12, 0);
    float r = length(p);
    float angle = atan2(p.y, p.x + .00001);
    float k = sin(angle + c.warp * .32 * sin(r * 2 - c.time));
    float n = clamp(round(design.x * c.density), 2, 20);
    float frequency = clamp(design.y, 1, 18) + .64 * sin(c.time * .91) + c.amplitude * c.levels.y;
    float dispersion = saturate(design.z);
    float3 phase = 3.14159265 * k * frequency / (1.0 + float3(.26, 0, -.24) * dispersion);
    float3 energy = sin(n * phase) / max(.001, n * abs(sin(phase)));
    energy *= energy;
    float opening = 1.0 - smoothstep(.7 * design.w, design.w, abs(angle));
    float3 color = lerp(c.cool, c.warm, .5 + .5 * sin(angle * 7 + c.time));
    float fog = .24 + .76 * PzFractal(p * float2(1.5, 12) - c.time * .27);
    float3 rgb = color * (energy * 2.0 + .13 * c.glow) + energy * c.light;
    rgb *= opening * fog * exp(-.38 * r);
    rgb += PzGlow(r, 31) * 7 * c.warm;
    return PzFinish(c, uv, lighting, finish, rgb, opening * (.12 + max(energy.x, max(energy.y, energy.z))));
}
