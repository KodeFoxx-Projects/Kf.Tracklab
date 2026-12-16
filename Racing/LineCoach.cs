using System;
using System.Collections.Generic;
using V = System.Numerics.Vector2;

namespace TrackLab;

// Equal-distance samples, independent of render FPS and the 10 Hz history chart.
// Times include the exit. Offsets are signed metres from the road centre.
internal sealed record CornerPass(float Seconds, float Entry, float Exit, float[] Offsets, float[] Speeds)
{
    internal const int Steps=20;
    internal bool Valid(float half) => Seconds is >0 and <120 && Entry is >0 and <150 && Exit is >0 and <150 &&
        Offsets is {Length:Steps+1} && Speeds is {Length:Steps+1} &&
        Array.TrueForAll(Offsets,x=>Math.Abs(x)<=half) && Array.TrueForAll(Speeds,v=>v is >0 and <150);
}

internal sealed record CornerLesson(CornerPass? Reference=null, CornerPass? Human=null,
    bool Active=false, int Regressions=0, bool LapWin=false, bool Simulated=false)
{
    internal float Gain => (Reference?.Seconds??0)-(Human?.Seconds??0);
    internal bool Faster => Human!=null && Reference!=null && Gain>(LapWin?.01f:.02f) &&
        (LapWin || Human.Entry<=Reference.Entry+Math.Max(2,Reference.Entry*.05f)) && Human.Exit>=Reference.Exit-1.5f;
}

internal sealed class LineCoach
{
    // Both the recorder and the line builder use the same fixed gates.
    // Keep both gates inside the shortest practice approach (95 m)
    // and exit straight (80 m), with room for a physics step.
    internal static float Reach(Layout layout,int knot) =>
        Math.Min(layout.Length*.18f,Math.Clamp(42+layout.Radii[knot]*.55f,55,78));

    sealed class Window(int knot,float start,float width)
    {
        internal readonly int Knot=knot;
        internal readonly float Start=start, Width=width;
        internal CornerLesson Lesson=new();
        internal CornerPass? ThisLap;
        internal readonly float[] Offsets=new float[CornerPass.Steps+1], Speeds=new float[CornerPass.Steps+1];
        internal int Next;
        internal double EntryTime;
    }

    readonly Dictionary<int,Window> windows=new();
    readonly float length,half;
    readonly int onlyKnot;
    CornerPass? drillPass;
    float previous,offset,speed;
    double clock;
    bool continuity,wasAI;
    internal int Demonstrating { get; private set; }=-1;
    internal int PendingCount
    {
        get
        {
            int count=0;
            foreach(var w in windows.Values)
                if(w.Lesson is {Human:not null,Reference:null}) count++;
            return count;
        }
    }
    internal SortedDictionary<int,CornerLesson> Pending()
    {
        var result=new SortedDictionary<int,CornerLesson>();
        foreach(var w in windows.Values)
            if(w.Lesson is {Human:not null,Reference:null}) result.Add(w.Knot,w.Lesson);
        return result;
    }

    internal void ApplyTrial(LineTrials.Decision result)
    {
        // A live pass or a new human demonstration may have arrived while
        // the private driver was running. Never replace that newer evidence.
        if(!windows.TryGetValue(result.Knot,out var w) || !ReferenceEquals(w.Lesson,result.Original) ||
            w.Lesson.Reference!=null || !result.Reference.Valid(half)) return;
        var lesson=w.Lesson with {Reference=result.Reference,Simulated=true};
        bool accept=lesson.Faster && result.LapGain>.01f;
        w.Lesson=lesson with {Active=accept};
        string note=accept?$"Your line gained {lesson.Gain:F3} s vs simulated AI · test lap {result.LapGain:F3} s faster":
            lesson.Faster?"Quicker human split · AI kept its line after the lap test":"";
        Changed?.Invoke(w.Knot,w.Lesson,note);
    }
    internal int Trying
    {
        get
        {
            if (wasAI && continuity && onlyKnot<0)
                foreach (var w in windows.Values)
                    if (w.Next>0 && w.Lesson.Active) return w.Knot;
            return -1;
        }
    }
    internal CornerLesson? Lesson(int knot) => windows.TryGetValue(knot,out var w)?w.Lesson:null;
    internal float Progress(int knot) => windows.TryGetValue(knot,out var w)
        ? Math.Clamp((w.Next-1)/(float)CornerPass.Steps,0,1) : 0;
    internal string LastSplit { get; private set; }="";
    internal bool Learned(int knot) => windows.TryGetValue(knot,out var w) && w.Lesson.Active;
    internal event Action<int,CornerLesson,string>? Changed;

