namespace CutPro;

/// <summary>Shared audio sample-rate constants for portable DSP (mixer, loudness, conformed PCM).</summary>
public static class AudioRates
{
    /// <summary>Conformed / mix / loudness sample rate (Hz). Matches <c>AudioCache.Rate</c> in the Windows app.</summary>
    public const int SampleRate = 48000;

    /// <summary>Linear amplitude → dBFS / dBTP (0 → −∞).</summary>
    public static double Db(double lin) => lin <= 0 ? double.NegativeInfinity : 20 * Math.Log10(lin);
}
