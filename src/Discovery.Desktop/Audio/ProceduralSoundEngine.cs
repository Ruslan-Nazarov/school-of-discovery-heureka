using System;
using System.Collections.Generic;
using System.IO;
using System.Media;

namespace Discovery.Desktop.Audio;

/// <summary>
/// Zero-dependency procedural PCM WAV synthesizer for laboratory sound events and optional sonification.
/// Always emits visual subtitle notifications so muting sound never hides important signals (UX-06).
/// </summary>
public sealed class ProceduralSoundEngine : IDisposable
{
    private readonly Dictionary<string, byte[]> _wavCache = new(StringComparer.OrdinalIgnoreCase);
    private DateTimeOffset _lastPlayed = DateTimeOffset.MinValue;
    private SoundPlayer? _activePlayer;

    public bool SoundEnabled { get; set; } = true;
    public bool SonificationEnabled { get; set; } = false;
    public double Volume { get; set; } = 0.65;

    public event Action<string>? AudioSubtitleRaised;

    public ProceduralSoundEngine()
    {
        PreloadAllSounds();
    }

    private void PreloadAllSounds()
    {
        _wavCache["pendulum_tick"] = SynthesizeWav(880, 1400, 0.055, isClick: true);
        _wavCache["ball_roll_impact"] = SynthesizeWav(320, 190, 0.12, isClick: true);
        _wavCache["drop_impact"] = SynthesizeWav(210, 95, 0.16, isClick: true);
        _wavCache["balance_click"] = SynthesizeWav(660, 740, 0.06, isClick: true);
        _wavCache["scrape_slide"] = SynthesizeWav(280, 340, 0.12, isClick: false);
        _wavCache["water_drop"] = SynthesizeWav(520, 980, 0.09, isClick: false);
        _wavCache["piston_hiss"] = SynthesizeWav(420, 260, 0.11, isClick: false);
        _wavCache["static_spark"] = SynthesizeWav(1800, 900, 0.045, isClick: true);
        _wavCache["optical_click"] = SynthesizeWav(1100, 1250, 0.05, isClick: true);
        _wavCache["spring_twang"] = SynthesizeWav(340, 480, 0.18, isClick: false);
        _wavCache["relay_click"] = SynthesizeWav(780, 620, 0.05, isClick: true);
        _wavCache["thermal_bubble"] = SynthesizeWav(460, 690, 0.08, isClick: false);
        _wavCache["paddle_whir"] = SynthesizeWav(290, 390, 0.14, isClick: false);
        _wavCache["microscope_tick"] = SynthesizeWav(950, 1050, 0.045, isClick: true);
        _wavCache["stopwatch_beep"] = SynthesizeWav(1046, 1046, 0.08, isClick: false);
        _wavCache["discovery_chime"] = SynthesizeChordWav([523.25, 659.25, 783.99, 1046.5], 0.35);
    }

    public void TriggerEvent(string eventId, string subtitleRu, double? sonificationNormalized = null)
    {
        AudioSubtitleRaised?.Invoke(subtitleRu);
        if (!SoundEnabled || Volume <= 0.01) return;

        // Throttle high-rate simulation playback (e.g. x16 speed) so audio doesn't flood
        var now = DateTimeOffset.UtcNow;
        if ((now - _lastPlayed).TotalMilliseconds < 120 && eventId != "discovery_chime") return;
        _lastPlayed = now;

        try
        {
            byte[] wav = SonificationEnabled && sonificationNormalized.HasValue
                ? SynthesizeWav(260 + Math.Clamp(sonificationNormalized.Value, 0, 1) * 680,
                    260 + Math.Clamp(sonificationNormalized.Value, 0, 1) * 680, 0.09, false)
                : _wavCache.TryGetValue(eventId, out var cached) ? cached : _wavCache["stopwatch_beep"];

            byte[] scaled = ScaleWavVolume(wav, Math.Clamp(Volume, 0.0, 1.0));
            _activePlayer?.Dispose();
            _activePlayer = new SoundPlayer(new MemoryStream(scaled));
            _activePlayer.Play();
        }
        catch
        {
            // Ignore audio device errors on headless runners
        }
    }

    private static byte[] SynthesizeWav(double freqStart, double freqEnd, double durationSec, bool isClick)
    {
        const int sampleRate = 22050;
        int samples = (int)(sampleRate * durationSec);
        short[] pcm = new short[samples];
        double phase = 0.0;
        for (int i = 0; i < samples; i++)
        {
            double tNorm = (double)i / samples;
            double freq = freqStart + (freqEnd - freqStart) * tNorm;
            phase += 2.0 * Math.PI * freq / sampleRate;
            double env = isClick ? Math.Exp(-tNorm * 9.0) : Math.Sin(Math.PI * tNorm) * Math.Exp(-tNorm * 2.5);
            double wave = Math.Sin(phase) + (isClick ? 0.35 * Math.Sin(2.3 * phase) : 0.15 * Math.Sin(2.0 * phase));
            pcm[i] = (short)Math.Clamp(wave * env * 14000, short.MinValue, short.MaxValue);
        }
        return WrapPcmInWav(pcm, sampleRate);
    }

    private static byte[] SynthesizeChordWav(double[] freqs, double durationSec)
    {
        const int sampleRate = 22050;
        int samples = (int)(sampleRate * durationSec);
        short[] pcm = new short[samples];
        for (int i = 0; i < samples; i++)
        {
            double t = (double)i / sampleRate;
            double tNorm = (double)i / samples;
            double env = Math.Min(1.0, tNorm * 12.0) * Math.Exp(-tNorm * 3.5);
            double sum = 0.0;
            foreach (double f in freqs) sum += Math.Sin(2.0 * Math.PI * f * t);
            pcm[i] = (short)Math.Clamp((sum / freqs.Length) * env * 18000, short.MinValue, short.MaxValue);
        }
        return WrapPcmInWav(pcm, sampleRate);
    }

    private static byte[] WrapPcmInWav(short[] pcm, int sampleRate)
    {
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);
        int byteRate = sampleRate * 2;
        int dataLen = pcm.Length * 2;
        bw.Write("RIFF"u8);
        bw.Write(36 + dataLen);
        bw.Write("WAVE"u8);
        bw.Write("fmt "u8);
        bw.Write(16);
        bw.Write((short)1); // PCM
        bw.Write((short)1); // Mono
        bw.Write(sampleRate);
        bw.Write(byteRate);
        bw.Write((short)2);
        bw.Write((short)16);
        bw.Write("data"u8);
        bw.Write(dataLen);
        foreach (short s in pcm) bw.Write(s);
        return ms.ToArray();
    }

    private static byte[] ScaleWavVolume(byte[] wav, double volume)
    {
        if (Math.Abs(volume - 1.0) < 0.02) return wav;
        byte[] copy = (byte[])wav.Clone();
        for (int i = 44; i + 1 < copy.Length; i += 2)
        {
            short sample = BitConverter.ToInt16(copy, i);
            short scaled = (short)Math.Clamp(sample * volume, short.MinValue, short.MaxValue);
            copy[i] = (byte)(scaled & 0xFF);
            copy[i + 1] = (byte)((scaled >> 8) & 0xFF);
        }
        return copy;
    }

    public void Dispose() => _activePlayer?.Dispose();
}
