float4 PzInk(float2 uv, float4 low, float4 high, float4 framing, float4 lighting,
    float4 motion, float4 response, float4 finish, float4 cycle, float pzClock, float4 design)
{
    PzContext c = PzBegin(uv, low, high, framing, lighting, motion, response, finish, cycle, pzClock);
    float t = c.time;
    float2 p = c.p / c.scale;
    float beat = c.amplitude * c.pulse;
    float2 drift = float2(cos(c.phase), sin(c.phase));
    float2 v = p - .16 * c.flow * drift;
    float radius = length(v);
    v = PzRotate(v, c.flow * (.49 * sin(1.4 * t - radius * 3) + .38 * sin(2 * c.phase)) + .13 * beat);
    float2 q = v * (1.27 / clamp(design.x, .1, 2));
    float2 curl = float2(PzFractal(q + float2(c.seed, t * .41)), PzFractal(q.yx + float2(-t * .36, 19.5))) - .5;
    float viscosity = clamp(design.y, 0, 2) + c.warp;
    q += curl * viscosity * 2.3;
    // Successive shears fold one continuous dye boundary into fine marbled filaments.
    [unroll] for (int i = 1; i <= 4; i++)
    {
        float weight = viscosity * (.44 + .38 * c.flow + .08 * beat) / i;
        q.x += sin(q.y * i + t * .91 + i * 2.3) * weight;
        q.y += cos(q.x * i - t * .79 + c.seed) * weight;
    }
    float l = PzFractal(q * 1.62 - drift);
    float r = PzFractal(q.yx * 1.72 + drift + 27);
    float vein = sin(q.x * 2.4 + q.y + t * 1.8 + 2.9 * (l - r));
    float spread = .7 * c.density + .14 * beat;
    float distanceToInk = length(v * float2(.53, .84) + curl * .52);
    float plume = smoothstep(.02, .73, spread + .4 * (l + r) - distanceToInk + vein * .21);
    float pigment = smoothstep(-.9, .92, vein + .46 * q.x + l - r);
    float fiber = PzHash2(floor(uv / max(.00001, TexelSize)));
    float3 paper = float3(1, .94, .82) * saturate(design.z) * (1.47 + .14 * fiber);
    float3 dye = lerp(c.cool * (.42 + 1.72 * l), c.warm * (.27 + 1.61 * r), pigment);
    float bleed = PzGlow(vein + .63, 17) + PzGlow(vein - .71, 24);
    dye += lerp(c.warm, c.cool, pigment) * bleed * (.61 + beat * .5) * c.light;
    dye += (.25 + .6 * c.glow) * PzGlow(vein, 13) * float3(1, .68, .37);
    float mask = pow(saturate(plume), clamp(design.w, .2, 3));
    float3 rgb = lerp(paper, dye, mask);
    if (finish.x >= .5) rgb *= mask;
    return PzFinish(c, uv, lighting, finish, rgb, mask);
}
