using System;

namespace TrackLab;

internal enum StoneStrike { Entry, Scatter, Exit }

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

    // Impacts on the arch ring longer than the loose stone bed. On exit,
    // a few stones still fall out of the tread, increasingly far apart.
    public static byte[] Scatter(StoneStrike kind)
    {
        int count=kind switch { StoneStrike.Entry=>26, StoneStrike.Scatter=>9, _=>6 };
        var random=new Random(8435+(int)kind);
        var pcm=new float[kind==StoneStrike.Exit ? Rate/4 : Rate/8];
        for(int i=0;i<count;i++)
        {
            float u=(i+.32f*random.NextSingle())/count;
            int start=(int)(pcm.Length*.84f*u*(.3f+.7f*u));
            float size=random.NextSingle();
            float pitch=475+1470*size;
            float gain=(1-.63f*u)*(.58f+.42f*random.NextSingle());
            for(int j=0;j<Rate/32 && start+j<pcm.Length;j++)
            {
                float t=(float)j/Rate;
                float click=(2*random.NextSingle()-1)*MathF.Exp(-1650*t);
                float ring=.56f*MathF.Sin(Tau*pitch*t)*MathF.Exp(-(230+210*size)*t);
                float arch=.39f*MathF.Sin(Tau*(138+85*size)*t)*MathF.Exp(-141*t);
                pcm[start+j]+=gain*(click+ring+arch)*(1-MathF.Exp(-12500*t));
            }
        }
        return Render(pcm,kind==StoneStrike.Exit ? .105f : .195f);
    }

    // Narrow bands of friction noise give the tread a pitch that breaks up
    // naturally. Vary the centre frequency without retriggering an oscillator.
    struct Resonance
    {
        float band, low;
        public float Filter(float noise,float frequency,float damping)
        {
            float step=Tau*frequency/Rate;
            low+=step*band;
            band+=step*(noise-low-damping*band);
            return band;
        }
    }

    public static byte[] Friction(bool grass)
    {
        const int fade = Rate / 50;
        int length = grass ? Rate*2 : Rate*6;
        var pcm = new float[length + fade];
        var random = new Random(grass ? 5617 : 143);
        float low = 0, mid = 0, high = 0, pressure = 0, target = 0;
        Resonance tread=default, shoulder=default;
        int next=0;
        for (int i = 0; i < pcm.Length; ++i)
        {
            float input = 2 * random.NextSingle() - 1;
            low += .015f * (input-low);
            mid += .109f * (input-mid);
            high += .471f * (input-high);
            if (i==next)
            {
                target = random.NextSingle();
                next+=grass ? 1449 : random.Next(680,3650);
            }
            pressure += .002f * (target-pressure);
            if (grass)
            {
                float rustle = (mid-low) + (high-mid) * (.13f + pressure * .57f);
                pcm[i] = (rustle + 1.8f * low) * (.46f + pressure);
            }
            else
            {
                float body=tread.Filter(input,760+245*pressure,.072f);
                float edge=shoulder.Filter(input,1470-272*pressure,.115f);
                pcm[i]=.63f*(high-low)+(.20f+.26f*pressure)*body+.19f*edge;
            }
        }
        for (int i = 0; i < fade; ++i)
        {
            float fraction = (float)i / fade;
            pcm[i] = pcm[length+i] * (1 - fraction) + pcm[i] * fraction;
        }
        return Render(pcm[..length], grass ? .238f : .224f);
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
