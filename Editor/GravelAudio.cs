using Godot;
using System;

namespace TrackLab;

public partial class TrackAudio
{
    AudioStreamPlayer scatter=null!;
    AudioStreamWav[] strikes=[];
    float stoneTravel, stoneGap, stoneHold, lastContact;
    int stoneSequence;

    void ResetScatter()
    {
        scatter?.Stop();
        stoneTravel=stoneGap=stoneHold=lastContact=0;
        stoneSequence=0;
    }

    void GravelSound(TyreContact tyres,float dt)
    {
        float speed=tyres.Speed;
        float weight=Gains.Gravel;
        float speedGain=Mathf.SmoothStep(1,38,speed);
        // Keep the rolling layer under the individual gravel strikes.
        // Its modulation follows distance, so slowing down spreads them out.
        float contact=Math.Clamp(tyres.Gravel,0,1);
        stoneTravel+=speed*dt*contact;
        float texture=MathF.Sin(stoneTravel*1.32f)+.6f*MathF.Sin(stoneTravel*3.93f);
        gravel.VolumeLinear=2.9f*weight;
        gravel.PitchScale=.71f+Math.Min(.69f,speed/54);
        stones.VolumeLinear=weight*(.44f+.115f*speedGain+.075f*texture);
        stones.PitchScale=(.56f+Math.Min(1.03f,speed/65))*(1+.026f*texture);

        stoneHold=Math.Max(0,stoneHold-dt);
        if(speed<1 || stones.StreamPaused)
        {
            if(lastContact>0 || scatter.Playing) ResetScatter();
            return;
        }
        if(contact>0)
        {
            if(stoneHold==0 && (lastContact==0 || stoneTravel>=stoneGap))
            {
                var kind=lastContact==0 ? StoneStrike.Entry : StoneStrike.Scatter;
                Throw(kind,contact);
                stoneGap=stoneTravel+2.6f+(stoneSequence*43%67)*.073f;
            }
            lastContact=contact;
        }
        else if(lastContact>0 && stoneHold==0)
        {
            Throw(StoneStrike.Exit,lastContact);
            lastContact=0;
        }

        void Throw(StoneStrike kind,float fraction)
        {
            float variety=(++stoneSequence*59%97)/96f;
            scatter.Stream=strikes[(int)kind];
            scatter.PitchScale=(.74f+.3f*speedGain+.17f*variety)*BroadcastPitch;
            scatter.VolumeLinear=(kind switch { StoneStrike.Entry=>.76f, StoneStrike.Scatter=>.37f, _=>.39f })*
                (.42f+.58f*speedGain)*MathF.Sqrt(fraction)*(.85f+.25f*variety);
            scatter.Play();
            stoneHold=.077f;
        }
    }
}
