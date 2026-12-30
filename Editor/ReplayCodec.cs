using Godot;
using System;
using System.Buffers;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;

namespace TrackLab;

public partial class Studio
{
    // Both directions use the same explicit little-endian fields. Never persist
    // engine handles, struct padding, live node references or profile data.
    sealed class ReplayCodec(BinaryWriter? output,BinaryReader? input)
    {
        static void Require(bool ok)
        {
            if(!ok) throw new InvalidDataException("Invalid replay data.");
        }

        int Integer(int value,int min,int max)
        {
            value=input?.ReadInt32()??value;
            Require(value>=min && value<=max);
            output?.Write(value);
            return value;
        }

        float Number(float value,float min=0,float max=1)
        {
            value=input?.ReadSingle()??value;
            Require(value>=min && value<=max);
            output?.Write(value);
            return value;
        }

        bool Flag(bool value)
        {
            byte encoded=input?.ReadByte()??(value?(byte)1:(byte)0);
            Require(encoded<=1);
            output?.Write(encoded);
            return encoded!=0;
        }

        Vector3 Point(Vector3 v,float bound)=>new(Number(v.X,-bound,bound),Number(v.Y,-bound,bound),Number(v.Z,-bound,bound));

        Transform3D Pose(Transform3D t,bool rigid=true)
        {
            var basis=new Basis(Point(t.Basis.X,16),Point(t.Basis.Y,16),Point(t.Basis.Z,16));
            if(rigid)
            {
                Require(basis.Determinant() is >.98f and <1.02f &&
                    Math.Abs(basis.X.LengthSquared()-1)<.01f && Math.Abs(basis.Y.LengthSquared()-1)<.01f &&
                    Math.Abs(basis.Z.LengthSquared()-1)<.01f && Math.Abs(basis.X.Dot(basis.Y))<.01f &&
                    Math.Abs(basis.X.Dot(basis.Z))<.01f && Math.Abs(basis.Y.Dot(basis.Z))<.01f);
            }
            else Require(Math.Abs(basis.Determinant())>1e-8f);
            return new(basis,Point(t.Origin,250000));
        }

        RaceCar.WheelPose Wheel(RaceCar.WheelPose w)
        {
            var stage=(WheelDamage)Integer((int)w.Stage,0,(int)WheelDamage.Detached);
            if(stage==WheelDamage.Intact) return default;
            float impact=Number(w.Impact,0,500);
            bool bare=Flag(w.Bare),cracked=Flag(w.Cracked);
            var wheel=Pose(w.Wheel,false);
            var link=stage==WheelDamage.Hanging?Pose(w.Link,false):default;
            // Loading the recovery truck clears detached parts and their shadows.
            // Persist absence explicitly, never a singular zero transform.
            bool casing=bare && Flag(w.Tyre!=default);
            var tyre=casing?Pose(w.Tyre,false):default;
            var chip=cracked?Pose(w.Chip,false):default;
            var shadow=stage==WheelDamage.Detached && Flag(w.Shadow!=default)?Pose(w.Shadow,false):default;
            var tyreShadow=casing?Pose(w.TyreShadow,false):default;
            RaceCar.RimStrike spark=new(Point(w.Spark.Origin,250000),Point(w.Spark.Velocity,100),Number(w.Spark.Age));
            return new(stage,impact,bare,cracked,wheel,link,tyre,chip,shadow,tyreShadow,spark);
        }

        TyreCompound Set(TyreCompound value)=>(TyreCompound)Integer((int)value,0,(int)TyreCompound.Standard);
        TyreState Tread(TyreState t,bool motion)
        {
            var state=new TyreState(Number(t.TempC,-100,1000),Number(t.Wear),Number(t.Grip,0,4),
                Number(t.Health),Number(t.Pickup),Number(t.Utilisation),Number(t.LockDamage));
            if(!motion) return state;
            var code=input?.ReadByte()??(byte)t.Motion;
            Require(code<=(byte)TyreMotion.Spinning);
            output?.Write(code);
            return state with { Motion=(TyreMotion)code };
        }
        PitService Service(PitService s)=>new((PitWork)Integer((int)s.Reason,0,(int)PitWork.CrackedRim),
            Number(s.Duration,0,30),Integer(s.Damage,0,4),Number(s.FuelBefore),Number(s.FuelAfter),Set(s.OldSet),Set(s.NewSet));

