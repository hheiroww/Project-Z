float4 PzPrism(float2 uv, float4 low, float4 high, float4 framing, float4 lighting,
    float4 motion, float4 response, float4 finish, float4 cycle, float pzClock, float4 design)
{
    PzContext c = PzBegin(uv, low, high, framing, lighting, motion, response, finish, cycle, pzClock);
    float2 p = c.p / c.scale;
    float t = c.time;
    float r = length(p);
    float a = atan2(p.y, p.x + .00001);
    float sides = clamp(round(design.x), 3, 18);
    float wedge = PzTau / sides;
    float twist = .18 * sin(3.1 * r - 1.4 * t) * c.flow + .16 * c.pulse * sin(2 * r);
    a = abs(frac((a + t * design.w + twist) / wedge + .5) - .5) * wedge;
    float glassAngle = a + c.warp * sin(r * 4 + t);
    float2 q = PzRotate(float2(r, 0), glassAngle + .34 * t + c.seed);
    q *= (2.5 + c.density) * (1.0 + c.flow * .17 * sin(r * 3 - 1.2 * t));
    q += c.flow * float2(.73 * sin(c.phase), .6 * cos(1.03 * t)) + float2(.23, .38);
    q.x += q.y * .57735;
    float2 tile = floor(q);
    float2 f = frac(q);
    float facetId = step(1.0, f.x + f.y);
    float h = PzHash2(tile + c.seed + facetId * .65);
    float edge = min(abs(f.x + f.y - 1), min(min(f.x, f.y), 1.0 - max(f.x, f.y)));
    float facet = smoothstep(0, clamp(design.y, .01, .4), edge);
    float amp = PzSpectrum(h) * c.amplitude;
    // Refract a continuous field through each facet. The bevel catches a
    // second reflected image along the outer edge, with a narrow glint.
    float2 normal = PzRotate(f - .5, h * PzTau);
    float3 ray = float3(r * 7 - t * 2.4, a * sides * 2 + c.phase, dot(normal, float2(2, 3)) + h * 6);
    ray.z += .82 * sin(ray.x - ray.y) + .8 * amp + .6 * (1.0 - facet);
    float band = sin(ray.x + ray.z) + .77 * cos(ray.y - ray.z);
    float3 glass = lerp(c.cool, c.warm, .5 + .5 * sin(ray.y + ray.z - t));
    float3 spectrum = .5 + .5 * cos(ray.z + .54 * ray.x + float3(0, 2.1, 4.2));
    float3 color = lerp(glass, spectrum, saturate(design.z));
    float caustic = PzGlow(band, 6) + .52 * PzGlow(band - .31, 12);
    float sparkle = pow(saturate(cos(ray.x + ray.y + 2 * ray.z)), 19);
    float3 rgb = color * (.1 + .92 * pow(saturate(.5 + .28 * band), 2) + .46 * amp) * (.36 + .64 * facet);
    rgb += glass * c.glow * (PzGlow(edge, 54) * (.33 + .6 * h) + .76 * caustic);
    rgb += (color + .23) * c.light * sparkle * (.45 + c.pulse) * (1.0 - facet * .6);
    return PzFinish(c, uv, lighting, finish, rgb, .4 + .42 * facet + caustic);
}
