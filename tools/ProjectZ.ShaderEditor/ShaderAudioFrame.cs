namespace ProjectZ.ShaderEditor;

/// <summary>
/// Per-frame host input. Contiguous floats in video constant buffer b2, or as float4[] ProjectZAudio
/// in a compiled effect. Levels, log-frequency bins and history are normalized, stereo samples are signed.
/// A missing input is silent. History starts with the most recent frame.
/// </summary>
public sealed class ShaderAudioFrame
{
    public const int SpectrumSize = 96, WaveSize = 128, HistoryRows = 16;
    public const int SpectrumOffset = 4, LeftOffset = SpectrumOffset + SpectrumSize,
        RightOffset = LeftOffset + WaveSize, HistoryOffset = RightOffset + WaveSize;
    // Two accumulated phase offsets (in radians), a low-band impulse and a treble envelope.
    public const int MotionOffset = HistoryOffset + SpectrumSize * HistoryRows;
    public const int FloatCount = MotionOffset + 4;

    public float[] Values { get; } = new float[FloatCount];

    /// <summary>Deterministic, synthetic calibration signal for the editor and catalog previews only.</summary>
    public static ShaderAudioFrame CreateDemo(double seconds)
    {
        var frame = new ShaderAudioFrame();
        frame.FillDemo(seconds);
        return frame;
    }

    public void FillDemo(double seconds)
    {
        float t = (float)(seconds % 600);
        float phase = t * 2 - MathF.Floor(t * 2);
        Values[0] = .31f + .68f * MathF.Exp(-phase * 5);
        Values[1] = .4f + .28f * MathF.Sin(t * 4.8f);
        Values[2] = .33f + .24f * MathF.Cos(t * 17);
        Values[3] = MathF.Exp(-phase * 7);
        Values[MotionOffset] = .94f * (MathF.Floor(t * 2) + (1 - MathF.Exp(-phase * 5)) / (1 - MathF.Exp(-5)));
        Values[MotionOffset + 1] = MathF.Exp(-phase * 5);
        Values[MotionOffset + 2] = .58f * t + .06f * MathF.Sin(4.8f * t);
        Values[MotionOffset + 3] = Values[2];
        for (int i = 0; i < WaveSize; i++)
        {
            float p = MathF.Tau * i / (WaveSize - 1);
            Values[LeftOffset + i] = .64f * MathF.Sin(p * 3 + t) + .21f * MathF.Sin(p * 7 - t * 2) + .09f * MathF.Cos(p * 13);
            Values[RightOffset + i] = .71f * MathF.Cos(p * 2 + t * .6f) + .18f * MathF.Cos(p * 11 + t);
        }
        for (int row = 0; row < HistoryRows; row++)
        {
            float time = t - row / 24f;
            for (int bin = 0; bin < SpectrumSize; bin++)
            {
                float x = bin / (SpectrumSize - 1f);
                float comb = .52f + .28f * MathF.Sin(x * 53 - time * 6) + .19f * MathF.Cos(x * 151 + time * 9);
                float sweep = x - .45f - .27f * MathF.Sin(time * 2.1f);
                Values[HistoryOffset + row * SpectrumSize + bin] = Math.Clamp(.07f + comb *
                    (.25f + .54f * MathF.Exp(-62 * sweep * sweep) + .65f * MathF.Exp(-4 * x)), 0, 1);
            }
        }
        Array.Copy(Values, HistoryOffset, Values, SpectrumOffset, SpectrumSize);
    }
}
