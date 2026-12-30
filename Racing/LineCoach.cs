using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using V = System.Numerics.Vector2;

namespace TrackLab;

// Steering demand and response are signed fractions of lock. G is measured
// in the car frame, so braking and sideways load remain separate.
[method: JsonConstructor]
internal readonly record struct CornerMotion(float Demand=float.NaN,float Steering=float.NaN,
    float LateralG=float.NaN,float LongitudinalG=float.NaN)
{
    internal bool Valid=>Demand is >=-1 and <=1 && Steering is >=-1 and <=1 &&
        float.IsFinite(LateralG) && float.IsFinite(LongitudinalG);
    internal CornerMotion Toward(CornerMotion next,float t)=>new(
        float.Lerp(Demand,next.Demand,t),float.Lerp(Steering,next.Steering,t),
        float.Lerp(LateralG,next.LateralG,t),float.Lerp(LongitudinalG,next.LongitudinalG,t));
}

// Pedals after assists, at the same gates as the trajectory.
internal sealed record CornerPedals(float[] Throttle,float[] Brake,DriveAssist Assist=(DriveAssist)255)
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public CornerMotion[]? Motion {get;init;}
    static bool Valid(float[] values) => values is {Length:CornerPass.Steps+1} &&
        Array.TrueForAll(values,value=>value is >=0 and <=1);
    internal bool Complete => Enum.IsDefined(Assist) && Valid(Throttle) && Valid(Brake) &&
        (Motion==null || Motion.Length==CornerPass.Steps+1 && Array.TrueForAll(Motion,m=>m.Valid));
}

// A private driver may already have several flying laps of learning. Match
// the order, pace and grip at entry before treating a live time as a loss.
internal readonly record struct LineConditions(PaceOrder Order,float Pace,float Grip)
{
    internal bool Matches(LineConditions? other)=>other is not {} run ||
        Order==run.Order && Math.Abs(Pace-run.Pace)<=.015f && Math.Abs(Grip-run.Grip)<=.05f;
}