        ClipFrame Frame(in ClipFrame f,double time,double previous)
        {
            time=input?.ReadDouble()??time;
            Require(time is >=0 and <=ReplayClips.MaxSeconds && (previous<0?time==0:time>previous));
            output?.Write(time);
            var car=Pose(f.Car);
            var lens=Pose(f.Lens);
            float fov=Number(f.Fov,1,179),near=Number(f.Near,.001f,100),steering=Number(f.Steering,-2,2),roll=Number(f.Roll,-64,64);
            Vector4 angles=new(Number(f.Angles.X,-8,8),Number(f.Angles.Y,-8,8),Number(f.Angles.Z,-8,8),Number(f.Angles.W,-8,8));
            bool brake=Flag(f.Brake);
            float rain=Number(f.Rain),wetness=Number(f.Wetness);
            var compound=Set(f.Compound);
            var service=Service(f.Service);
            float remaining=Number(f.Remaining,0,service.Duration);
            int stops=Integer(f.Stops,0,1_000_000),hits=Integer(f.Hits,0,1_000_000);
            float side=Number(f.Side,-1.001f,1.001f),speed=Number(f.ImpactSpeed,0,500);
            int lap=Integer(f.Lap,0,1_000_000);
            bool auto=Flag(f.Auto);
            int camera=Integer(f.Camera,-10,int.MaxValue),fleet=Integer(f.Fleet,-1,RecoveryRig.FleetCount-1);
            Require(camera is -10 or -1 || Enum.IsDefined((Chase)camera) || Enum.IsDefined((PitView)camera));
            var truck=fleet>=0?Pose(f.Truck):default;
            var bed=fleet>=0?Pose(f.Bed):default;
            var events=(ClipEvent)Integer((int)f.Events,0,511);
            int tick=Integer(f.MarkTick,0,int.MaxValue);
            float ortho=Number(f.OrthoSize,0,500000),far=Number(f.Far,near+.01f,500000);
            Require(ortho==0 || ortho>=.01f);
            return new(time,car,lens,fov,near,steering,roll,angles,brake,rain,wetness,compound,service,
                remaining,stops,hits,side,speed,lap,auto,camera,fleet,truck,bed,events,tick,ortho,far);
        }

