float4 PzCrown(float2 uv, float4 low, float4 high, float4 framing, float4 lighting,
    float4 motion, float4 response, float4 finish, float4 cycle, float pzClock, float4 design)
{
    PzContext c = PzBegin(uv, low, high, framing, lighting, motion, response, finish, cycle, pzClock);
    float2 p = c.p / c.scale;
    float t = c.time;
    float beat = c.pulse * c.amplitude;
    float poolY = .39 + .042 * c.flow * sin(3 * t);
    float reflection = step(poolY, p.y);
    float depth = max(0, p.y - poolY);
    float wave = sin(61 * depth - t * 6 + 2 * cos(p.x * 5 + t)) + .5 * sin(157 * depth + p.x * 7 + 2 * t);
    p.x += depth * wave * .19;
    p.y = min(p.y, 2.0 * poolY - p.y);
    p.y += depth * .16 * wave;
    float sway = .19 * c.flow * sin(1.8 * t);
    float2 q = float2((p.x + sway) * .68, (p.y - .17) * 1.09);
    q.x += .12 * c.flow * sin(4 * q.y + 2.3 * t);
    float a = atan2(q.y, q.x + .00001);
    float teeth = clamp(round(design.x * c.density), 4, 72);
    float angular = a + (.08 * c.flow + c.warp * .15) * sin(a * 3 + 1.8 * t);
    float spin = angular * teeth - t * 5;
    float spikes = pow(saturate(.5 + .5 * cos(spin)), clamp(design.y, 1, 12));
    float shape = .52 + .1 * cos(a * 5 - t * 2.13) + .067 * cos(a * 9 + t * 2.9);
    shape += spikes * (.24 + .16 * c.levels.x + .13 * c.flow * sin(7 * a - 4 * t)) * c.amplitude + .09 * beat;
    float r = length(q);
    float d = r - shape;
    float mask = 1.0 - smoothstep(-c.pixel, c.pixel, d);
    float z = sqrt(saturate(-d * 2.0));
    float3 n = normalize(float3(q / max(.2, shape), z + .03));
    float ripple = sin(spin) * spikes;
    n.xy += float2(-n.y, n.x) * ripple * .65;
    float spec = pow(saturate(dot(normalize(n), normalize(float3(-.6, -.6, .85)))), 7.0 + 36.0 * saturate(design.z));
    float band = PzGlow(z - .32 - .22 * n.x + ripple * .12, 36);
    float reflectionStripe = PzGlow(n.y + .47 + .14 * sin(angular * 6.0), 22);
    float3 metal = c.cool * (.21 + .69 * z + c.glow * PzGlow(d, 20)) + c.warm * (spec * 4 + band * c.light * 1.3);
    metal += float3(.68, .82, 1) * reflectionStripe * c.light * 1.8;
    float caustic = z + .13 * cos(4 * n.x + t * 2) + .16 * sin(6 * n.y - t * 2.3);
    metal += c.light * (c.warm * PzGlow(caustic - .75, 29) + c.cool * PzGlow(caustic - .53, 13)) * 1.8;
    float3 rgb = metal * mask + c.cool * PzGlow(d, 6) * c.glow * .49;
    float2 backdrop = p * float2(1, 2.3) + float2(t * .6, -t * .23);
    float veil = PzFractal(backdrop + .35 * sin(backdrop.yx * 3));
    rgb += c.cool * (.08 + veil * veil * .77) * (1 - mask);
    // Drops leave the liquid at the base, then fall back into the reflected pool.
    [unroll] for (int j = 0; j < 8; j++)
    {
        float h = PzHash(j + 17 * c.seed);
        float age = frac(t * (.43 + .3 * h) + j * .382);
        float2 pos = float2((j % 2 == 0 ? 1 : -1) * (.48 + age * (1.29 + .5 * h)),
            poolY - (2.35 + 2.9 * h) * age * (1 - age) * c.flow);
        float2 drop = p - pos;
        float size = .028 + .056 * h + .016 * beat;
        float edge = length(drop) - size;
        float gleam = PzGlow(length(drop + size * .41), 77);
        rgb += c.warm * c.light * (gleam * 3 + .61 * PzGlow(edge, 98)) + c.cool * PzGlow(edge, 23);
        mask = max(mask, 1 - smoothstep(-c.pixel, c.pixel, edge));
    }
    float water = saturate(design.w);
    rgb *= lerp(1.0, water * exp(-depth * 1.65) * (.73 + .21 * wave), reflection);
    rgb += water * c.warm * PzGlow(p.y - poolY, 90) * exp(-p.x * p.x);
    return PzFinish(c, uv, lighting, finish, rgb, mask * (1.0 - reflection * .7));
}