// Equal-distance samples, independent of render FPS and the 10 Hz history chart.
// Times include the exit. Offsets are signed metres from the road centre.
internal sealed record CornerPass(float Seconds, float Entry, float Exit, float[] Offsets, float[] Speeds)
{
    // Lap numbers belong to a stint. Historical lessons must not claim
    // a lap in the session that reloads them.
    [JsonIgnore] internal int? SourceLap { get; init; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public LineConditions? Conditions {get;init;}
    // Missing or malformed optional channels never invalidate a usable line.
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public CornerPedals? Pedals { get; init => field=value is {Complete:true}?value:null; }
    internal const int Steps=20;
    internal bool Valid(float half) => Seconds is >0 and <120 && Entry is >0 and <150 && Exit is >0 and <150 &&
        Offsets is {Length:Steps+1} && Speeds is {Length:Steps+1} &&
        Array.TrueForAll(Offsets,x=>Math.Abs(x)<=half) && Array.TrueForAll(Speeds,v=>v is >0 and <150);
}

internal sealed record CornerLesson(CornerPass? Reference=null, CornerPass? Human=null,
    bool Active=false, int Regressions=0, bool LapWin=false, bool Simulated=false,
    bool CheckExit=false,float ExitBaseline=0,float VerifiedLapGain=0,
    CornerPass? ManualBest=null,CornerPass? RecordedAI=null,bool ExitChecked=false,
    LinkedSection? Proposal=null,LinkedResult? Linked=null)
{
    // A weather observation can enter a private dry trial, never a live
    // benchmark. Only a verified result is eligible for the saved line.
    [JsonIgnore] internal bool FromPractice {get;init;}
    [JsonIgnore] internal bool TestingPedals {get;init;}
    internal float Gain => (Reference?.Seconds??0)-(Human?.Seconds??0);
    // Exit speed is a reason to run a trial, never enough to adopt the line.
    internal bool ExitCandidate => Human!=null && Reference!=null && !Faster && Gain>=-.15f &&
        Human.Entry<=Reference.Entry+Math.Max(2,Reference.Entry*.05f) && Human.Exit>=Reference.Exit+1.5f;
    internal bool ExitVerified => Simulated && (Faster || ExitCandidate) && ExitBaseline>Reference!.Seconds && VerifiedLapGain>.01f;
    internal bool Pending => Proposal!=null || Human!=null && (Reference==null || CheckExit);
    internal bool Faster => Human!=null && Reference!=null && Gain>(LapWin?.01f:.02f) &&
        (LapWin || Human.Entry<=Reference.Entry+Math.Max(2,Reference.Entry*.05f)) && Human.Exit>=Reference.Exit-1.5f;

    internal string TrialVerdict(Layout layout)
    {
        if(Linked is {} link) return link.Verdict(layout,Active);
        if(Reference==null || Human==null) return "";
        if(Active) return ExitVerified?$"Faster exit · AI test lap {VerifiedLapGain:F3} s faster":
            $"Your line gained {Gain:F3} s vs simulated AI · test lap {VerifiedLapGain:F3} s faster";
        if(ExitCandidate) return "AI kept its line · Faster exit did not improve both the next stretch and the lap";
        if(Faster) return "AI kept its line · Quicker split did not pass the full lap check";
        if(!LapWin && Human.Entry>Reference.Entry+Math.Max(2,Reference.Entry*.05f))
            return "AI kept its line · Try again at a closer entry speed";
        if(Gain>.02f && Human.Exit<Reference.Exit-1.5f)
            return "AI kept its line · You gained time but lost too much exit speed";
        return Gain<-.02f?$"Simulated AI was {-Gain:F3} s faster through this turn":
            "AI kept its line · Splits were too close to switch";
    }
}

internal sealed partial class LineCoach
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
        internal CornerPass? ThisLap, AwaitingExit, AiPass;
        internal bool? ExitLapWin;
        internal readonly float[] Offsets=new float[CornerPass.Steps+1], Speeds=new float[CornerPass.Steps+1];
        internal CornerPedals? Pedals;
        internal int Next;
        internal int? SourceLap;
        internal LineConditions? Conditions;
        internal double EntryTime;
        internal bool Following,LiveLine,Comparable;
        internal float MeasuredSplit;
        internal bool Continuous;
        internal float ThroughTime;
    }

    readonly Dictionary<int,Window> windows=new();
    readonly Layout layout;
    readonly float length,half;
    readonly int onlyKnot;
    readonly bool measureExits;
    internal bool ObserveOnly {get;init;}
    CornerPass? drillPass;
    float previous,offset,speed;
    float lastThrottle,lastBrake;
    CornerMotion? lastMotion;
    DriveAssist lastAssist;
    double clock;
    bool continuity,wasAI,recording;
    int awaitingExits;
    internal int Demonstrating { get; private set; }=-1;
    internal int PendingCount
    {
        get
        {
            int count=0;
            foreach(var w in windows.Values)
                if(w.Lesson.Pending) count++;
            return count;
        }
    }
    internal bool NeedsReference
    {
        get
        {
            foreach(var w in windows.Values)
                if(w.Lesson.Pending && w.Lesson.Reference==null) return true;
            return false;
        }
    }
    // Queue fresh passes as well as recalled ones. Consume a request once,
    // so a missing simulated baseline never starts a new job on every tick.
    internal bool TrialRequested { get; private set; }
    internal void RequestTrial() => TrialRequested=true;
    internal SortedDictionary<int,CornerLesson> TakePending()
    {
        TrialRequested=false;
        var result=new SortedDictionary<int,CornerLesson>();
        foreach(var w in windows.Values)
        {
            if(w.Lesson.Pending) result[w.Knot]=w.Lesson;
            if(w.Lesson.Proposal is {} section)
                foreach(var turn in section.Turns)
                    result[turn.Knot]=windows[turn.Knot].Lesson;
        }
        return result;
    }

    // A recorded AI pass can supply a reference before the private
    // comparison returns. Remember only the knot so a later correction
    // supersedes that decision before the next safe trajectory change.
    readonly HashSet<int> staged=new();
    internal bool HasStaged => staged.Count!=0;

    internal void UpdateLine(HotLap race,int knot,float dt)
    {
        if(Lesson(knot) is not {} lesson) return;
        if(race.AutoDrive && race.FlyingLap && race.LapTime>dt)
            staged.Add(knot);
        else race.UseDemonstration(knot,lesson);
    }

    internal void FlushLines(HotLap race,float dt)
    {
        if(!HasStaged || race.AutoDrive && race.FlyingLap && race.LapTime>dt) return;
        foreach(int knot in staged) race.UseDemonstration(knot,windows[knot].Lesson);
        staged.Clear();
    }

    internal void ApplyTrial(LineTrials.Decision result)
    {
        // A live pass or a new human demonstration may have arrived while
        // the private driver was running. Never replace that newer evidence.
        if(!windows.TryGetValue(result.Knot,out var w) || !ReferenceEquals(w.Lesson,result.Original) ||
            !w.Lesson.Pending && result.Linked==null || !result.Reference.Valid(half)) return;
        var lesson=w.Lesson with {Reference=result.Reference,Simulated=true,CheckExit=false,
            Proposal=null,Linked=result.Linked,Human=result.Human??w.Lesson.Human,
            RecordedAI=w.Lesson.RecordedAI ?? (w.Lesson.Simulated?null:w.Lesson.Reference),
            ExitBaseline=result.ExitBaseline,VerifiedLapGain=result.LapGain};
        bool accept=lesson.FromPractice ? lesson.ExitVerified && result.Repeated :
            result.Linked?.Verified ?? (lesson.ExitVerified || (!result.Original.CheckExit && lesson.Faster && result.LapGain>.01f));
        w.Lesson=lesson with {Active=accept,ExitChecked=lesson.ExitChecked || accept,Regressions=0};
        if(accept && result.Linked!=null) watchSections=true;
        string verdict=lesson.FromPractice ? accept
            ? $"Dry replay · Both exit and lap improved twice · {result.LapGain:F3} s minimum lap gain"
            : "Dry replay · No repeatable gain through the exit and lap" : w.Lesson.TrialVerdict(layout);
        Changed?.Invoke(w.Knot,w.Lesson,verdict);
    }
    internal int Trying
    {
        get
        {
            if (wasAI && continuity && onlyKnot<0)
                foreach (var w in windows.Values)
                    if (w.Next>0 && w.LiveLine && w.Lesson.Active) return w.Knot;
            return -1;
        }
    }
    internal CornerLesson? Lesson(int knot) => windows.TryGetValue(knot,out var w)?w.Lesson:null;
    internal float Progress(int knot) => windows.TryGetValue(knot,out var w)
        ? Math.Clamp((w.Next-1)/(float)CornerPass.Steps,0,1) : 0;
    internal string LastSplit { get; private set; }="";
    internal bool Learned(int knot) => windows.TryGetValue(knot,out var w) && w.Lesson.Active;
    internal event Action<int,CornerLesson,string>? Changed;
    internal int? SourceLap { get; set; }
    internal event Action<int>? Started,Completed;
    internal event Action<int,CornerPass>? Demonstrated;
    internal event Action<int,CornerPass,float,bool>? MeasuredExit;
    internal event Action<string>? Reviewed;

    internal float ThroughTime(int knot)=>windows[knot].ThroughTime;
    internal LineCoach(Layout layout,float width,int onlyKnot=-1,bool measureExits=false,CarClass car=CarClass.Truck)
    {
        this.layout=layout;
        length=layout.Length;
        // A legal tyre contact can put the chassis beyond the painted edge.
        // RecordLine checks each wheel. This is the outer bound for saved traces.
        half=Vehicle.For(car).TrackLimit(SurfaceMap.MaxHalfWidth(layout,width*.5f));
        this.onlyKnot=onlyKnot;
        this.measureExits=measureExits;
        foreach(var point in layout.Road)
        {
            int k=point.Segment;
            if ((onlyKnot>=0 && k!=onlyKnot) || (uint)k>=(uint)layout.Radii.Length ||
                layout.Radii[k]<=0 || layout.TurnNumber(k)==0 || windows.ContainsKey(k)) continue;
            float reach=Reach(layout,k);
            windows.Add(k,new(k,(point.Distance-reach+length)%length,2*reach));
        }
        ConnectWindows();
    }

    internal bool Restore(int knot,CornerLesson lesson)
    {
        if (!windows.TryGetValue(knot,out var w) || lesson.Reference?.Valid(half)==false ||
            lesson.Human?.Valid(half)==false || lesson.ManualBest?.Valid(half)==false ||
            lesson.RecordedAI?.Valid(half)==false || lesson.Regressions is <0 or >2 ||
            // Legacy rechecks can be awaiting their first reference, or have
            // a quick split that still needs downstream verification.
            lesson.CheckExit && (lesson.Active || lesson.Human==null || lesson.ExitChecked && !lesson.ExitCandidate) ||
            !ValidSection(knot,lesson) ||
            lesson.Active && !lesson.Faster && !lesson.ExitVerified && lesson.Linked?.Verified!=true) return false;
        w.Lesson=lesson;
        if(lesson.Active && lesson.Linked!=null) watchSections=true;
        return true;
    }

    // Older builds saved fast splits immediately. Keep their measured
    // passes, but verify the exit and lap on the private driver before use.
    internal bool RestoreSaved(int knot,CornerLesson lesson)
    {
        if(!Restore(knot,lesson)) return false;
        if(!lesson.ExitChecked && lesson.Proposal==null && (lesson.Active || lesson.Pending))
            windows[knot].Lesson=lesson with {Active=false,CheckExit=true};
        return true;
    }

    internal bool QueueObservation(int knot,CornerPass pass)
    {
        if(ObserveOnly || !windows.TryGetValue(knot,out var w) || w.Lesson.Active || w.Lesson.Pending ||
            w.Lesson.Human!=null || w.Lesson.ManualBest!=null || !pass.Valid(half)) return false;
        w.Lesson=w.Lesson with {Human=pass,CheckExit=true,FromPractice=true};
        RequestTrial();
        return true;
    }

    // A handoff ends an incomplete split. A complete human split can still
    // clear the exit under AI control, without recording a mixed line.
    internal void SwitchDriver() => ResetSamples(false,true,"Driver changed");
    internal void Break(bool failedLine=false,string reason="Interrupted section") => ResetSamples(failedLine,false,reason);

    V[]? installedLine;
    PaceOrder installedOrder;
    internal void CheckLine(V[]? line,PaceOrder order)
    {
        if(installedLine==line && installedOrder==order) return;
        if(installedLine!=null)
        {
            // A partial run and a previous strike belong to the old setup.
            if(wasAI) Break();
            foreach(var w in windows.Values)
                if(w.Lesson is {Active:true,Regressions:1})
                {
                    w.Lesson=w.Lesson with {Regressions=0};
                    Changed?.Invoke(w.Knot,w.Lesson,"");
                }
        }
        installedLine=line;
        installedOrder=order;
    }

    void ResetSamples(bool failedLine,bool handoff,string reason)
    {
        if(failedLine && wasAI)
            foreach(var link in liveSections.Keys) ReviewSection(link,true,reason);
        liveSections.Clear();
        recent.Clear();
        approachMetres=0;
        if (continuity) foreach(var w in windows.Values)
        {
            if(!wasAI && w.Next>0 || !handoff && w.AwaitingExit!=null) Interrupted?.Invoke(w.Knot,reason);
            if(failedLine && wasAI && w.LiveLine && (w.Next>0 || w.Following) &&
                w.Lesson is {Active:true,Linked:null}) Review(w,true,reason);
            w.Next=0;
            w.Pedals=null;
            w.Continuous=false;
            w.LiveLine=w.Comparable=false;
            w.Following=false;
            if(!handoff) w.AwaitingExit=null;
        }
        if(!handoff) { continuity=false; awaitingExits=0; }
        recording=false;
        Demonstrating=-1;
    }

    internal void Sample(float distance,float lateral,float velocity,bool ai,float dt,bool record=true,
        float throttle=float.NaN,float brake=float.NaN,DriveAssist assist=DriveAssist.Off,CornerMotion? motion=null,
        LineConditions? conditions=null)
    {
        // An ineligible AI lap can finish a human exit after handback.
        // Otherwise skip the gate scan during preparation and cool-down.
        if(!record && awaitingExits==0) { Break(); return; }
        float advance=distance-previous;
        if (advance < -length*.5f) advance+=length;
        if (advance<0 || advance>Math.Max(4,velocity*dt*3)) Break();
        else if(ai!=wasAI || !record && recording) SwitchDriver();
        if (continuity && advance>0)
        {
            bool paired=throttle is >=0 and <=1 && brake is >=0 and <=1 && assist==lastAssist &&
                lastThrottle is >=0 and <=1 && lastBrake is >=0 and <=1;
            if(recording) approachMetres+=advance;
            foreach(var w in windows.Values)
            {
                float d=previous-w.Start;
                if (d>length*.5f) d-=length;
                if (d< -length*.5f) d+=length;
                if(w.Following || w.AwaitingExit!=null)
                {
                    // Measure entry to a fixed point beyond the normal gate.
                    // Keep the entire window under half a lap, including on short loops.
                    float end=w.Width+Math.Min(80,.1f*length);
                    if(d+advance>=end)
                    {
                        float fraction=Math.Clamp((end-d)/advance,0,1);
                        double clear=clock+fraction*dt;
                        float exit=float.Lerp(speed,velocity,fraction);
                        if(w.AwaitingExit is {} demo)
                        {
                            w.AwaitingExit=null;
                            awaitingExits--;
                            bool complete=w.Continuous && !ai && demo.Valid(half);
                            if(!complete && demo.Pedals!=null) demo=demo with {Pedals=null};
                            if(ObserveOnly && !complete) Interrupted?.Invoke(w.Knot,"Incomplete clean approach");
                            if(!ObserveOnly) Compare(w,demo,false,w.ExitLapWin==true,complete && HasLinkedEntry(w));
                            // Chasing a line requires the same driver from the approach
                            // through the extended exit, even for an otherwise valid split.
                            if(complete)
                            {
                                MeasuredExit?.Invoke(w.Knot,demo,(float)(clear-w.EntryTime),false);
                                Demonstrated?.Invoke(w.Knot,demo);
                                if(!ObserveOnly) CompleteSection(w,demo,clear,exit,false);
                            }
                            if(w.ExitLapWin.HasValue) w.ThisLap=null;
                            continue;
                        }
                        w.Following=false;
                        w.ThroughTime=(float)(clear-w.EntryTime);
                        if(w.Continuous && w.AiPass is {} recorded)
                        {
                            MeasuredExit?.Invoke(w.Knot,recorded,w.ThroughTime,true);
                            CompleteSection(w,recorded,clear,exit,true);
                        }
                        if(w.Lesson.Linked is {} link && link.Last==w.Knot) liveSections.Remove(link);
                        if(w.Comparable && w.Lesson is {Active:true,Linked:null})
                        {
                            float elapsed=w.Lesson.ExitVerified?w.ThroughTime:w.MeasuredSplit;
                            float baseline=w.Lesson.ExitVerified?w.Lesson.ExitBaseline:w.Lesson.Reference!.Seconds;
                            bool slower=elapsed>baseline+.06f;
                            if(slower || w.Lesson.Regressions!=0)
                                Review(w,slower,$"AI {(w.Lesson.ExitVerified?"through exit":"split")} {Delta(elapsed-baseline)}");
                        }
                    }
                }
                if (!recording || d> w.Width || d+advance<0) continue;
                bool motionPair=motion is {Valid:true} && lastMotion is {Valid:true};
                if(!paired || !motionPair && w.Pedals?.Motion!=null) w.Pedals=null;
                while(w.Next<=CornerPass.Steps)
                {
                    float gate=w.Width*w.Next/CornerPass.Steps;
                    if (gate<d-.001f || gate>d+advance+.001f) break;
                    float t=Math.Clamp((gate-d)/advance,0,1);
                    double time=clock+t*dt;
                    if (w.Next==0)
                    {
                        // Require a fresh approach after a cut or a handover
                        // before linking this entry to another demonstration.
                        w.Continuous=approachMetres-(1-t)*advance>=
                            (ObserveOnly?Math.Min(100,length*.2f):Math.Min(25,length*.05f));
                        if(paired && w.Continuous)
                            w.Pedals=new(new float[CornerPass.Steps+1],new float[CornerPass.Steps+1],assist)
                                {Motion=motionPair?new CornerMotion[CornerPass.Steps+1]:null};
                        w.EntryTime=time;
                        w.Conditions=conditions;
                        w.SourceLap=ai?null:SourceLap;
                        w.LiveLine=ai && onlyKnot<0 && w.Lesson.Active && !staged.Contains(w.Knot);
                        w.Comparable=false;
                        if(ai && watchSections) BeginSection(w);
                        if (!ai) { Demonstrating=w.Knot; Started?.Invoke(w.Knot); }
                    }
                    w.Offsets[w.Next]=float.Lerp(offset,lateral,t);
                    w.Speeds[w.Next]=float.Lerp(speed,velocity,t);
                    if(w.Pedals is {} pedals)
                    {
                        pedals.Throttle[w.Next]=float.Lerp(lastThrottle,throttle,t);
                        pedals.Brake[w.Next]=float.Lerp(lastBrake,brake,t);
                        if(pedals.Motion is {} samples)
                            samples[w.Next]=lastMotion!.Value.Toward(motion!.Value,t);
                    }
                    if (++w.Next<=CornerPass.Steps) continue;
                    w.Next=0;
                    if (Demonstrating==w.Knot) Demonstrating=-1;
                    var pass=new CornerPass((float)(time-w.EntryTime),w.Speeds[0],w.Speeds[^1],
                        (float[])w.Offsets.Clone(),(float[])w.Speeds.Clone()) {SourceLap=w.SourceLap,Pedals=w.Pedals,Conditions=w.Conditions};
                    w.Pedals=null;
                    if (onlyKnot>=0) drillPass=pass;
                    else if(ai)
                    {
                        Compare(w,pass,true);
                        w.AiPass=pass;
                        if(measureExits || watchSections) w.Following=true;
                    }
                    else
                    {
                        // Keep the measured split unchanged, but never teach a
                        // fast chicane entry that runs off at the next apex.
                        w.AwaitingExit=pass;
                        awaitingExits++;
                        w.ExitLapWin=null;
                    }
                    break;
                }
            }
        }
        lastThrottle=throttle; lastBrake=brake; lastAssist=assist; lastMotion=motion;
        previous=distance; offset=lateral; speed=velocity; wasAI=ai; recording=record; continuity=true; clock+=dt;
    }

    internal void FinishDrill(bool valid,bool manual)
    {
        LastSplit="";
        if (valid && drillPass!=null) Compare(windows[onlyKnot],drillPass,!manual);
        drillPass=null;
        Break();
    }

    // Keep the solo-lap bonus separate from continuous, gate-timed sections.
    internal void FinishLap(bool beatAI)
    {
        foreach (var w in windows.Values)
        {
            // The finish stripe may lie between the split and its exit gate.
            if(w.AwaitingExit!=null) w.ExitLapWin=beatAI;
            if (beatAI && w.ThisLap is { } pass)
            {
                if(w.Lesson.Human!=pass) Compare(w,pass,false,true);
                else if(w.Lesson.Reference==null)
                {
                    w.Lesson=w.Lesson with { LapWin=true };
                    RequestTrial();
                    Changed?.Invoke(w.Knot,w.Lesson,"");
                }
            }
            w.ThisLap=null;
        }
    }

    static string Delta(float seconds)=>FormattableString.Invariant($"{seconds:+0.000;-0.000;0.000} s");

    void Review(Window w,bool slower,string reason)
    {
        int misses=slower?w.Lesson.Regressions+1:0;
        if(misses==w.Lesson.Regressions) return;
        if(w.Lesson.Linked==null) Reviewed?.Invoke($"T{layout.TurnNumber(w.Knot)} · {reason} · {misses}/2");
        w.Lesson=w.Lesson with {Regressions=misses,Active=misses<2};
        Changed?.Invoke(w.Knot,w.Lesson,w.Lesson.Active?"":$"AI reverted after two slower or invalid attempts · {reason}");
    }

    void Compare(Window w,CornerPass pass,bool ai,bool lapWin=false,bool linkedEntry=false)
    {
        if (!pass.Valid(half)) return;
        if (!ai && onlyKnot<0)
        {
            w.ThisLap=pass;
            if(!lapWin) Completed?.Invoke(w.Knot);
        }
        var old=w.Lesson;
        if(old.Active && old.Linked!=null) return;
        // Retain a measured comparison even when this pass cannot become
        // a lesson. Never describe a private test as a recorded AI drive.
        if(!lapWin && !old.Pending && !old.Active &&
            (ai && old.Simulated && (old.RecordedAI==null || pass.Seconds<old.RecordedAI.Seconds) ||
             !ai && (old.ManualBest==null || pass.Seconds<old.ManualBest.Seconds)))
        {
            old=w.Lesson=ai?old with {RecordedAI=pass}:old with {ManualBest=pass};
            Changed?.Invoke(w.Knot,old,"");
        }
        if(!ai && !lapWin)
            LastSplit=old.Reference is {} target
                ? $"T{layout.TurnNumber(w.Knot)}  {pass.Seconds-target.Seconds:+0.000;-0.000;0.000} s"
                : $"T{layout.TurnNumber(w.Knot)}  saved";
        var next=old;
        string note="";
        if (ai && old.Active)
        {
            // Practice runs follow the selected preset, never the learned trajectory.
            if (!w.LiveLine) return;
            var baseline=old.Reference!;
            if (Math.Abs(pass.Entry-baseline.Entry)>3 || baseline.Conditions?.Matches(pass.Conditions)==false) return;
            // Count a downstream excursion even when the split itself won.
            w.MeasuredSplit=pass.Seconds;
            w.Comparable=true;
            w.Following=true;
            return;
        }
        else
        {
            if (ai)
            {
                if(old.Proposal!=null) return;
                // A new AI benchmark cannot certify the missing exit of an
                // old human pass, even after its private trial was rejected.
                if(old.Human!=null && !old.ExitChecked) return;
                if (old.Reference!=null && pass.Seconds>=old.Reference.Seconds) return;
                next=old with { Reference=pass,Simulated=false,CheckExit=false,ExitBaseline=0,VerifiedLapGain=0,Linked=null };
                if(old.Pending) note="AI kept its line · No advantage through the turn";
            }
            else
            {
                if (old.ExitChecked && old.Human!=null && pass.Seconds>=old.Human.Seconds &&
                    (old.Active || old.Faster || old.Reference==null)) return;
                next=old with { Human=pass,LapWin=lapWin,CheckExit=false,ExitBaseline=0,VerifiedLapGain=0,ExitChecked=true,Linked=null,Proposal=null,FromPractice=false };
                if (old.Reference!=null && !next.Faster && (!next.ExitCandidate || old.Active)) return;
                // Let the private driver test a connected section before
                // committing its last bend as an independent local gain.
                if(linkedEntry && next.Faster && !old.Active) return;
                if (old.Reference==null) note="Your line saved · awaiting an AI reference";
            }
            // A rejected trial needs a new demonstration. Merely updating
            // the AI benchmark cannot make the same rejected line better.
            if(next.ExitCandidate && (!ai || old.Reference==null || old.CheckExit))
            {
                next=next with { CheckExit=true,Regressions=0 };
                note="Faster exit saved · awaiting AI lap test";
            }
            else if (next.Faster && (!ai || old.Regressions<2 && !old.Faster))
            {
                next=next with { Active=true,Regressions=0 };
                note=$"Your line gained {next.Gain:F3} s · AI will try it";
            }
        }
        w.Lesson=next;
        if(next.Pending) RequestTrial();
        Changed?.Invoke(w.Knot,next,note);
    }
}

