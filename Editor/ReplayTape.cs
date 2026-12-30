using Godot;
using System;

namespace TrackLab;

public partial class Studio
{
    [Flags]
    enum ClipEvent { None=0, Start=1, Cut=2, Impact=4, Service=8, Fitted=16, Release=32,
        Recovery=64, Lap=128, Takeover=256 }

    readonly record struct ClipTyres(TyreState FL,TyreState FR,TyreState RL,TyreState RR)
    {
        internal TyreState this[int i]=>i switch {0=>FL,1=>FR,2=>RL,3=>RR,_=>throw new ArgumentOutOfRangeException(nameof(i))};
    }

    // Sample the displayed vehicle and lens together. The clock follows the
    // picture even when the underlying simulation is running at 8x.
    readonly record struct ClipFrame(double At,Transform3D Car,Transform3D Lens,float Fov,float Near,
        float Steering,float Roll,Vector4 Angles,bool Brake,float Rain,float Wetness,TyreCompound Compound,PitService Service,
        float Remaining,int Stops,int Hits,float Side,float ImpactSpeed,int Lap,bool Auto,
        int Camera,int Fleet,Transform3D Truck,Transform3D Bed,ClipEvent Events,int MarkTick=0,
        float OrthoSize=0,float Far=4500,int Strikes=0,float SuspensionPitch=0,float CabRoll=0,
        ClipTyres? Tyres=null,int RimMask=-1,int RimOnset=0,ImpactCue Cue=default,
        SplitStatus? Timing=null,int Owners=0,CircuitWorld.SkyState? Sky=null,float Compression=0,bool Airborne=false,float Speed=-1);

