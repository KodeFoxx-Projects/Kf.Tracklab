using Godot;
using System;

namespace TrackLab;

public partial class TrackAudio
{
    AudioStreamPlayer comms=null!, impact=null!;
    AudioStreamWav send=null!, copy=null!, crack=null!, crunch=null!;

    // Original two-way radio squelch and acknowledgements. Subtitles carry the
    // words, including when muted. No voice service or microphone is involved.
    void PrepareCues()
    {
        comms=Channel(); impact=Channel();
        send=Wave(Transient(0),false);
        copy=Wave(Transient(1),false);
        crack=Wave(Transient(2),false);
        crunch=Wave(Transient(3),false);
    }

    public void Radio(bool reply)
    {
        comms.Stream=reply?copy:send;
        comms.VolumeLinear=.37f;
        comms.Play();
    }

    public void Impact(bool barrier)
    {
        impact.Stream=barrier?crunch:crack;
        impact.VolumeLinear=barrier?.86f:.61f;
        impact.Play();
    }

    static byte[] Transient(int type)
    {
        int count=MotorSynth.Rate/3;
        var pcm=new byte[2*count];
        var random=new Random(1400+type);
        float lo=0,mid=0;
        for(int i=0;i<count;i++)
        {
            float t=(float)i/MotorSynth.Rate;
            float n=random.NextSingle()*2-1;
            lo+=.045f*(n-lo);
            mid+=.46f*(n-mid);
            float WaveAt(float hz)=>MathF.Sin(MathF.Tau*t*hz);
            float Pulse(float at,float len)=>Math.Clamp((t-at)*400,0,1)*Math.Clamp((at+len-t)*240,0,1);
            float v;
            if(type<2)
            {
                float pitch=type==1?910:1180;
                v=.27f*(mid-lo)*(Pulse(0,.162f)+Pulse(.21f,.09f))
                    +.21f*(Pulse(.041f,.058f)*WaveAt(pitch)+Pulse(.12f,.064f)*WaveAt(pitch*1.25f));
            }
            else
            {
                bool heavy=type==3;
                float age=Math.Max(0,t-.079f);
                v=(n*.9f+mid)*MathF.Exp(-48*t)+
                    (.9f*WaveAt(heavy?67:152)+lo*3)*MathF.Exp(-(heavy?17:29)*t)
                    +.45f*Pulse(.079f,.22f)*(n+WaveAt(heavy?123:476))*MathF.Exp(-27*age);
            }
            short value=(short)(31500*MathF.Tanh(v)*Pulse(0,.33f));
            pcm[i*2]=(byte)value;
            pcm[i*2+1]=(byte)(value>>8);
        }
        return pcm;
    }
}
