using Godot;
using System;

namespace TrackLab;

public partial class Studio
{
    [Flags]
    enum ClipEvent { None=0, Start=1, Cut=2, Impact=4, Service=8, Fitted=16, Release=32,
        Recovery=64, Lap=128, Takeover=256 }

    // Sample the displayed vehicle and lens together. The clock follows the
    // picture even when the underlying simulation is running at 8x.
    readonly record struct ClipFrame(double At,Transform3D Car,Transform3D Lens,float Fov,float Near,
        float Steering,float Roll,Vector4 Angles,bool Brake,float Rain,float Wetness,TyreCompound Compound,PitService Service,
        float Remaining,int Stops,int Hits,float Side,float ImpactSpeed,int Lap,bool Auto,
        int Camera,int Fleet,Transform3D Truck,Transform3D Bed,ClipEvent Events,int MarkTick=0,
        float OrthoSize=0,float Far=4500,int Strikes=0);

    sealed partial class ReplayTape
    {
        internal const int Capacity=900;
        readonly ClipFrame[] frames=new ClipFrame[Capacity];
        // TLR1 never stored revs. Keep these with the live ring only.
        readonly byte[] revLights=new byte[Capacity];
        internal byte RevLights(int i)=>revLights[Index(i)];
        readonly RaceCar.WheelPose[] wheels=new RaceCar.WheelPose[4*Capacity];
        readonly RaceCar.ShellStrike[] hits=new RaceCar.ShellStrike[RaceCar.StrikeLimit*Capacity];
        readonly Transform3D[] panels=new Transform3D[RaceCar.PanelLimit*Capacity];
        int next;
        internal int Count { get; private set; }
        internal double Clock;
        internal void Clear() { Count=next=MarkCount=stampCursor=0; Clock=0; }
        int Index(int i)=>(next+Capacity-Count+i)%Capacity;
        internal ref readonly ClipFrame this[int i]=>ref frames[Index(i)];
        internal ReadOnlySpan<RaceCar.WheelPose> Wheels(int i)=>wheels.AsSpan(Index(i)*4,4);
        internal ReadOnlySpan<RaceCar.ShellStrike> Strikes(int i)=>hits.AsSpan(Index(i)*RaceCar.StrikeLimit,this[i].Strikes);
        internal ReadOnlySpan<Transform3D> Panels(int i)=>panels.AsSpan(Index(i)*RaceCar.PanelLimit,RaceCar.PanelLimit);
        internal void AppendFrame(in ClipFrame frame,ReadOnlySpan<RaceCar.WheelPose> poses,
            ReadOnlySpan<RaceCar.ShellStrike> impacts,ReadOnlySpan<Transform3D> parts)
        {
            if(Count>=Capacity || poses.Length!=4 || impacts.Length!=frame.Strikes ||
                impacts.Length>RaceCar.StrikeLimit || parts.Length!=RaceCar.PanelLimit)
                throw new System.IO.InvalidDataException();
            frames[next]=frame;
            revLights[next]=0;
            poses.CopyTo(wheels.AsSpan(next*4,4));
            impacts.CopyTo(hits.AsSpan(next*RaceCar.StrikeLimit));
            parts.CopyTo(panels.AsSpan(next*RaceCar.PanelLimit));
            Clock=frame.At;
            next=(next+1)%Capacity;
            Count++;
        }
        internal void Record(RaceCar body,in ClipFrame frame)
        {
            var events=ClipEvent.None;
            if(Count==0) events=ClipEvent.Start;
            else
            {
                ref readonly var prev=ref this[Count-1];
                if(frame.Hits>prev.Hits) events|=ClipEvent.Impact;
                if(frame.Compound!=prev.Compound) events|=ClipEvent.Fitted;
                if(frame.Remaining>0 && prev.Remaining<=0) events|=ClipEvent.Service;
                if(frame.Remaining<=0 && prev.Remaining>0) events|=ClipEvent.Release;
                if(frame.Fleet>=0 && prev.Fleet<0) events|=ClipEvent.Recovery;
                if(frame.Lap>prev.Lap) events|=ClipEvent.Lap;
                if(frame.Auto!=prev.Auto) events|=ClipEvent.Takeover;
                // At 8× the chase camera can travel over 20 m in one sample.
                // A moving car and lens covering the same distance are one shot.
                Vector3 travel=frame.Lens.Origin-prev.Lens.Origin;
                bool jump=travel.LengthSquared()>400 && (travel-(frame.Car.Origin-prev.Car.Origin)).LengthSquared()>400;
                if(prev.Camera!=frame.Camera || (prev.OrthoSize>0)!=(frame.OrthoSize>0) || jump ||
                    frame.Lens.Basis.Z.Dot(prev.Lens.Basis.Z)<.6f) events|=ClipEvent.Cut;
                if(Clock<=prev.At || events==ClipEvent.None && Clock-prev.At<1d/30-.0001) return;
            }
            frames[next]=frame with {Events=events,Strikes=body.ShellStrikes.Length};
            revLights[next]=body.RevLights;
            body.RecordWheels(wheels.AsSpan(4*next,4));
            body.ShellStrikes.CopyTo(hits.AsSpan(RaceCar.StrikeLimit*next));
            body.RecordPanels(panels.AsSpan(RaceCar.PanelLimit*next,RaceCar.PanelLimit));
            next=(next+1)%Capacity;
            Count=Math.Min(Count+1,Capacity);
        }
    }

    ReplayTape? liveTape;
    void RecordDirector(double dt)
    {
        if(practice!=null || racePaused || backInPit || dt<=0 || recordRace) return;
        var body=inRecovery && doubleCar!=null?doubleCar:model;
        var tape=liveTape??=new();
        tape.Clock+=Math.Min(.1,dt);
        bool beforeHit=inRecovery && doubleCar!=null && !replayedHit;
        tape.Record(body,new(tape.Clock,body.Transform,camera.Transform,camera.Fov,camera.Near,
            race.Steering,body.RecordedRoll,body.WheelAngles(race),race.Brake>.1f,rainLevel,race.TrackWetness,body.Compound,race.LastService,
            race.ServiceRemaining,race.CompletedStops,beforeHit?0:race.ImpactCount,race.ImpactSide,
            race.ImpactSpeed,race.Lap,race.AutoDrive,inRecovery?-10:ActiveRaceCamera,
            rig==null?-1:recoveryFleet,rig?.Transform??default,rig?.BedPose??default,ClipEvent.None,markTick,
            camera.Projection==Camera3D.ProjectionType.Orthogonal?camera.Size:0,camera.Far));
    }
}
