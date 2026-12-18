#if PZ_VIDEO_NEBULA
Texture2D ProjectZGas : register(t1);
#define PZ_GAS(p) ProjectZGas.SampleLevel(SourceSampler, p, 0)
#else
Texture2D ProjectZGas : register(t1);
SamplerState ProjectZGasSampler : register(s1);
#define PZ_GAS(p) ProjectZGas.SampleLevel(ProjectZGasSampler, p, 0)
#endif

// Interpolated slices of one continuous 3D lattice.
float PzVolume(float3 v)
{
    float2 xy = v.xy + floor(v.z) * float2(37, 89);
    float f = frac(v.z);
    return lerp(PzNoise(xy), PzNoise(xy + float2(37, 89)), f * f * (3 - 2 * f));
}

float PzNebulaField(float3 p, float turbulence, float detail, float t, int quality)
{
    float w = PzVolume(p * .67 + float3(t, 0, -.51 * t));
    p += turbulence * (w - .5) * float3(1.77, -1.13, 1.34);
    float gas = .64 * PzVolume(p) + .36 * PzVolume(p.yzx * 2.13 + 23);
    if (quality >= 1) gas += (PzVolume(p.zyx * 5.44) - .5) * .28 * detail;
    if (quality >= 2) gas += (PzVolume(p.xyz * 11.14) - .5) * .18 * detail;
    if (quality >= 3) gas += (PzVolume(p.yxz * 23.1) - .5) * .09 * detail;
    return gas;
}

float PzStars(float2 q, float count, float t, float size, float shimmer)
{
    float2 tile = floor(q);
    float h = PzHash2(tile + 17.23);
    float2 p = frac(q) - .5 - .65 * (float2(PzHash2(tile), PzHash2(tile + 31)) - .5);
    float d = length(p) / max(.01, size);
    float core = exp2(-d * d * 147) * 3;
    float halo = PzGlow(d, 11);
    float rays = PzGlow(min(abs(p.x), abs(p.y)), 110) * PzGlow(d, 9);
    return step(1 - saturate(count), h) * (core + halo + rays) * (.95 + .25 * shimmer * sin(t * 3.4 + h * 943));
}