        internal void Transfer(ReplayTape tape,string key,int variant,CarClass type,int first=0,int last=0)
        {
            bool truck=type==CarClass.Truck;
            bool offRoad=type is CarClass.MonsterTruck or CarClass.StadiumTruck;
            var compression=Vehicle.CompressionRange(type);
            // Preserve the original clip range and accept full suspension travel.
            float pitchLimit=Math.Max(.028f,RaceCar.SuspensionPitchFor(type,1));
            // TLR3 adds tyre readings and contact cues. Old clips retain
            // absent measurements when trimmed or saved again.
            // TLR4 keeps timing eligibility and mixed-control laps through trims.
            // TLR5 adds one motion byte per recorded tyre. Older clips have no lock/spin sample.
            const int original=0x31524c54, suspension=0x32524c54, contacts=0x33524c54, timing=0x34524c54, motion=0x35524c54;
            // TLR6 keeps the observed light rig. No sky is inferred when resaving older tapes.
            const int atmosphere=0x36524c54;
            const int heave=0x37524c54; // TLR7 adds chassis compression after landing.
            // TLR8 adds off-road body roll and true vehicle speed for steering at any playback rate.
            const int steering=0x38524c54;
            int format=Integer(steering,original,steering);
            Require(format is original or contacts or timing or motion or atmosphere or heave or steering ||
                truck && format==suspension);
            byte[] fingerprint=Convert.FromHexString(key);
            if(input!=null) Require(input.ReadBytes(fingerprint.Length).AsSpan().SequenceEqual(fingerprint));
            else output!.Write(fingerprint);
            Integer(variant,variant,variant);
            int count=Integer(last-first+1,2,ReplayTape.Capacity);
            double previous=-1,origin=input==null?tape[first].At:0;
            int startTick=0,endTick=0;
            Span<RaceCar.WheelPose> poses=stackalloc RaceCar.WheelPose[4];
            Span<RaceCar.ShellStrike> strikes=stackalloc RaceCar.ShellStrike[RaceCar.StrikeLimit];
            Span<Transform3D> panels=stackalloc Transform3D[RaceCar.PanelLimit];
            for(int i=0;i<count;i++)
            {
                var f=input==null?tape[first+i]:default;
                var frame=Frame(f,f.At-origin,previous);
                if(format>=heave || truck && format!=original) frame=frame with
                {
                    SuspensionPitch=Number(f.SuspensionPitch,-pitchLimit,pitchLimit),
                    CabRoll=truck ? Number(f.CabRoll,-.056f,.056f) :
                        offRoad && format>=steering ? Number(f.CabRoll,-HotLap.OffRoadRollLimit,HotLap.OffRoadRollLimit) : 0
                };
                if(format>=steering)
                {
                    // A trimmed legacy recording can still lack a measured speed.
                    float speed=Number(f.Speed,-1,500);
                    Require(speed==-1 || speed>=0);
                    frame=frame with { Speed=speed };
                }
                if(format>=heave) frame=frame with { Compression=Number(f.Compression,compression.Min,compression.Max),Airborne=Flag(f.Airborne) };
                if(format>=contacts)
                {
                    if(Flag(f.Tyres.HasValue))
                    {
                        var t=f.Tyres.GetValueOrDefault();
                        bool slip=format>=motion;
                        frame=frame with { Tyres=new(Tread(t.FL,slip),Tread(t.FR,slip),Tread(t.RL,slip),Tread(t.RR,slip)) };
                    }
                    frame=frame with { RimMask=Integer(f.RimMask,-1,15), RimOnset=Integer(f.RimOnset,0,15) };
                    if((frame.Events&ClipEvent.Impact)!=0)
                        frame=frame with { Cue=new((BarrierMaterial)Integer((int)f.Cue.Material,0,(int)BarrierMaterial.PitEnd),
                            (WheelDamage)Integer((int)f.Cue.Wheel,0,(int)WheelDamage.Detached),
                            Flag(f.Cue.Damaged),Flag(f.Cue.Glancing)) };
                }
                if(format>=timing)
                {
                    int status=Integer((int?)f.Timing??-1,-1,(int)SplitStatus.Invalid);
                    frame=frame with { Timing=status<0?null:(SplitStatus)status, Owners=Integer(f.Owners,0,3) };
                }
                if(format>=atmosphere && Flag(f.Sky.HasValue))
                {
                    var sky=f.Sky.GetValueOrDefault();
                    float rain=Number(sky.Rain);
                    float? sun=Flag(sky.Sun.HasValue)?Number(sky.Sun.GetValueOrDefault()):null;
                    frame=frame with { Sky=new(rain,sun,Number(sky.Hour,0,24),Flag(sky.Moving)) };
                }
                Require(frame.MarkTick>=endTick);
                if(i==0) startTick=frame.MarkTick;
                endTick=frame.MarkTick;
                previous=frame.At;
                for(int j=0;j<4;j++) poses[j]=Wheel(input==null?tape.Wheels(first+i)[j]:default);
                int n=Integer(f.Strikes,0,RaceCar.StrikeLimit);
                for(int j=0;j<n;j++)
                {
                    var hit=input==null?tape.Strikes(first+i)[j]:default;
                    strikes[j]=new(Number(hit.Side,-1.001f,1.001f),Number(hit.Speed,0,500),Integer(hit.Corner,-1,3),
                        Flag(hit.Break),Flag(hit.Front),Flag(hit.Rear),Integer(hit.Suspension,-1,3),Flag(hit.Broken),
                        Number(hit.LinkSpeed,0,500));
                }
                for(int j=0;j<panels.Length;j++)
                {
                    var part=input==null?tape.Panels(first+i)[j]:default;
                    panels[j]=Flag(part!=default)?Pose(part,false):default;
                }
                if(input!=null) tape.AppendFrame(frame with{Strikes=n},poses,strikes[..n],panels);
            }
            int begin=input==null?tape.FirstMark(startTick):0;
            int marks=Integer(input==null?tape.MarksThrough(endTick)-begin:0,0,ReplayTape.StampLimit);
            int earliest=Math.Max(0,startTick-38*120);
            for(int i=0;i<marks;i++)
            {
                var mark=input==null?tape.MarkAt(i+begin):default;
                earliest=Integer(mark.Tick,earliest,endTick);
                var pose=Pose(mark.Pose,false);
                float opacity=Number(mark.Opacity);
                int surface=Integer(mark.Surface,0,2);
                if(input!=null) tape.Stamp(new(earliest,pose,opacity,surface));
            }
        }
    }

