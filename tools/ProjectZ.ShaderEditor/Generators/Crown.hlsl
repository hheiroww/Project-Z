float4 PzCrown(float2 uv, float4 low, float4 high, float4 framing, float4 lighting,
    float4 motion, float4 response, float4 finish, float4 design)
{
    PzContext c = PzBegin(uv, low, high, framing, lighting, motion, response, finish);
    float2 p = c.p / c.scale;
    float poolY = .42;
    float reflection = step(poolY, p.y);
    p.y = min(p.y, 2.0 * poolY - p.y);
    float2 q = float2(p.x, (p.y - .2) * 1.24);
    float a = atan2(q.y, q.x + .00001);
    float teeth = clamp(round(design.x * c.density), 4, 72);
    float angular = a + c.warp * .18 * sin(a * 3 + c.time);
    float spikes = pow(saturate(.5 + .5 * cos(angular * teeth + c.time)), clamp(design.y, 1, 12));
    float shape = .52 + .08 * cos(a * 5 - c.time * 1.23) + .034 * cos(a * 13 + c.time * 2.2);
    shape += spikes * (.26 + .23 * c.levels.x) * c.amplitude;
    float r = length(q);
    float d = r - shape;
    float mask = 1.0 - smoothstep(-c.pixel, c.pixel, d);
    float z = sqrt(saturate(-d * 2.0));
    float3 n = normalize(float3(q / max(.2, shape), z + .03));
    float ripple = sin(angular * teeth + c.time) * spikes;
    n.xy += float2(-n.y, n.x) * ripple * .65;
    float spec = pow(saturate(dot(normalize(n), normalize(float3(-.6, -.6, .85)))), 7.0 + 36.0 * saturate(design.z));
    float band = PzGlow(z - .32 - .22 * n.x + ripple * .12, 36);
    float reflectionStripe = PzGlow(n.y + .47 + .14 * sin(angular * 6.0), 22);
    float3 metal = c.cool * (.21 + .69 * z + c.glow * PzGlow(d, 20)) + c.warm * (spec * 4 + band * c.light * 1.3);
    metal += float3(.68, .82, 1) * reflectionStripe * c.light * 1.8;
    float3 rgb = metal * mask + c.cool * PzGlow(d, 9) * c.glow * .23;
    float water = saturate(design.w);
    rgb *= lerp(1.0, water * exp((p.y - poolY) * 3) * (.54 + .24 * sin(p.y * 170 + c.time * 3 + p.x * 8)), reflection);
    rgb += water * c.warm * PzGlow(p.y - poolY, 90) * exp(-p.x * p.x);
    return PzFinish(c, uv, lighting, finish, rgb, mask * (1.0 - reflection * .7));
}
