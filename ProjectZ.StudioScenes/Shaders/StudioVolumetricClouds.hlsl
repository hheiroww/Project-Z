// World-space cloud extinction and single scattering in a stratified atmosphere.
static const float MaximumVolumeDistance = 140.0;
static const float OceanMetresPerVolumeUnit = 120.0;

float CloudVolumeHash(int3 cell)
{
    uint3 key = (uint3)(cell & 4095);
    uint value = key.x * 73856093u ^ key.y * 19349663u ^ key.z * 83492791u ^ VolumeSeed;
    value ^= value >> 16u;
    value *= 0x7feb352du;
    value ^= value >> 15u;
    value *= 0x846ca68bu;
    return ((value ^ (value >> 16u)) & 0xffffu) * (1.0 / 65535.0);
}

float CloudVolumeNoise(float3 position)
{
    int3 cell = (int3)floor(position);
    float3 f = frac(position);
    f = f * f * (3.0 - 2.0 * f);
    float bottom = lerp(
        lerp(CloudVolumeHash(cell), CloudVolumeHash(cell + int3(1, 0, 0)), f.x),
        lerp(CloudVolumeHash(cell + int3(0, 1, 0)), CloudVolumeHash(cell + int3(1, 1, 0)), f.x), f.y);
    float top = lerp(
        lerp(CloudVolumeHash(cell + int3(0, 0, 1)), CloudVolumeHash(cell + int3(1, 0, 1)), f.x),
        lerp(CloudVolumeHash(cell + int3(0, 1, 1)), CloudVolumeHash(cell + int3(1, 1, 1)), f.x), f.y);
    return lerp(bottom, top, f.z);
}

float CloudVolumeDensity(float3 position)
{
    float y = (position.y - VolumeLayer.x) / VolumeLayer.y;
    float envelope = smoothstep(0.0, 0.17, y) * (1.0 - smoothstep(0.45, 1.0, y));
    if (envelope <= 0.0) return 0.0;
    float3 p = float3(position.x * VolumeLayer.z - VolumeWeather.z, y * 1.88, position.z * VolumeLayer.z - VolumeWeather.w);
    float weather = CloudVolumeNoise(p * float3(0.5, 0.30, 0.5) + float3(14.31, 7.4, -9.22));
    float density = 0.46 * CloudVolumeNoise(p) + 0.23 * weather
        + 0.18 * CloudVolumeNoise(p * 2.0 + 7.31) + 0.095 * CloudVolumeNoise(p * 4.0 - 6.57)
        + 0.035 * CloudVolumeNoise(p * 8.0 + 21.37);
    float threshold = 0.76 - 0.45 * VolumeWeather.x + 0.065 * y;
    return saturate((density - threshold) * 4.6) * VolumeLayer.w * envelope;
}

bool CloudVolumeInterval(float height, float slope, float bottom, float top, float limit, out float begin, out float end)
{
    if (abs(slope) < 0.00001)
    {
        begin = 0.0;
        end = limit;
        return height > bottom && height < top && end > 0.0;
    }
    float a = (bottom - height) / slope;
    float b = (top - height) / slope;
    begin = max(0.0, min(a, b));
    end = min(limit, max(a, b));
    return end > begin + 0.0001;
}

float CloudVolumePhase(float mu, float g)
{
    float denominator = max(0.001, 1.0 + g * g - 2.0 * g * clamp(mu, -1.0, 1.0));
    return (1.0 - g * g) * rsqrt(denominator) / denominator;
}

float CloudVolumeShadow(float3 position)
{
    float begin, end;
    if ((VolumeFlags & 1u) == 0u || Sun.y <= 0.014 ||
        !CloudVolumeInterval(position.y, Sun.y, VolumeLayer.x, VolumeLayer.x + VolumeLayer.y, 42.0, begin, end))
        return 1.0;
    uint samples = HighQuality != 0u ? 5u : 3u;
    float stepLength = min(end - begin, 14.0) / samples;
    float3 current = position + Sun.xyz * (begin + 0.5 * stepLength);
    float3 advance = Sun.xyz * stepLength;
    float density = 0.0;
    [loop] for (uint i = 0u; i < samples; ++i, current += advance)
        density += CloudVolumeDensity(current);
    return exp(-1.22 * stepLength * density);
}

float3 CloudVolumeHaze(float3 eye, float3 ray, float limit, float3 sunlight, float mu)
{
    float begin, end;
    if ((VolumeFlags & 2u) == 0u || dot(sunlight, sunlight) < 0.0000001
        || !CloudVolumeInterval(eye.y, ray.y, 0.0, VolumeLayer.x, limit, begin, end))
        return 0.0;
    uint samples = HighQuality != 0u ? 8u : 5u;
    float stepLength = min(end - begin, 68.0) / samples;
    float3 position = eye + ray * (begin + 0.5 * stepLength);
    float3 advance = ray * stepLength;
    float integral = 0.0;
    [loop] for (uint i = 0u; i < samples; ++i, position += advance)
        integral += exp(-max(position.y, 0.0) * (0.90 / VolumeLayer.x)) * CloudVolumeShadow(position);
    float phase = min(3.6, CloudVolumePhase(mu, 0.70));
    return sunlight * (VolumeWeather.y * 0.0047 * stepLength * integral * (0.065 + 0.45 * phase) * exp(-begin * 0.016));
}