    internal LineCoach(Layout layout,float width,int onlyKnot=-1)
    {
        length=layout.Length;
        half=width*.5f;
        this.onlyKnot=onlyKnot;
        foreach(var point in layout.Road)
        {
            int k=point.Segment;
            if ((onlyKnot>=0 && k!=onlyKnot) || (uint)k>=(uint)layout.Radii.Length ||
                layout.Radii[k]<=0 || windows.ContainsKey(k)) continue;
            float reach=Reach(layout,k);
            windows.Add(k,new(k,(point.Distance-reach+length)%length,2*reach));
        }
    }

    internal bool Restore(int knot,CornerLesson lesson)
    {
        if (!windows.TryGetValue(knot,out var w) || lesson.Reference?.Valid(half)==false ||
            lesson.Human?.Valid(half)==false || lesson.Regressions is <0 or >2 ||
            lesson.Active && !lesson.Faster) return false;
        w.Lesson=lesson;
        return true;
    }

    internal void Break(bool failedLine=false)
    {
        if (continuity) foreach(var w in windows.Values)
        {
            if(failedLine && wasAI && w.Next>0 && w.Lesson.Active && onlyKnot<0)
                Review(w,true);
            w.Next=0;
        }
        continuity=false;
        Demonstrating=-1;
    }

    internal void Sample(float distance,float lateral,float velocity,bool ai,float dt)
    {
        float advance=distance-previous;
        if (advance < -length*.5f) advance+=length;
        if (ai!=wasAI || advance<0 || advance>Math.Max(4,velocity*dt*3)) Break();
        if (continuity && advance>0)
        {
            foreach(var w in windows.Values)
            {
                float d=previous-w.Start;
                if (d>length*.5f) d-=length;
                if (d< -length*.5f) d+=length;
                if (d> w.Width || d+advance<0) continue;
                while(w.Next<=CornerPass.Steps)
                {
                    float gate=w.Width*w.Next/CornerPass.Steps;
                    if (gate<d-.001f || gate>d+advance+.001f) break;
                    float t=Math.Clamp((gate-d)/advance,0,1);
                    double time=clock+t*dt;
                    if (w.Next==0)
                    {
                        w.EntryTime=time;
                        if (!ai) Demonstrating=w.Knot;
                    }
                    w.Offsets[w.Next]=float.Lerp(offset,lateral,t);
                    w.Speeds[w.Next]=float.Lerp(speed,velocity,t);
                    if (++w.Next<=CornerPass.Steps) continue;
                    w.Next=0;
                    if (Demonstrating==w.Knot) Demonstrating=-1;
                    var pass=new CornerPass((float)(time-w.EntryTime),w.Speeds[0],w.Speeds[^1],
                        (float[])w.Offsets.Clone(),(float[])w.Speeds.Clone());
                    if (onlyKnot>=0) drillPass=pass;
                    else Compare(w,pass,ai);
                    break;
                }
            }
        }
        previous=distance; offset=lateral; speed=velocity; wasAI=ai; continuity=true; clock+=dt;
    }

