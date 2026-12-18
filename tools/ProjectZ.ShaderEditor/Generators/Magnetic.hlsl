float4 PzMagnetic(float2 uv, float4 low, float4 high, float4 framing, float4 lighting,
    float4 motion, float4 response, float4 finish, float4 cycle, float pzClock, float4 design)
{
    PzContext c = PzBegin(uv, low, high, framing, lighting, motion, response, finish, cycle, pzClock);
    float t = c.time;
    float beat = c.amplitude * c.pulse;
    float2 p = c.p / c.scale;
    float spacing = clamp(design.x, .1, 1.5) * (1.0 + .27 * sin(t * 1.53) * c.flow + .19 * beat);
    float2 a = PzRotate(float2(spacing, 0), .56 * sin(t * .91) + c.phase * 2);
    float2 delta = float2(.25, .16) * sin(t * float2(.84, 1.34) + c.seed) * c.flow;
    float wave = cos(7 * length(p - delta) - t * 4);
    p += c.warp * .12 * sin(3.6 * p.yx + float2(t, -t));
    p = PzRotate(p - delta, c.flow * (.25 * wave + .31 * sin(4 * p.y - 1.93 * t)));
    float2 l = p + a;
    float2 r = p - a;
    float left = max(.003, length(l));
    float right = max(.003, length(r));
    float2 field = l / (left * left) - r / (right * right);
    float flux = atan2(l.y, l.x + .00001) - atan2(r.y, r.x + .00001);
    float lines = clamp(round(design.y * c.density), 4, 128);
    float potential = log(left / right) * clamp(design.w, .1, 2) * 4.6;
    float phase = potential - t * 4.8;
    float bands = flux * lines / PzTau + .29 * c.flow * sin(phase + 3 * flux);
    float d = abs(frac(bands) - .5);
    float aa = clamp(fwidth(bands), .013, .34);
    float lineMask = PzStroke(d, .034, aa);
    float trail = pow(saturate(.5 + .5 * cos(phase * 1.8 + 7 * flux)), 9);
    float2 q = p * (28 + c.detail * 35);
    float2 u = field / max(.0001, length(field));
    float2 grain = frac(q) - .5;
    float filing = PzStroke(dot(grain, float2(u.y, -u.x)), .06, .065) * step(abs(dot(grain,u)), .34);
    filing *= step(PzHash2(floor(q) + c.seed), saturate(design.z));
    float intensity = saturate(length(field) * .43);
    float3 tone = lerp(c.cool, c.warm, smoothstep(.23, .77, left / (left + right) + .12 * cos(phase)));
    float3 rgb = tone * (.3 + sqrt(intensity)) * (lineMask * (.72 + 2.2 * trail) + filing * .51 * c.light + c.glow * PzGlow(d, 11) * .69);
    rgb += tone * (.082 + .19 * trail + .03 * wave) * c.glow;
    rgb += (c.cool * PzGlow(left, 8) + c.warm * PzGlow(right, 8)) * (4.3 + 2 * beat);
    rgb += (.5 + beat) * trail * PzGlow(d, 6) * c.light;
    return PzFinish(c, uv, lighting, finish, rgb, intensity * max(lineMask, filing));
}