float4 TraceCloudVolume(float3 ray, float distance, bool includeHaze)
{
    float3 eye = Eye.xyz / OceanMetresPerVolumeUnit;
    float limit = min(max(0.0, distance), MaximumVolumeDistance);
    float mu = dot(ray, Sun.xyz);
    float3 sunlight = SunTint.rgb * (smoothstep(-0.025, 0.12, Sun.y) * Atmosphere.z);
    float3 haze = includeHaze ? CloudVolumeHaze(eye, ray, limit, sunlight, mu) : 0.0;
    float begin, end;
    if ((VolumeFlags & 1u) == 0u ||
        !CloudVolumeInterval(eye.y, ray.y, VolumeLayer.x, VolumeLayer.x + VolumeLayer.y, limit, begin, end))
        return float4(haze, 1.0);
    uint samples = HighQuality != 0u ? 27u : 17u;
    float stepLength = min(end - begin, 42.0) / samples;
    float3 position = eye + ray * (begin + 0.5 * stepLength);
    float3 advance = ray * stepLength;
    float3 ambient = lerp(float3(0.083, 0.110, 0.147), SkyHorizon.rgb, 0.18);
    float phase = min(3.2, CloudVolumePhase(mu, 0.62));
    float transmission = 1.0;
    float3 radiance = 0.0;
    [loop] for (uint i = 0u; i < samples && transmission > 0.014; ++i, position += advance)
    {
        float opticalDepth = CloudVolumeDensity(position) * stepLength;
        if (opticalDepth <= 0.0001) continue;
        float shadow = CloudVolumeShadow(position);
        float scatter = 1.0 - exp(-opticalDepth);
        float3 illumination = ambient + sunlight * (0.045 + 0.37 * shadow) * (0.61 + 0.12 * phase);
        radiance += illumination * transmission * scatter;
        transmission *= 1.0 - scatter;
    }
    radiance += haze * (0.60 + 0.40 * transmission);
    float brightest = max(radiance.r, max(radiance.g, radiance.b));
    if (brightest > 0.68)
        radiance *= (0.68 + 0.30 * (1.0 - exp(-((brightest - 0.68) / 0.30)))) / brightest;
    return float4(radiance, transmission);
}

float3 CloudVolumeViewRay(float2 uv)
{
    return normalize(Forward.xyz + RightExtent.xyz * (2.0 * uv.x - 1.0) + UpExtent.xyz * (1.0 - 2.0 * uv.y));
}

[numthreads(8, 8, 1)]
void VolumeCS(uint3 id : SV_DispatchThreadID)
{
    if (id.z == 0u)
    {
        if (any(id.xy >= uint2(VolumeColumns, VolumeRows))) return;
        float3 ray = CloudVolumeViewRay((id.xy + 0.5) / float2(VolumeColumns, VolumeRows));
        bool water = ray.y < -0.0007;
        float limit = water ? -Eye.y / (ray.y * OceanMetresPerVolumeUnit) : MaximumVolumeDistance;
        VolumeOutput[id.xy] = (water || SkyEnabled != 0u) ? TraceCloudVolume(ray, limit, true) : float4(0.0, 0.0, 0.0, 1.0);
        return;
    }
    if ((VolumeFlags & 1u) == 0u || any(id.xy >= uint2(VolumeEnvironmentSize.xy))) return;
    float2 uv = (id.xy + 0.5) / VolumeEnvironmentSize.xy;
    float elevation = uv.y * (0.5 * Pi);
    float azimuth = (uv.x - 0.5) * Tau;
    float3 ray = float3(sin(azimuth) * cos(elevation), sin(elevation), cos(azimuth) * cos(elevation));
    VolumeEnvironmentOutput[id.xy] = TraceCloudVolume(ray, MaximumVolumeDistance, false);
}

float4 ScreenVolume(float2 uv, bool water)
{
    float2 size = float2(VolumeColumns, VolumeRows);
    float2 position = clamp(uv * size - 0.5, 0.0, size - 1.0);
    int2 begin = (int2)position;
    float2 f = frac(position);
    float total = 0.0;
    float4 transport = 0.0;
    [unroll] for (int y = 0; y < 2; ++y)
    {
        [unroll] for (int x = 0; x < 2; ++x)
        {
            int2 cell = min(begin + int2(x, y), (int2)size - 1);
            float rayHeight = CloudVolumeViewRay((cell + 0.5) / size).y;
            if ((rayHeight < -0.0007) != water) continue;
            float weight = (x == 0 ? 1.0 - f.x : f.x) * (y == 0 ? 1.0 - f.y : f.y);
            transport += weight * VolumeTexture.Load(int3(cell, 0));
            total += weight;
        }
    }
    return total > 0.00001 ? transport / total : float4(0.0, 0.0, 0.0, 1.0);
}

float3 ReflectCloudVolume(float3 ray, float3 background)
{
    if ((VolumeFlags & 1u) == 0u) return background;
    float u = frac(atan2(ray.x, ray.z) / Tau + 0.5);
    float yMargin = 0.5 / VolumeEnvironmentSize.y;
    float v = clamp(asin(saturate(ray.y)) * (2.0 / Pi), yMargin, 1.0 - yMargin);
    float4 medium = VolumeEnvironmentTexture.SampleLevel(FieldSampler, float2(u, v), 0);
    return background * medium.w + medium.rgb;
}