    internal void FinishDrill(bool valid,bool manual)
    {
        LastSplit="";
        if (valid && drillPass!=null) Compare(windows[onlyKnot],drillPass,!manual);
        drillPass=null;
        Break();
    }

    // A faster approach may be the result of a better exit from the previous
    // turn. Credit that linked sequence only after a fully manual lap beats
    // the AI. A handoff can still teach an independently comparable corner.
    internal void FinishLap(bool beatAI)
    {
        foreach (var w in windows.Values)
        {
            if (beatAI && w.ThisLap is { } pass)
            {
                if(w.Lesson.Human!=pass) Compare(w,pass,false,true);
                else if(w.Lesson.Reference==null)
                {
                    w.Lesson=w.Lesson with { LapWin=true };
                    Changed?.Invoke(w.Knot,w.Lesson,"");
                }
            }
            w.ThisLap=null;
        }
    }

    void Review(Window w,bool slower)
    {
        int misses=slower?w.Lesson.Regressions+1:0;
        if(misses==w.Lesson.Regressions) return;
        w.Lesson=w.Lesson with {Regressions=misses,Active=misses<2};
        Changed?.Invoke(w.Knot,w.Lesson,w.Lesson.Active?"":"AI reverted after two slower or invalid attempts");
    }

    void Compare(Window w,CornerPass pass,bool ai,bool lapWin=false)
    {
        if (!pass.Valid(half)) return;
        if (!ai && onlyKnot<0) w.ThisLap=pass;
        var old=w.Lesson;
        if(!ai && !lapWin)
            LastSplit=old.Reference is {} target
                ? $"T{w.Knot+1}  {pass.Seconds-target.Seconds:+0.000;-0.000;0.000} s"
                : $"T{w.Knot+1}  saved";
        var next=old;
        string note="";
        if (ai && old.Active)
        {
            // Practice runs follow the selected preset, never the learned trajectory.
            if (onlyKnot>=0) return;
            var baseline=old.Reference!;
            if (Math.Abs(pass.Entry-baseline.Entry)>3) return;
            Review(w,pass.Seconds>baseline.Seconds+.06f);
            return;
        }
        else
        {
            if (ai)
            {
                if (old.Reference!=null && pass.Seconds>=old.Reference.Seconds) return;
                next=old with { Reference=pass,Simulated=false };
            }
            else
            {
                if (old.Human!=null && pass.Seconds>=old.Human.Seconds && (old.Faster || old.Reference==null)) return;
                next=old with { Human=pass,LapWin=lapWin };
                if (old.Reference!=null && !next.Faster) return;
                if (old.Reference==null) note="Your line saved · awaiting an AI reference";
            }
            // A rejected trial needs a new demonstration. Merely updating
            // the AI benchmark cannot make the same rejected line better.
            if (next.Faster && (!ai || old.Regressions<2 && !old.Faster))
            {
                next=next with { Active=true,Regressions=0 };
                note=$"Your line gained {next.Gain:F3} s · AI will try it";
            }
        }
        w.Lesson=next;
        Changed?.Invoke(w.Knot,next,note);
    }
}

public sealed partial class HotLap
{
    readonly SortedDictionary<int,CornerLesson> _demonstrations=new();
    internal LineTrials.Snapshot SnapshotForTrials() =>
        new(_class,_plan,Compound,Wetness,ExportLearning(),new(_lines),new(_demonstrations));
    internal int DemonstrationCount => _demonstrations.Count;
    float[]? _paceHints;
    internal V[] DrivingLine => Attacking ? PlannedTrajectory().Line : _line.Positions;
    internal void ClearDemonstrations()
    {
        if (_demonstrations.Count>0) { _demonstrations.Clear(); _linesChanged=true; }
    }

