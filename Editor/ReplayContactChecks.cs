using Godot;
using System;

namespace TrackLab;

public partial class Studio
{
    void VerifyReplayContact(ClipFrame sample)
    {
        static void Check(bool ok,string detail)
        {
            if(!ok) throw new InvalidOperationException("Replay marks · "+detail);
        }
        var tape=new ReplayTape();
        const int start=(1<<22)-192;
        var panels=new Transform3D[RaceCar.PanelLimit];
        var wheels=new RaceCar.WheelPose[4];
        // 96 simulation ticks per picture. The car moves 24 m. Start after
        // both the tape and the visible mark ring have already wrapped.
        for(int tick=start-ReplayTape.StampLimit;tick<=start+288;tick++)
        {
            int age=tick-start;
            var pose=sample.Car;
            pose.Origin+=Vector3.Right*(age*.25f);
            tape.Stamp(new(tick,pose,.75f,age<=96?0:age<=192?1:2));
        }
        Check(tape.MarkCount==ReplayTape.StampLimit,"bounded history");
        for(int i=0;i<5;i++)
        {
            var pose=sample.Car;
            pose.Origin+=Vector3.Right*(24*i);
            if(i==2) wheels[0]=wheels[0] with {Stage=WheelDamage.Torn,Bare=true,Wheel=Transform3D.Identity};
            tape.AppendFrame(sample with {At=i*.125,Car=pose,Camera=0,Hits=i>=2?1:0,ImpactSpeed=i>=2?23:0,
                MarkTick=start+96*i,Remaining=0,Events=i==2?ClipEvent.Impact:ClipEvent.None,Strikes=0,
                RimMask=i>=2?1:0,RimOnset=i==2?1:0},
                wheels,[],panels);
        }
        bool render=DisplayServer.GetName()!="headless";
        var wasMuted=muted;
        int checkedMarks=0;
        try
        {
            StartReplay(tape);
            VerifyReplayPayload(SaveReplayBytes());
            Check(PlayReplayBytes(SaveReplayBytes()),"reopen marks");
            var p=playback!;
            void At(int ticks)
            {
                SeekReplay(p,ticks/768d);
                int end=p.Tape.MarksThrough(start+ticks);
                Check(shownMarkTick==start+ticks && shownThrough==end &&
                    replayPatches.VisibleInstanceCount==MarkLimit,"clock or count at "+ticks);
                if(!render) return;
                for(int i=end-MarkLimit;i<end;i++)
                {
                    int slot=i%MarkLimit;
                    var m=p.Tape.MarkAt(i);
                    var data=replayPatches.GetInstanceCustomData(slot);
                    int birth=(int)data.R+((int)data.A<<11)+(((int)data.B>>2)<<22);
                    Check(replayPatches.GetInstanceTransform(slot).IsEqualApprox(m.Pose) &&
                        birth==m.Tick && data.G==m.Opacity && ((int)data.B&3)==m.Surface,
                        "overwritten segment at "+ticks);
                    checkedMarks++;
                }
            }
            foreach(int tick in new[]{0,48,192,288,48,48,96,0}) At(tick);
            Check(sound.ContactState==default,"silent seeks");
            muted=false;
            AdvanceReplay(p,.0625);
            Check(sound.ContactState==(true,false,false,false,false),"rubber at half frame");
            AdvanceReplay(p,.125);
            Check(sound.ContactState==(false,true,false,false,false),"grass before impact");
            AdvanceReplay(p,.0625);
            Check(sound.ContactState==(false,true,false,true,true),"impact and bare wheel");
            AdvanceReplay(p,.0625);
            Check(sound.ContactState.gravel && !sound.ContactState.grass,"gravel after impact");
            muted=true;
            AdvanceReplay(p,.01);
            Check(sound.ContactState==default,"mute");
            muted=false;
            SeekReplay(p,0);
            AdvanceReplay(p,.25);
            Check(sound.ContactState.impact,"impact on forward skip");
            SeekReplay(p,.1);
            Check(sound.ContactState==default,"rewind stops active cues");
            AdvanceReplay(p,.02);
            Check(sound.ContactState.skid,"resume");
            ToggleReplay(p);
            Check(sound.ContactState==default,"pause");
            AdvanceReplay(p,.02);
            Check(p.Time<.125 && sound.ContactState==default,"paused clock");
            ToggleReplay(p);
            AdvanceReplay(p,.04);
            Check(sound.ContactState.grass,"resume after pause");
            AdvanceReplay(p,0);
            Check(sound.ContactState==default,"stopped clock");
            AdvanceReplay(p,1);
            Check(p.Index==p.Tape.Count-1 && !p.Playing && sound.ContactState==default,"last frame");
            GD.Print($"Replay contact passed · 8 seeks · {checkedMarks} transforms · rubber, grass, impact, rim and gravel");
        }
        finally { muted=wasMuted; ReturnToLive(); }
        Check(sound.ContactState==default,"release");
    }
}

public partial class TrackAudio
{
    internal (bool skid,bool grass,bool gravel,bool rim,bool impact) ContactState=>
        (replaySkid?.Playing==true,replayGrass?.Playing==true,replayGravel?.Playing==true,
         replayRim?.Playing==true,replayImpact?.Playing==true);
}
