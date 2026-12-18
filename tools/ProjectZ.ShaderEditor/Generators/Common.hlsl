static const float PzTau = 6.28318530718;

float2 PzRotate(float2 v, float radiansValue)
{
    float s, c;
    sincos(radiansValue, s, c);
    return float2(v.x * c - v.y * s, v.x * s + v.y * c);
}

float PzHash(float n)
{
    float p = frac(n * .1031);
    p *= p + 33.33;
    return frac(p * (p + p));
}

float PzHash2(float2 v)
{
    float3 p = frac(v.xyx * float3(.1031, .1030, .0973));
    p += dot(p, p.yzx + 33.33);
    return frac((p.x + p.y) * p.z);
}

float PzNoise(float2 v)
{
    float2 p = floor(v);
    float2 f = frac(v);
    f *= f * (3.0 - 2.0 * f);
    return lerp(lerp(PzHash2(p), PzHash2(p + float2(1, 0)), f.x),
                lerp(PzHash2(p + float2(0, 1)), PzHash2(p + 1.0), f.x), f.y);
}

float PzFractal(float2 v)
{
    float z = .535 * PzNoise(v);
    v = mul(float2x2(1.65, 1.21, -1.21, 1.65), v) + 15.7;
    z += .267 * PzNoise(v);
    v = mul(float2x2(1.65, 1.21, -1.21, 1.65), v) + 15.7;
    z += .132 * PzNoise(v);
    return z + .066 * PzNoise(v * 2.11);
}

float PzStroke(float d, float halfWidth, float aa)
{
    return 1.0 - smoothstep(halfWidth - aa, halfWidth + aa, abs(d));
}

float PzGlow(float d, float falloff)
{
    return exp2(-abs(d) * falloff);
}

float PzSegment(float2 p, float2 a, float2 b)
{
    float2 v = b - a;
    return length(p - a - v * saturate(dot(p - a, v) / max(.0000001, dot(v, v))));
}

struct PzContext
{
    float2 p;
    float3 cool;
    float3 warm;
    float4 levels;
    float time;
    float seed;
    float glow;
    float light;
    float detail;
    float density;
    float amplitude;
    float pixel;
    float scale;
    float shimmer;
    float warp;
    float phase;
    float flow;
    float impact;
    float pulse;
    float drift;
};

PzContext PzBegin(float2 uv, float4 low, float4 high, float4 framing, float4 lighting, float4 motion, float4 response, float4 finish, float4 cycle, float pzClock)
{
    PzContext c;
    c.levels = saturate(ProjectZAudio[0]) * clamp(response, 0.0, 3.0);
    c.time = pzClock;
    c.phase = PzTau * pzClock / clamp(cycle.x, 1.0, 120.0);
    c.flow = clamp(cycle.y, 0.0, 2.0);
    c.drift = clamp(cycle.z, 0.0, 2.0);
    c.impact = clamp(cycle.w, 0.0, 2.0);
    c.pulse = c.impact * saturate(.67 * ProjectZAudio[473].y * response.x + .28 * c.levels.w + .18 * c.levels.x);
    c.seed = fmod(abs(floor(finish.z + .5)), 65536.0);
    c.detail = saturate(finish.w);
    c.glow = clamp(lighting.z, 0.0, 3.0);
    c.light = clamp(lighting.w, 0.0, 3.0);
    c.density = clamp(motion.y, 0.0, 3.0);
    c.shimmer = clamp(motion.z, 0.0, 2.0);
    c.amplitude = clamp(motion.w, 0.0, 3.0);
    c.warp = clamp(framing.w, 0.0, 2.0);
    c.scale = clamp(framing.z, .2, 4.0);
    c.cool = max(0.0, low.rgb) * saturate(low.a);
    c.warm = max(0.0, high.rgb) * saturate(high.a);
    float zoom = clamp(framing.x, .2, 4.0);
    float2 p = (uv - .5) * float2(max(.01, TexelSize.y / max(TexelSize.x, .000001)), 1.0) * 2.0 / zoom;
    // A gentle radial warp remains controllable even for kernels without their own distortion model.
    p *= 1.0 + c.warp * .071 * saturate(dot(p, p));
    c.p = PzRotate(p, radians(framing.y));
    c.pixel = max(.0002, TexelSize.y * 2.0 / zoom);
    return c;
}

// Shared exposure and coverage. The graph output node performs premultiplication exactly once.
float4 PzFinish(PzContext c, float2 uv, float4 lighting, float4 finish, float3 emission, float coverage)
{
    float3 axis = float3(.57735027, .57735027, .57735027);
    float s, k;
    float drift = c.drift * (34 * sin(c.phase + c.seed) + 15 * sin(3 * c.phase + c.seed * .27)
        + 12 * c.pulse + 8 * c.levels.y);
    sincos(radians(lighting.y + drift), s, k);
    emission = emission * k + cross(axis, emission) * s + axis * dot(axis, emission) * (1.0 - k);
    float flicker = 1.0 + c.shimmer * (.13 * c.levels.z + .038 * sin(c.time * 8.0 + c.seed));
    float exposure = clamp(lighting.x, 0.0, 4.0) * flicker * (1.0 + .25 * c.levels.w + .045 * c.levels.y);
    float peak = max(0, max(emission.x, max(emission.y, emission.z)));
    emission *= 1.0 + (c.light - 1.0) * .23 * smoothstep(.4, 1.5, peak);
    emission *= 1.0 + (c.detail - .72) * .24 * (saturate(peak) - .5);
    float3 rgb = 1.0 - exp2(-max(0.0, emission) * exposure * 1.44);
    float opacity = saturate(finish.y);
    if (finish.x < .5) return float4(rgb, opacity);
    float alpha = saturate(max(coverage, max(rgb.x, max(rgb.y, rgb.z))));
    float4 layer = float4(rgb / max(alpha, .000001), alpha);
    if (finish.x >= 1.5) return float4(layer.rgb, layer.a * opacity);
    return BlendLayer(SampleSource(uv), layer, opacity, 0.0);
}