    internal void RecordLine(LineCoach coach,float dt)
    {
        if (AutoDrive && Attacking && !PitRequested && !StagingCrash &&
            (Damage>0 || Surface is Surface.Grass or Surface.Gravel || Tyres is {Grass:>0} or {Gravel:>0} or {Kerb:>.5f}))
        { coach.Break(failedLine:true); return; }
        // A track-limits mistake breaks the current sample, not the next
        // clean demonstration. Keep invalid AI laps out of the benchmarks.
        if (_state!=State.Running || (AutoDrive && !LapValid) || PitRequested || Damage>0 || StagingCrash ||
            Gear<0 || Speed<2 || Math.Abs(_road.Offset)>_halfWidth ||
            Flag is not (TrackFlag.None or TrackFlag.Green) || Surface is Surface.Pit or Surface.Grass or Surface.Gravel ||
            (AutoDrive && (!Attacking || ManagingHeat || _lineRelief>.05f || CoachingActive || Order==PaceOrder.Conserve)))
        { coach.Break(); return; }
        var tyres=Tyres;
        if (tyres.Grass>0 || tyres.Gravel>0 || tyres.Kerb>.5f) { coach.Break(); return; }
        coach.Sample(_road.Distance,_road.Offset,Speed,AutoDrive,dt);
    }

    internal void UseDemonstration(int knot,CornerLesson lesson)
    {
        if (IsPractice || !CornerPractice.CanStart(_layout,knot)) return;
        if (lesson.Active && lesson.Faster && lesson.Human!.Valid(_halfWidth) && lesson.Reference!.Valid(_halfWidth))
            _demonstrations[knot]=lesson;
        else if (!_demonstrations.Remove(knot)) return;
        _linesChanged=true;
    }

    // Blend in road coordinates, tapering to zero at both gates. Average
    // overlapping demonstrations instead of adding two shifts at a chicane.
    void BlendDemonstrations(V[] line)
    {
        _paceHints=null;
        if (_demonstrations.Count==0) return;
        var road=_layout.Road;
        int n=road.Length-1;
        var sum=new float[n];
        var weight=new float[n];
        _paceHints=new float[n+1];
        foreach(var (k,lesson) in _demonstrations)
        {
            float apex=road[Array.FindIndex(road,s=>s.Segment==k)].Distance;
            float reach=LineCoach.Reach(_layout,k);
            var human=lesson.Human!;
            for(int i=0;i<n;i++)
            {
                float x=MathF.IEEERemainder(road[i].Distance-apex,_layout.Length)/reach;
                if (Math.Abs(x)>=1) continue;
                float u=(x+1)*(.5f*CornerPass.Steps);
                int j=Math.Min((int)u,CornerPass.Steps-1);
                float t=u-j, b=1-t;
                float Smooth(float[] a) => (b*b*b*a[Math.Max(0,j-1)]+(4-6*t*t+3*t*t*t)*a[j]+
                    (4-6*b*b+3*b*b*b)*a[j+1]+t*t*t*a[Math.Min(CornerPass.Steps,j+2)])/6;
                float w=(1-x*x)*(1-x*x);
                sum[i]+=w*Smooth(human.Offsets);
                weight[i]+=w;
                float advantage=Smooth(human.Speeds)/Math.Max(1,Smooth(lesson.Reference!.Speeds))-1;
                _paceHints[i]+=w*Math.Clamp(advantage*.25f,-.035f,.018f);
            }
        }
        for(int i=0;i<n;i++)
        {
            if (weight[i]<=0) continue;
            var right=SurfaceMap.Right(road[i].Tangent);
            float original=V.Dot(line[i]-road[i].Position,right);
            float move=Math.Clamp(sum[i]/weight[i]-original,-2,2);
            float limit=Math.Max(0,_halfWidth-.32f);
            line[i]=road[i].Position+right*Math.Clamp(original+move*.55f*Math.Min(1,weight[i]),-limit,limit);
            _paceHints[i]/=Math.Max(1,weight[i]);
        }
        _paceHints[n]=_paceHints[0];
        line[n]=line[0];
    }
}
