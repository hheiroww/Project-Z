float4 PzMembrane(float2 uv, float4 low, float4 high, float4 framing, float4 lighting,
    float4 motion, float4 response, float4 finish, float4 cycle, float pzClock, float4 design)
{
    PzContext c = PzBegin(uv, low, high, framing, lighting, motion, response, finish, cycle, pzClock);
    float2 p = c.p / c.scale;
    float beat = c.amplitude * c.pulse;
    float t = c.time * clamp(design.y, .1, 2);
    p = PzRotate(p, c.flow * .32 * sin(c.phase * 2));
    float2 q = p / float2(1.58, clamp(design.z, .25, 1) * 1.54);
    float amp = (.22 + .09 * beat) * c.amplitude;
    float2 emitter = float2(cos(t * 1.4), sin(t * 1.9)) * .34 * c.flow;
    float freq = clamp(round(design.x * c.density), 5, 64);
    float3 rgb = 0;
    float mask = 0;
    [unroll] for (int i = 0; i < 2; i++)
    {
        float signWave = i == 0 ? 1 : -1;
        float2 v = q + signWave * .09 * sin(q.yx * 3 + t * float2(2, -2)) * c.flow;
        float wave = sin(length(v - emitter) * 11 - t * 7);
        float echo = cos(length(v + emitter) * 9 - t * 5);
        float z = amp * (wave * .43 + echo * .31 + .88 * sin(v.x * 5 + t * 4) * cos(v.y * 3 - 3 * t));
        v += float2(c.warp * .28, .91) * z * signWave;
        float r = length(v);
        float2 address = v * freq * (.73 + .34 * i);
        float2 cell = abs(frac(address) - .5);
        float dist = min(cell.x, cell.y);
        float aa = clamp(max(fwidth(address.x), fwidth(address.y)) * .49, .015, .29);
        float edge = PzStroke(dist, clamp(design.w, .01, .25), aa);
        float rim = PzGlow(r - 1, 61);
        float intensity = saturate(.5 + 1.58 * z + .21 * wave);
        float3 hue = lerp(c.cool, c.warm, i == 0 ? intensity : 1 - intensity);
        float shine = PzGlow(z - .13, 43) + .63 * PzGlow(wave + echo - .72, 12);
        float illumination = edge * c.light * (.6 + .54 * shine + .22 * beat) + .08 + .34 * shine + c.glow * PzGlow(dist, 11) * .36;
        float weight = (i == 0 ? .97 : .32) * (1 - smoothstep(.92, 1.76, r));
        rgb += (hue * illumination + c.warm * rim * .64) * weight;
        mask += weight * (.23 + edge + rim);
    }
    return PzFinish(c, uv, lighting, finish, rgb, mask);
}