public sealed partial class HotLap
{
    readonly SortedDictionary<int,CornerLesson> _demonstrations=new();
    internal LineTrials.Snapshot SnapshotForTrials() =>
        new(_class,_plan,Compound,Wetness,ExportLearning(),new(_lines),new(_demonstrations),TimeOfDay,Mode,StartingFuel,Order);
    internal int DemonstrationCount => _demonstrations.Count;
    float[]? _paceHints;
    internal V[] DrivingLine => _jumpRun?.Line ?? (Attacking ? PlannedTrajectory().Line : PreparationLine);
    internal V[]? DrivingReference => Attacking && _baseTrajectory is {} original &&
        original.Line!=_attackLine ? original.Line : null;
    internal void ClearDemonstrations()
    {
        if (_demonstrations.Count>0) { _demonstrations.Clear(); _linesChanged=true; }
    }

    internal void RecordLine(LineCoach coach,float dt)
    {
        if(AutoDrive) coach.CheckLine(_attackLine,Order);
        // A voluntary stop can carry the car past the white line under braking.
        // Discard the interrupted sample without penalising the learned line.
        if (DriverRequestedTow) { coach.Break(reason:"Flatbed requested"); return; }
        // A car leaving the asphalt can raise its own yellow on this tick.
        // External cautions and damaged cars cannot judge a learned line.
        bool ownYellow=Flag==TrackFlag.Yellow && _offTrack && _hazardTime<=0 && DebrisSeconds<=0 && _wrongWay<=.4f;
        if (_state!=State.Running || PitRequested || Damage>0 || StagingCrash ||
            Gear<0 || Speed<2 || Surface==Surface.Pit ||
            Flag is not (TrackFlag.None or TrackFlag.Green) && !ownYellow)
        {
            coach.Break(reason:PitRequested || Surface==Surface.Pit?"Pit lane":Damage>0?"Damage":
                Flag is not (TrackFlag.None or TrackFlag.Green)?"Unsafe flag":"Interrupted section");
            return;
        }
        bool judging=AutoDrive && Attacking && !_missingApex && !ManagingHeat && !CoachingActive && Order!=PaceOrder.Conserve;
        if(!WithinTrackLimits)
        {
            coach.Break(failedLine:judging,reason:"Track limits");
            return;
        }
        bool record=!AutoDrive || (LapValid && judging && _lineRelief<=.05f);
        coach.Sample(_road.Distance,_road.Offset,Speed,AutoDrive,dt,record,
            AppliedThrottle,AppliedBrake,AutoDrive?DriveAssist.Off:Assist,
            new CornerMotion(Math.Clamp(RequestedSteering,-1,1),Steering,LateralG,LongitudinalG),
            AutoDrive?new LineConditions(Order,PlannedPace()+LearnedPace,TyreGripFactor):null);
    }

