using Godot;
using System;
using System.Threading.Tasks;

namespace TrackLab;

public sealed partial class HotLap
{
    // Match the wet setup from the driving-trace fixture, keeping the
    // player's ordinary lesson launch dry.
    internal void PrepareWetShiftCheck()
    {
        ResetCar();
        IsPractice=false;
        if(!ConfigureTyres(TyreCompound.Wet,1)) throw new InvalidOperationException("Wet shift setup");
    }
}

public partial class TrackAudio
{
    internal async Task VerifyShiftFeedback(Func<Task> frame)
    {
        static void Check(bool ok,string context)
        {
            if(!ok) throw new InvalidOperationException("Gear feedback · "+context);
        }
        const float dt=1f/60,step=1f/120;
        foreach(int rate in new[]{1,8})
        {
            int total=0,frames=0,attacks=0,shifts=0;
            foreach(var bend in Enum.GetValues<PracticeExample.Bend>())
            foreach(var model in new[]{CarClass.Formula,CarClass.GT})
            foreach(bool rain in new[]{false,true})
            {
                var track=PracticeExample.CircuitFor(bend);
                var layout=Geometry.Build(track);
                var drill=new CornerPractice(track,layout,new RaceLine(track,layout),model,1);
                var car=drill.Race;
                if(rain) car.PrepareWetShiftCheck();
                drill.Retry(LineChoice.Reference,false);
                Start(model);
                int active=0,prior=0,last=0;
                for(int tick=0;!drill.Finished && tick<120*90;tick++)
                {
                    drill.Step(step,0,0,0);
                    if(!drill.Running && !drill.Finished) continue;
                    active++;
                    if(prior!=0 && prior!=car.Gear) total++;
                    prior=car.Gear;
                    if(active%(2*rate)!=0 && !drill.Finished && active!=1) continue;
                    frames++;
                    float age=attackAge;
                    Follow(car,dt,0,car.Tyres,rate);
                    bool changed=last!=0 && last!=car.Gear;
                    Check(gear==car.Gear && changed==(shiftAge==0),$"{bend} {model} at {rate}x, tick {tick}");
                    if(changed)
                    {
                        shifts++;
                        Check(upshift==(car.Gear>last),"shift direction");
                        bool trigger=age+dt>=.17f;
                        Check((attackAge==0)==trigger && (rate>1 || trigger),"attack spacing");
                        if(trigger)
                        {
                            Check(shift.Playing && bark.Playing,"paired clutch and engine attack");
                            attacks++;
                        }
                    }
                    else Check(attackAge>0,"duplicate attack");
                    last=car.Gear;
                }
                Check(drill.Finished && drill.Valid,"invalid approach");
                // Allow Godot to retire stopped playbacks before replacing
                // the motor streams for the next run. Keep every assertion
                // on the simulation tick that produced the sound.
                Stop();
                await frame();
            }
            Check(total==shifts && shifts>0 && (rate==1?attacks==shifts:attacks<shifts),"shift coverage");
            GD.Print($"Shift feedback {rate}x · {frames} frames · {shifts}/{total} transitions · {attacks} attacks · {shifts-attacks} merged");
        }
        Start(CarClass.GT);
        void Change(int next,int rate=1)=>FollowMotor(next,.68f,.4f,0,35,dt,rate);
        Change(3); Change(2);
        Check(shiftAge==0 && attackAge==0 && !upshift,"first downshift");
        PauseDriving();
        Check(shift.StreamPaused && bark.StreamPaused,"pause both one-shots");
        Silence(false);
        Change(3);
        Check(shiftAge>0 && attackAge>0 && !upshift,"suppress rapid reversal");
        Change(3);
        Check(shiftAge>dt && attackAge>dt,"no deferred blip");
        CancelOneShots();
        Change(5,8);
        Check(!shift.Playing && !bark.Playing && gear==5,"reset without stale shift");
        Stop();
        GD.Print("Shift feedback passed · paired attacks, rapid reversal, pause and reset");
    }
}