float4 PzNebula(float2 uv, float4 low, float4 high, float4 framing, float4 lighting,
    float4 motion, float4 response, float4 finish, float4 cycle, float pzClock, float4 rendering, float4 camera, float4 travel,
    float4 optics, float4 forces, float4 flow)
{
    PzContext c = PzBegin(uv, low, high, framing, lighting, motion, response, finish, cycle, pzClock);
    int mode = (int)clamp(round(rendering.x), 0, 2);
    int quality = (int)clamp(round(rendering.y), 0, 3);
    float turbulence = clamp(rendering.z, 0, 2) * (1.0 + .3 * c.levels.y);
    float emission = clamp(rendering.w, 0, 5) * (1.0 + .36 * c.amplitude * c.levels.x);
    float absorption = clamp(optics.x, 0, 5);
    float yaw = radians(travel.x) + c.time * clamp(travel.z, -2, 2);
    float pitch = radians(travel.y);
    float3 eye = camera.xyz + float3(.27 * sin(yaw), .14 * sin(.61 * yaw), c.time * clamp(travel.w, -3, 3));
    float2 p = c.p * tan(radians(clamp(camera.w, 15, 125) * .5));
    float t = c.time;
    float beat = c.amplitude * c.pulse;
    float2 distortion = float2(PzNoise(p * 2 + c.seed + t * .29), PzNoise(p * 2 - c.seed - t * .24)) - .5;
    p += c.warp * .34 * distortion;
    float2 center = c.flow * .15 * float2(cos(c.phase), sin(2 * c.phase));
    float r = length(p - center);
    float spin = c.flow * (1.62 * exp(-2.43 * r) + .21 * sin(t * 1.44 - 6 * r) + .2 * sin(c.phase));
    float2 portal = PzRotate(p - center, spin + t * .23 * c.flow);
    float angle = atan2(portal.y, portal.x + .00001);
    float arm = .5 + .5 * sin(angle * 3 + r * 8 - t * 2.2 + 1.8 * distortion.x);
    p = center + PzRotate(p - center, spin * (mode == 2 ? .33 : 1));
    p *= 1.0 / (1.0 + .15 * beat);
    float3 ray = normalize(float3(p, 1.0));
    ray.yz = PzRotate(ray.yz, pitch);
    ray.xz = PzRotate(ray.xz, yaw);
    float3 seed = 11.0 * float3(PzHash(c.seed), PzHash(c.seed + 1), PzHash(c.seed + 2));
    float3 rgb = 0;
    float transmittance = 1;
    float energy = 0;

    if (mode == 0)
    {
        // Nearer dust sheets drift faster relative to the camera.
        int layers = 3 + quality;
        [loop] for (int i = 0; i < layers; i++)
        {
            float distanceToSheet = 1.0 + 1.3 * i;
            float2 st = (p * distanceToSheet + eye.xy + float2(yaw, pitch) + seed.xy + i * 7.4) / c.scale;
            st += eye.z * float2(.47, -.23) / distanceToSheet;
            st += portal * c.flow * (.61 + .31 * i) + float2(.27, -.32) * t / distanceToSheet;
            float w = PzFractal(st + t * .13);
            float v = PzFractal(st * (1.27 + c.detail) + turbulence * w * 2.7 - t * .17);
            float tau = smoothstep(.41, .77, v) * c.density * 3.3 / layers;
            float3 color = lerp(c.cool, c.warm, smoothstep(.32, .71, w + .19 * (arm - .5)));
            rgb += transmittance * tau * color * emission * (.31 + 1.3 * v);
            energy += transmittance * tau;
            transmittance *= exp(-tau * absorption);
        }
    }
    else if (mode == 1)
    {
        // Front-to-back optical depth integration. Fixed bounds keep quality cost predictable.
        int steps = quality == 0 ? 10 : (quality == 1 ? 18 : (quality == 2 ? 32 : 54));
        float stepLength = 4.4 / steps;
        float jitter = .36 + PzHash2(floor(uv / max(TexelSize, .00001))) * .21;
        [loop] for (int j = 0; j < steps; j++)
        {
            float depth = .19 + (j + jitter) * stepLength;
            float3 st = (eye + ray * depth) * (1.23 / c.scale) + seed;
            st.xy += c.flow * (.19 * sin(st.yx * 1.4 + float2(t, -t) + depth) + .22 * depth * portal);
            float v = PzNebulaField(st, turbulence, c.detail, t * .195, quality);
            v += (.061 * c.flow * (arm - .5) + .018 * beat) * exp(-.18 * depth);
            float ridge = smoothstep(.51, .84, v);
            float tendril = PzGlow(v - .69, 32);
            float tau = (ridge * ridge + .115 * tendril) * c.density * stepLength * 1.48;
            float heat = smoothstep(.56, .85, v + .18 * sin(st.x * 2.1 - st.y * 1.3 + st.z));
            float3 color = lerp(c.cool, c.warm, heat);
            float light = .28 + .74 * heat + c.glow * .98 * tendril;
            rgb += transmittance * tau * emission * color * light;
            energy += transmittance * tau;
            transmittance *= exp(-tau * absorption);
            if (transmittance < .009) break;
        }
    }
    else
    {
        // ProjectZGas is the host's pressure-projected, evolving dye and velocity field.
        float2 q = PzRotate(p, yaw) * (.48 / c.scale) + .5 + eye.xy * .13;
        q.y += pitch * .07 + eye.z * .025;
        float4 gas = PZ_GAS(frac(q));
        float2 flowUv = q * 6.0 + gas.zw * .012 * turbulence + seed.xy;
        float wisps = PzFractal(flowUv + .32 * t + .67 * portal + gas.zw * .049);
        float tau = max(0.0, gas.x) * c.density * (1.0 + c.detail * (wisps - .5));
        float hot = saturate(gas.y * .97 + .27 * wisps);
        float3 color = lerp(c.cool, c.warm, hot);
        transmittance = exp(-tau * absorption);
        energy = tau;
        rgb = color * emission * tau * (.5 + hot + c.glow * .3 * wisps) / (1.0 + absorption * tau * .37);
    }

    // A faster foreground sheet casts a dark edge around each backlit filament.
    float2 veil = portal * (2.9 / c.scale) + seed.xy + eye.xy * .4;
    float folds = PzFractal(veil * 1.29 + float2(-.39, .21) * t);
    float wisp = PzFractal(veil * 2.34 + turbulence * folds * 3.12 + .23 * t);
    float filament = wisp + .31 * (folds - .5) + .22 * (arm - .5);
    float lit = smoothstep(.51, .84, filament) * (.32 + .67 * arm);
    float rim = PzGlow(filament - .73, 39) * c.detail;
    float opacity = c.density * (.22 + .34 * c.flow) * (mode == 2 ? .52 : 1);
    float3 hue = lerp(c.cool, c.warm, smoothstep(.36, .69, folds));
    rgb *= exp(-absorption * opacity * PzGlow(filament - .43, 8));
    rgb += (hue * lit + (.51 * hue + .25) * rim * c.glow) * opacity * emission * (1 + .28 * beat);
    energy += lit * opacity;
    float2 sky = p + seed.xy + float2(yaw, pitch) + eye.xy * .04;
    float stars = PzStars(sky * 67, optics.y * .12, c.time, 1.12, c.shimmer);
    stars += PzStars(sky * 22 + 91, optics.y * .098, c.time, 1.42, c.shimmer);
    stars += PzStars((sky + portal * .16) * 8 + 43, optics.y * .081, t, 1.27 + .25 * beat, c.shimmer);
    float dust = PzStars((sky + eye.z * float2(.014, -.018)) * 127, optics.z * .54, c.time, .74, .13);
    rgb += transmittance * stars * c.light * (1.0 + .32 * c.levels.z) * float3(.78, .87, 1);
    rgb += dust * c.warm * clamp(optics.w, 0, 3) * (.035 + .18 * energy);
    rgb += c.cool * c.glow * .059 * energy;
    return PzFinish(c, uv, lighting, finish, rgb, saturate(energy * .85));
}