    sealed partial class ReplayTape
    {
        // Keep 30 pictures per second with spare slots for cuts and incidents.
        // Expire by elapsed presentation time even at low frame rates.
        internal const int Capacity=32*ReplayClips.MaxSeconds;
        readonly ClipFrame[] frames=new ClipFrame[Capacity];
        // TLR1 never stored revs. Keep these with the live ring only.
        readonly byte[] revLights=new byte[Capacity];
        internal byte RevLights(int i)=>revLights[Index(i)];
        // Most frames have no damaged parts. Allocate a small block on the first
        // hit in that second, then reuse it as the circular buffer wraps.
        sealed class Parts<T>(int stride) where T:struct,IEquatable<T>
        {
            const int Block=32;
            readonly T[] empty=new T[stride];
            readonly T[]?[] blocks=new T[(Capacity+Block-1)/Block][];
            internal int Slots
            {
                get
                {
                    int slots=empty.Length;
                    foreach(var block in blocks) slots+=block?.Length??0;
                    return slots;
                }
            }
            internal ReadOnlySpan<T> Get(int slot)=>blocks[slot/Block] is {} data
                ? data.AsSpan(slot%Block*stride,stride) : empty;
            internal void Store(int slot,ReadOnlySpan<T> values)
            {
                ref var block=ref blocks[slot/Block];
                if(block==null && !values.ContainsAnyExcept(default(T))) return;
                block??=new T[Block*stride];
                values.CopyTo(block.AsSpan(slot%Block*stride,stride));
            }
        }
        readonly Parts<RaceCar.WheelPose> wheels=new(4);
        readonly Parts<RaceCar.ShellStrike> hits=new(RaceCar.StrikeLimit);
        readonly Parts<Transform3D> panels=new(RaceCar.PanelLimit);
        int next;
        internal int Count { get; private set; }
        internal double Clock;
        internal string StartLabel="";
        internal void Clear() { Count=next=MarkCount=stampCursor=0; Clock=0; StartLabel=""; }
        int Index(int i)=>(next+Capacity-Count+i)%Capacity;
        internal ref readonly ClipFrame this[int i]=>ref frames[Index(i)];
        internal ReadOnlySpan<RaceCar.WheelPose> Wheels(int i)=>wheels.Get(Index(i));
        internal ReadOnlySpan<RaceCar.ShellStrike> Strikes(int i)=>hits.Get(Index(i))[..this[i].Strikes];
        internal ReadOnlySpan<Transform3D> Panels(int i)=>panels.Get(Index(i));
        internal void AppendFrame(in ClipFrame frame,ReadOnlySpan<RaceCar.WheelPose> poses,
            ReadOnlySpan<RaceCar.ShellStrike> impacts,ReadOnlySpan<Transform3D> parts)
        {
            if(Count>=Capacity || poses.Length!=4 || impacts.Length!=frame.Strikes ||
                impacts.Length>RaceCar.StrikeLimit || parts.Length!=RaceCar.PanelLimit)
                throw new System.IO.InvalidDataException();
            frames[next]=frame;
            revLights[next]=0;
            wheels.Store(next,poses);
            hits.Store(next,impacts);
            panels.Store(next,parts);
            Clock=frame.At;
            next=(next+1)%Capacity;
            Count++;
        }
        internal void Record(RaceCar body,in ClipFrame frame)
        {
            var events=ClipEvent.None;
            int onset=frame.RimOnset;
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
                if(Clock<=prev.At) return;
                if(Clock-prev.At<1d/30-.0001)
                {
                    if(events==ClipEvent.None && frame.RimMask==prev.RimMask && onset==0) return;
                    // A continuous flurry of cuts must not evict minutes of driving.
                    // Beyond the spare event budget, merge sub-frame changes.
                    if(Count>30*(Clock-this[0].At)+ReplayClips.MaxSeconds)
                    {
                        events|=prev.Events;
                        onset|=prev.RimOnset;
                        next=Index(Count-1);
                        Count--;
                    }
                }
            }
            frames[next]=frame with {Events=events,Strikes=body.ShellStrikes.Length,RimOnset=onset,
                Cue=(events&ClipEvent.Impact)!=0 ? frame.Cue : default,
                SuspensionPitch=body.SuspensionPitch,CabRoll=body.CabRoll,Compression=body.Compression,Airborne=body.Airborne};
            revLights[next]=body.RevLights;
            Span<RaceCar.WheelPose> poses=stackalloc RaceCar.WheelPose[4];
            Span<Transform3D> parts=stackalloc Transform3D[RaceCar.PanelLimit];
            body.RecordWheels(poses);
            body.RecordPanels(parts);
            wheels.Store(next,poses);
            hits.Store(next,body.ShellStrikes);
            panels.Store(next,parts);
            next=(next+1)%Capacity;
            Count=Math.Min(Count+1,Capacity);
            while(Count>1 && frame.At-this[0].At>ReplayClips.MaxSeconds) Count--;
        }
    }

    ReplayTape? liveTape;
    void RecordDirector(double dt,int rimOnset=0)
    {
        if(practice!=null || racePaused || backInPit || dt<=0 || recordRace) return;
        var body=inRecovery && doubleCar!=null?doubleCar:model;
        var tape=liveTape??=new();
        if(tape.Count==0) tape.StartLabel=sessionStartLabel;
        tape.Clock+=Math.Min(.1,dt);
        bool beforeHit=inRecovery && doubleCar!=null && !replayedHit;
        var (steer,brake,angles,speed)=body==doubleCar?replayControls:(race.Steering,race.Brake>.1f,body.WheelAngles(race),race.Speed);
        tape.Record(body,new(tape.Clock,body.Transform,camera.Transform,camera.Fov,camera.Near,
            steer,body.RecordedRoll,angles,brake,rainLevel,race.TrackWetness,body.Compound,race.LastService,
            race.ServiceRemaining,race.CompletedStops,beforeHit?0:race.ImpactCount,race.ImpactSide,
            race.ImpactSpeed,race.Lap,race.AutoDrive,inRecovery?-10:ActiveRaceCamera,
            rig==null?-1:recoveryFleet,rig?.Transform??default,rig?.BedPose??default,ClipEvent.None,markTick,
            camera.Projection==Camera3D.ProjectionType.Orthogonal?camera.Size:0,camera.Far,
            Tyres:body==doubleCar?null:new(race.TyreAt(0),race.TyreAt(1),race.TyreAt(2),race.TyreAt(3)),
            RimMask:body.RimContacts,RimOnset:rimOnset,Cue:wallCue,
            Timing:changingWeather?SplitStatus.Practice:race.SectorStatus,Owners:owners,Sky:world.CurrentSky,Speed:speed));
    }
}
