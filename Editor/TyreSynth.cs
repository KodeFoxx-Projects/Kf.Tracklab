using System;

namespace TrackLab;

/// <summary>Short mono loops for contact detail underneath the field recordings.</summary>
internal static class TyreSynth
{
    const int Rate = 48000;
    const float Tau = MathF.Tau;

    // At nominal pitch there are 42 individual strikes per second. Playback
    // rate tracks road speed, so the spacing between strikes stays consistent.
    public static byte[] Kerb()
    {
        var pcm = new float[Rate];
        var random = new Random(792);
        for (int strike = 0; strike < 42; ++strike)
        {
            int start = strike * Rate / 42;
            float gain = .78f + .22f * random.NextSingle();
            for (int j = 0; j < Rate / 24; ++j)
            {
                float t = (float)j / Rate;
                float thump = MathF.Sin(Tau * (91 * t + .7f * (1 - MathF.Exp(-330 * t))));
                float impact = MathF.Sin(Tau * 389 * t) + .75f * (2 * random.NextSingle() - 1);
                pcm[(start+j) % Rate] += gain * (1 - MathF.Exp(-4800 * t)) *
                    (thump * MathF.Exp(-118 * t) + .73f * impact * MathF.Exp(-392 * t));
            }
        }
        return Render(pcm, .29f);
    }

    // Loose stones strike the wheel arch at irregular intervals. Each impact
    // has a brief crack and a lower resonance depending on the stone's size.
    public static byte[] Gravel()
    {
        var pcm = new float[Rate*2];
        var random = new Random(2971);
        for (int start = 0; start < pcm.Length; start += random.Next(17, 162))
        {
            float size = random.NextSingle();
            float pitch = 305 + (1 - size) * 2770;
            float gain = .19f + .68f * size * size;
            for (int j = 0; j < 620; ++j)
            {
                float t = (float)j / Rate;
                float crack = 2 * random.NextSingle() - 1;
                float body = MathF.Sin(Tau * pitch * t) * MathF.Exp(-407 * t);
                pcm[(start+j) % pcm.Length] += gain * (body + crack * MathF.Exp(-1045 * t));
            }
        }
        return Render(pcm, .28f);
    }

    // Soft, irregular clumps and short bright swishes in the grass. On the
    // tyre loop, two slightly different rubber resonances ride the friction noise.
    public static byte[] Friction(bool grass)
    {
        const int fade = Rate / 50;
        var pcm = new float[Rate*2 + fade];
        var random = new Random(grass ? 5617 : 143);
        float low = 0, mid = 0, high = 0, pressure = 0, target = 0;
        float phase = 0, other = 0;
        for (int i = 0; i < pcm.Length; ++i)
        {
            float input = 2 * random.NextSingle() - 1;
            low += .015f * (input-low);
            mid += .109f * (input-mid);
            high += .471f * (input-high);
            if (i % 1449 == 0) target = random.NextSingle();
            pressure += .002f * (target-pressure);
            if (grass)
            {
                float rustle = (mid-low) + (high-mid) * (.13f + pressure * .57f);
                pcm[i] = (rustle + 1.8f * low) * (.46f + pressure);
            }
            else
            {
                phase += Tau * (884 + pressure*142 + 177*mid) / Rate;
                other += Tau * (1286 - pressure*192 + 185*high) / Rate;
                float squeal = .31f * MathF.Sin(phase) + .17f * MathF.Sin(other);
                pcm[i] = .86f * (high-low) + squeal * (.64f + pressure);
            }
        }
        for (int i = 0; i < fade; ++i)
        {
            float fraction = (float)i / fade;
            pcm[i] = pcm[Rate*2+i] * (1 - fraction) + pcm[i] * fraction;
        }
        return Render(pcm[..(Rate*2)], grass ? .238f : .224f);
    }

    static byte[] Render(float[] pcm, float level)
    {
        double energy = 0;
        foreach (float sample in pcm) energy += sample * sample;
        float scale = level / (float)Math.Sqrt(energy / pcm.Length);
        byte[] bytes = new byte[pcm.Length*2];
        for (int i = 0; i < pcm.Length; ++i)
        {
            short sample = (short)(32000 * MathF.Tanh(scale * pcm[i]));
            bytes[i*2] = (byte)sample;
            bytes[i*2+1] = (byte)(sample>>8);
        }
        return bytes;
    }
}
