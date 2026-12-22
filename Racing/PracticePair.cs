using System;
using V = System.Numerics.Vector2;

namespace TrackLab;

public sealed partial class CornerPractice
{
    // Guided trials live only as long as this drill. Sample both drives at
    // the same road distances, irrespective of how quickly each gets there.
    internal sealed class Pair
    {
        internal const int Steps=240;
        internal readonly record struct Sample(V Position,float Speed,float Time);
        internal sealed record Pass(Sample[] Path,LineChoice Line,bool Manual,Markers Marks,
            bool Missed,float? Release,float Minimum,float? Pickup,float Exit,float Gate,float Finish,
            float ApexSpeed,float ExitSpeed);

        internal Pass? Reference, Other;
        internal float Start, End, Exit;
        internal float? LeadChange;
        internal bool Short, Rejected;
        internal float Metres(int i)=>float.Lerp(Start,End,i/(float)Steps);
        internal int Index(float metres)=>Math.Clamp((int)MathF.Round((metres-Start)/(End-Start)*Steps),0,Steps);
        internal Sample[] Path=new Sample[Steps+1];
        internal int Next;
        internal float Previous;
        internal Sample Last;
        internal bool Comparison=>Other!=null && Reference!=null;

        internal void Compare()
        {
            if(Reference==null || Other==null) return;
            int leader=0;
            float? crossing=null;
            for(int i=1;i<=Steps;i++)
            {
                float Gap(int p)=>Other.Path[p].Time-Reference.Path[p].Time;
                float gap=Gap(i),before=Gap(i-1);
                if(before*gap<=0 && gap!=before)
                    crossing=float.Lerp(Metres(i-1),Metres(i),before/(before-gap));
                if(Math.Abs(gap)<.005f) continue;
                if(leader!=0 && Math.Sign(gap)!=leader) LeadChange=crossing;
                leader=Math.Sign(gap);
            }
        }
    }

    internal Pair? Lesson {get; private set;}
    internal void Guide() => Lesson=new();

    void StartTrace(Pair pair)
    {
        if(!Manual && Choice==LineChoice.Reference) pair.Reference=null;
        pair.Other=null;
        pair.LeadChange=null;
        pair.Short=DownstreamGate<_exit+80;
        pair.Start=_entry-_apex;
        pair.End=DownstreamGate-_apex;
        pair.Exit=_exit-_apex;
        pair.Next=0;
        pair.Rejected=false;
        pair.Path=new Pair.Sample[Pair.Steps+1];
    }

    void SampleTrace(Pair pair,float current,Pair.Sample? finish=null)
    {
        if(Race.Tyres.Grass>0 || Race.Tyres.Gravel>0) pair.Rejected=true;
        var end=finish??new Pair.Sample(Race.Position,Race.Speed,Time);
        if(pair.Next==0)
        {
            pair.Path[pair.Next++]=pair.Last;
            if(pair.Reference is {} a && Math.Abs(EntrySpeed-a.Path[0].Speed)>.01f) pair.Rejected=true;
        }
        while(pair.Next<=Pair.Steps && pair.Metres(pair.Next)<=current)
        {
            float t=(pair.Metres(pair.Next)-pair.Previous)/Math.Max(.0001f,current-pair.Previous);
            var start=pair.Last;
            pair.Path[pair.Next++]=new(V.Lerp(start.Position,end.Position,t),
                float.Lerp(start.Speed,end.Speed,t),float.Lerp(start.Time,end.Time,t));
        }
        pair.Previous=current;
        pair.Last=end;
        if(!Finished) return;
        if(pair.Rejected || !Valid || DownstreamTime==null || pair.Next!=Pair.Steps+1 ||
           Choice==LineChoice.Kerb && !Manual && !ClippedKerb)
        {
            pair.Rejected=true;
            return;
        }
        var pass=new Pair.Pass(pair.Path,Choice,Manual,Driven,MissedInside,BrakeRelease,
            MinimumAt,ThrottlePickup,ExitTime,DownstreamTime.Value,Time,ApexSpeed,ExitSpeed);
        if(!Manual && Choice==LineChoice.Reference) pair.Reference=pass;
        else if(pair.Reference!=null) pair.Other=pass;
        pair.Compare();
    }
}