    internal void UseDemonstration(int knot,CornerLesson lesson,bool privateTrial=false)
    {
        if (IsPractice || !CornerPractice.CanStart(_layout,knot)) return;
        if (lesson.Active && (lesson.Faster || lesson.ExitVerified || lesson.Linked?.Verified==true ||
                privateTrial && (lesson.ExitCandidate || lesson.Proposal!=null)) &&
            lesson.Human!.Valid(_traceLimit) && lesson.Reference!.Valid(_traceLimit))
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
                // Learn the location and strength of pedal changes, never replay
                // raw commands. The normal braking, grip and heat limits still apply.
                float hint=advantage*.25f;
                if((lesson.TestingPedals || lesson.Linked is {Verified:true,PedalGain:>.01f}) &&
                    human.Pedals is {Assist:DriveAssist.Off} player && lesson.Reference.Pedals is {} ai)
                {
                    float throttle=Smooth(player.Throttle)-Smooth(ai.Throttle);
                    float brake=Smooth(player.Brake)-Smooth(ai.Brake);
                    float correction=.012f*throttle-.018f*brake;
                    if(player.Motion is {} demonstrated && ai.Motion is {} simulated)
                    {
                        var p=demonstrated[j].Toward(demonstrated[j+1],t);
                        var a=simulated[j].Toward(simulated[j+1],t);
                        // Only compare loading in the same bend direction. More
                        // lock under braking suggests easing in. A straighter,
                        // accelerating exit can justify earlier pickup.
                        if(p.Steering*a.Steering>=0 && p.LateralG*a.LateralG>=0)
                        {
                            float freed=Math.Abs(a.Steering)-Math.Abs(p.Steering);
                            float accel=p.LongitudinalG-a.LongitudinalG;
                            if(freed*accel>0) correction+=Math.Clamp(.012f*freed,-.004f,.004f);
                        }
                    }
                    hint+=Math.Clamp(correction,-.018f,.012f);
                }
                _paceHints[i]+=w*Math.Clamp(hint,-.035f,.018f);
            }
        }
        for(int i=0;i<n;i++)
        {
            if (weight[i]<=0) continue;
            var right=SurfaceMap.Right(road[i].Tangent);
            float original=V.Dot(line[i]-road[i].Position,right);
            float move=Math.Clamp(sum[i]/weight[i]-original,-2,2);
            float limit=LineLimit(i);
            line[i]=road[i].Position+right*Math.Clamp(original+move*.55f*Math.Min(1,weight[i]),-limit,limit);
            _paceHints[i]/=Math.Max(1,weight[i]);
        }
        _paceHints[n]=_paceHints[0];
        line[n]=line[0];
    }
}
