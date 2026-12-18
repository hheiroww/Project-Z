float4 PzMagnetic(float2 uv, float4 low, float4 high, float4 framing, float4 lighting,
    float4 motion, float4 response, float4 finish, float4 design)
{
    PzContext c = PzBegin(uv, low, high, framing, lighting, motion, response, finish);
    float2 p = c.p / c.scale;
    float2 a = PzRotate(float2(clamp(design.x, .1, 1.5), 0), .34 * sin(c.time * .7));
    a.y += .15 * c.amplitude * c.levels.x;
    float2 delta = float2(.08, .12) * sin(c.time + c.seed);
    float2 l = p + a - delta;
    float2 r = p - a - delta;
    float left = max(.003, length(l));
    float right = max(.003, length(r));
    float2 field = l / (left * left) - r / (right * right);
    float flux = atan2(l.y, l.x + .00001) - atan2(r.y, r.x + .00001);
    float lines = clamp(round(design.y * c.density), 4, 128);
    float phase = log(left / right) * clamp(design.w, .1, 2) * 3 - c.time * 1.2;
    float d = abs(frac(flux * lines / PzTau + .06 * c.warp * sin(phase)) - .5);
    float lineMask = PzStroke(d, .022, min(.32, fwidth(d)));
    float trail = pow(saturate(.5 + .5 * cos(phase * 3 + flux * 4)), 12);
    float2 q = p * (36 + c.detail * 44);
    float2 u = normalize(field + .00001);
    float2 grain = frac(q) - .5;
    float filing = PzStroke(dot(grain, float2(u.y, -u.x)), .06, .065) * step(abs(dot(grain,u)), .34);
    filing *= step(PzHash2(floor(q) + c.seed), saturate(design.z));
    float intensity = saturate(length(field) * .31);
    float3 tone = lerp(c.cool, c.warm, left / (left + right));
    float3 rgb = tone * sqrt(intensity) * (lineMask * (.84 + trail) + filing * .64 * c.light + c.glow * PzGlow(d, 16) * .45);
    rgb += (c.cool * PzGlow(left, 13) + c.warm * PzGlow(right, 13)) * 6;
    return PzFinish(c, uv, lighting, finish, rgb, intensity * max(lineMask, filing));
}