    // Long clips wrap the same lossless fields in Brotli. Bound both
    // sides independently, including a full wreck with all parts visible.
    const uint PackedReplay=0x5a524c54; // TLRZ
    const int MaxUnpacked=48+ReplayTape.Capacity*2700+ReplayTape.StampLimit*60;

    byte[] SaveReplayBytes()
    {
        if(playback is not {} p || p.First<0 || p.Last>=p.Tape.Count || p.First>=p.Last) return [];
        using var buffer=new MemoryStream((p.Last-p.First+1)*260+48);
        using var output=new BinaryWriter(buffer);
        new ReplayCodec(output,null).Transfer(p.Tape,LapRecords.Key(track,layout,carClass),Variant,carClass,p.First,p.Last);
        if(buffer.Length>1024*1024)
        {
            int length=checked((int)buffer.Length);
            byte[] packed=new byte[Math.Min(length,ReplayClips.MaxBytes)];
            if(BrotliEncoder.TryCompress(buffer.GetBuffer().AsSpan(0,length),packed.AsSpan(8),out int size,1,20))
            {
                BinaryPrimitives.WriteUInt32LittleEndian(packed,PackedReplay);
                BinaryPrimitives.WriteInt32LittleEndian(packed.AsSpan(4),length);
                return packed[..(8+size)];
            }
            if(length>ReplayClips.MaxBytes) throw new InvalidDataException("Replay exceeds the local clip limit.");
        }
        return buffer.ToArray();
    }

    ReplayTape? ReadReplayBytes(byte[] data)
    {
        if(data.Length is <8 or >ReplayClips.MaxBytes) return null;
        try
        {
            if(BinaryPrimitives.ReadUInt32LittleEndian(data)==PackedReplay)
            {
                int length=BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(4));
                if(length is <=0 or >MaxUnpacked) return null;
                var raw=new byte[length];
                using var decoder=new BrotliDecoder();
                if(decoder.Decompress(data.AsSpan(8),raw,out int read,out int written)!=OperationStatus.Done ||
                    read!=data.Length-8 || written!=length) return null;
                data=raw;
            }
            using var buffer=new MemoryStream(data,false);
            using var input=new BinaryReader(buffer);
            var tape=new ReplayTape();
            new ReplayCodec(null,input).Transfer(tape,LapRecords.Key(track,layout,carClass),Variant,carClass);
            return buffer.Position==buffer.Length?tape:null;
        }
        catch(Exception e) when(e is IOException or InvalidDataException) { return null; }
    }

    bool PlayReplayBytes(byte[] data,string startLabel="")
    {
        if(ReadReplayBytes(data) is not {} tape) return false;
        tape.StartLabel=startLabel;
        // Restore the launcher focus before StartReplay snapshots the live UI.
        CloseReplayLibrary();
        StartReplay(tape);
        return true;
    }
}
