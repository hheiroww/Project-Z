// Scalar indices address a packed float4 array shared with ShaderAudioFrame.
float PzAudioAt(int n)
{
    return ProjectZAudio[n >> 2][n & 3];
}

float PzSampleRow(int start, int last, float x)
{
    float bin = saturate(x) * last;
    int lo = (int)bin;
    return lerp(PzAudioAt(start + lo), PzAudioAt(start + min(last, lo + 1)), frac(bin));
}

float PzSpectrum(float x)
{
    return saturate(PzSampleRow(4, 95, x));
}

float2 PzWave(float x)
{
    return clamp(float2(PzSampleRow(100, 127, x), PzSampleRow(228, 127, x)), -1.0, 1.0);
}

float PzHistory(float x, float age)
{
    float row = saturate(age) * 15.0;
    int lo = (int)row;
    return saturate(lerp(PzSampleRow(356 + 96 * lo, 95, x),
        PzSampleRow(356 + 96 * min(lo + 1, 15), 95, x), frac(row)));
}
