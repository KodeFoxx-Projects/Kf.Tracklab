using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace TrackLab;

public partial class Studio
{
    TurnGate[] reviewTurns=[];
    int humanSource,aiSource,turnIndex;
    TurnReview[] reviews=[];
    Vector2[] turnLeft=[],turnRight=[],turnHuman=[],turnAI=[];
    readonly record struct Passage(float Time,float Minimum,float Exit,Vector2 Position,
        float EntryIndex,float ExitIndex,float? ThroughTime,bool LimitsUnknown,bool ExitLimitsUnknown);
    readonly record struct TurnReview(int Number,Passage? Human,Passage? AI)
    {
        internal float? Gain=>AI?.Time-Human?.Time;
        internal float? ThroughGain=>AI?.ThroughTime-Human?.ThroughTime;
        internal Vector2 Position=>(Human??AI)!.Value.Position;
    }

    static TurnGate[] Gates(Layout course)
    {
        if(course.Length<=0) return [];
        return course.Road.DistinctBy(p=>p.Segment).Where(p=>course.TurnNumber(p.Segment)>0)
            .Select(p=>new TurnGate(course.TurnNumber(p.Segment),(p.Distance-course.StartDistance+course.Length)%course.Length,
                LineCoach.Reach(course,p.Segment),p.Segment)).OrderBy(t=>t.Apex).ToArray();
    }

    // Older runs have no gate snapshot. A matching name alone is unsafe
    // because changing the layout can move every turn.
    static RunInfo ReviewCourse(RunInfo info,Circuit current)
    {
        if(info.Turns!=null && info.Turns.All(t=>t.Knot>=0) && info.Centreline!=null && info.Width>0) return info;
        int id=Array.IndexOf(CarNames,info.Car);
        if(id<0 || string.IsNullOrEmpty(info.Layout)) return info;
        var car=(CarClass)id;
        foreach(var circuit in Examples.All().Prepend(current))
        {
            if(!circuit.Closed) continue;
            var course=Geometry.Build(circuit);
            if(info.Layout.Split('-')[0]==LapRecords.Key(circuit,course,car))
                return info with { Turns=Gates(course),Length=course.Length,Width=circuit.Width,
                    Sectors=info.Sectors??new RaceLine(circuit,course).Sectors,Centreline=CoursePoints(course) };
        }
        return info;
    }

    // Previous previews used the one-based editor handle as the spoken turn.
    // Translate only in memory and only when we recovered matching geometry.
    static string ReviewTurnLabels(string text,TurnGate[] turns) =>
        System.Text.RegularExpressions.Regex.Replace(text,@"\b(Turn |T)([0-9]{1,5})\b",match=>
        {
            int point=int.Parse(match.Groups[2].Value);
            int number=Array.Find(turns,t=>t.Knot==point-1).Number;
            return number>0 ? match.Groups[1].Value+number : "Point "+point;
        });

    // Compare the same two gates at 10 Hz. Never bridge a missing batch,
    // timing line, handoff, backwards section or jump in projected distance.
    // These are estimates for review, independent of the 120 Hz AI approval.
    static Passage? MeasureTurn(HistoryPass? pass,TurnGate gate) =>
        pass==null?null:MeasureTurn(pass.Trace.Span,gate,pass.Timed);

    static Passage? MeasureTurn(ReadOnlySpan<TracePoint> points,TurnGate gate,bool? timed=null)
    {
        if(gate.Reach<=0) return null;
        float start=gate.Apex-gate.Reach,end=gate.Apex+gate.Reach;
        float entry=-1,minimum=float.MaxValue;
        bool known=true;
        bool Legal(in TracePoint p,float until)
        {
            if(!p.WithinTrackLimits.HasValue) known=false;
            return p.WithinTrackLimits!=false && p.Surface!="Pit" &&
                !(p.LimitAt is {} limit && limit>=start && limit<=until);
        }
        Vector2 centre=default;
        for(int i=1;i<points.Length;i++)
        {
            ref readonly var a=ref points[i-1];
            ref readonly var b=ref points[i];
            float step=b.Metres-a.Metres;
            if(!Connected(a,b))
            {
                if(entry>=0) return null;
                continue;
            }
            if(entry<0)
            {
                if(a.Metres>start || b.Metres<start) continue;
                float t=(start-a.Metres)/step;
                entry=i-1+t;
                minimum=float.Lerp(a.Speed,b.Speed,t);
                if(!Legal(a,end)) return null;
            }
            if(!Legal(b,end)) return null;
            if(a.Metres<=gate.Apex && b.Metres>=gate.Apex)
                centre=new Vector2(a.X,a.Y).Lerp(new(b.X,b.Y),(gate.Apex-a.Metres)/step);
            if(b.Metres>=end)
            {
                float t=(end-a.Metres)/step,exit=float.Lerp(a.Speed,b.Speed,t);
                float finish=i-1+t;
                bool limitsUnknown=!known && timed!=true,exitLimitsUnknown=false;
                float? through=null;
                // Continue from the same entry, without combining a quick
                // exit with a different lap or the next driver's straight.
                float beyond=end+80;
                if(timed.HasValue && Legal(b,beyond))
                {
                    for(int j=i+1;j<points.Length;j++)
                    {
                        ref readonly var before=ref points[j-1];
                        ref readonly var after=ref points[j];
                        if(!Connected(before,after) || !Legal(after,beyond)) break;
                        if(after.Metres<beyond) continue;
                        float fraction=(beyond-before.Metres)/(after.Metres-before.Metres);
                        if(known || timed.Value) through=(j-1+fraction-entry)*.1f;
                        else exitLimitsUnknown=true;
                        break;
                    }
                }
                return new((finish-entry)*.1f,Math.Min(minimum,exit)*3.6f,exit*3.6f,centre,
                    entry,finish,through,limitsUnknown,exitLimitsUnknown);
            }
            minimum=Math.Min(minimum,b.Speed);
        }
        return null;
    }

    static string TurnSummary(TurnGate gate,TracePoint[] you,TracePoint[] ai)
    {
        if(MeasureTurn(you,gate) is not {} h || MeasureTurn(ai,gate) is not {} a)
            return $"T{gate.Number}   ·   Need two complete passes";
        float gain=a.Time-h.Time;
        string split=Math.Abs(gain)<.01f?"Even":$"{(gain>0?"You":"AI")} by {Math.Abs(gain):F2} s";
        int exit=(int)Math.Round(h.Exit)-(int)Math.Round(a.Exit);
        return $"T{gate.Number}   ·   {split} (est.)   ·   Your exit {exit:+0;-0;0} km/h";
    }

    void SelectPasses(HistoryPass[] human,HistoryPass[] ai)
    {
        humanPasses=human;
        aiPasses=ai;
        humanPass=HistoryPass.Initial(human);
        aiPass=HistoryPass.Initial(ai);
        ReviewPasses();
    }

    void ReviewPasses()
    {
        var human=humanPasses.ElementAtOrDefault(humanPass);
        var ai=aiPasses.ElementAtOrDefault(aiPass);
        reviews=reviewTurns.Select(t=>new TurnReview(t.Number,MeasureTurn(human,t),MeasureTurn(ai,t)))
            .Where(t=>t.Human!=null || t.AI!=null).ToArray();
        // Start on a shared turn with a visible difference. Still allow
        // stepping through turns covered by only one of the selected traces.
        turnIndex=0;
        for(int i=1;i<reviews.Length;i++)
            if(Math.Abs(reviews[i].Gain??0)>Math.Abs(reviews[turnIndex].Gain??0) ||
                reviews[turnIndex].Gain==null && reviews[i].Gain!=null) turnIndex=i;
        PrepareCornerPlot();
        FocusNote();
    }

    void SetReview(ReviewTab tab)
    {
        reviewTab=tab;
        if(tab is ReviewTab.Corners or ReviewTab.Lines) FocusNote();
        QueueRedraw();
    }

    void FocusNote()
    {
        if(detail==null || reviews.Length==0 || reviewTab==ReviewTab.Graphs) return;
        FocusTurnNote(reviews[turnIndex].Number);
    }

    void FocusTurnNote(int number)
    {
        if(detail==null) return;
        string prefix=$"Turn {number} ·";
        int note=Array.FindLastIndex(detail.Briefings,n=>n.StartsWith(prefix,StringComparison.Ordinal) ||
            n.Contains(" · "+prefix,StringComparison.Ordinal));
        if(note>=0) briefIndex=note;
    }

    void SelectTurn(int index)
    {
        if(reviews.Length==0) return;
        turnIndex=(index+reviews.Length)%reviews.Length;
        PrepareCornerPlot();
        FocusNote();
        QueueRedraw();
    }

    bool CompatibleRun(int index) => detail!=null && runHistory[index].Layout==detail.Info.Layout &&
        runHistory[index].Car==detail.Info.Car && !string.IsNullOrEmpty(detail.Info.Layout);

    // Change one source at a time, keeping the other driver's selection.
    // Read one run on demand instead of retaining 60 full traces in memory.
    async void NextSource(bool ai)
    {
        if(loadingHistory || detail==null || telemetry==null || historyRead==null) return;
        var token=historyRead.Token;
        loadingHistory=true;
        int index=ai?aiSource:humanSource;
        for(int i=1;i<runHistory.Length;i++)
        {
            int next=(index+i)%runHistory.Length;
            if(!CompatibleRun(next)) continue;
            var run=next==runIndex?detail:await telemetry.Load(runHistory[next],token);
            if(!HistoryActive(token)) return;
            var pair=await Task.Run(()=>HistoryPass.Read(run));
            if(!HistoryActive(token)) return;
            var passes=ai?pair.ai:pair.human;
            if(passes.Length==0 && next!=runIndex) continue;
            if(ai) { aiPasses=passes; aiPass=HistoryPass.Initial(passes); aiSource=next; }
            else { humanPasses=passes; humanPass=HistoryPass.Initial(passes); humanSource=next; }
            ReviewPasses();
            loadingHistory=false;
            QueueRedraw();
            return;
        }
        loadingHistory=false;
        Notify(ai?"No other AI trace for this layout and car":"No other human trace for this layout and car");
        QueueRedraw();
    }

    // Clip only the continuous samples measured between the two turn gates.
    // Including an entire lap here can draw the return side of a hairpin.
    static Vector2[] CornerPath(Vector2[] path,Passage? pass)
    {
        if(pass is not {} p) return [];
        Vector2 At(float i)
        {
            int j=Math.Min((int)i,path.Length-2);
            return path[j].Lerp(path[j+1],i-j);
        }
        int first=(int)p.EntryIndex+1,last=(int)MathF.Ceiling(p.ExitIndex)-1;
        var points=new Vector2[last-first+3];
        points[0]=At(p.EntryIndex);
        for(int i=first;i<=last;i++) points[i-first+1]=path[i];
        points[^1]=At(p.ExitIndex);
        return points;
    }

    void PrepareCornerPlot()
    {
        turnLeft=turnRight=turnHuman=turnAI=[];
        if(reviews.Length==0) return;
        var turn=reviews[turnIndex];
        if(turn.Human!=null) turnHuman=CornerPath(humanPasses[humanPass].Path,turn.Human);
        if(turn.AI!=null) turnAI=CornerPath(aiPasses[aiPass].Path,turn.AI);
        if(historyMap is not {Width:>0} map || map.RoadAt(0)==null) return;
        var gate=Array.Find(reviewTurns,t=>t.Number==turn.Number);
        const int steps=40;
        turnLeft=new Vector2[steps+1];
        turnRight=new Vector2[steps+1];
        for(int i=0;i<=steps;i++)
        {
            float d=gate.Apex+gate.Reach*(2f*i/steps-1);
            var centre=map.RoadAt(d)!.Value;
            var tangent=map.RoadAt(d+3)!.Value-map.RoadAt(d-3)!.Value;
            var half=tangent.Normalized().Orthogonal()*(map.Width*.5f);
            turnLeft[i]=centre-half;
            turnRight[i]=centre+half;
        }
    }

    void DrawCornerPlot(Rect2 area,TurnReview turn,Color human,Color ai)
    {
        var bounds=new Rect2(turn.Position,Vector2.Zero);
        void Include(Vector2[] points)
        {
            foreach(var p in points) bounds=bounds.Expand(p);
        }
        Include(turnLeft); Include(turnRight); Include(turnHuman); Include(turnAI);
        var fit=(area.Size-Vector2.One*20)/bounds.Size.Max(Vector2.One);
        float s=Math.Min(fit.X,fit.Y);
        var origin=area.GetCenter()-bounds.GetCenter()*s;
        DrawSetTransform(origin,0,Vector2.One*s);
        if(turnLeft.Length>0)
        {
            Color edge=new("617187");
            DrawPolyline(turnLeft,edge,1.5f/s,true);
            DrawPolyline(turnRight,edge,1.5f/s,true);
        }
        if(turnAI.Length>1) DrawPolyline(turnAI,ai,4/s,true);
        if(turnHuman.Length>1) DrawPolyline(turnHuman,human,2/s,true);
        DrawSetTransform(Vector2.Zero);
        if(turn.Human is {} h) Dot(origin+h.Position*s,6,human);
        if(turn.AI is {} a) { Dot(origin+a.Position*s,4,Dark); Dot(origin+a.Position*s,3,ai); }
    }

    void VerifyCornerReview(Action<bool,string> check)
    {
        check(historyMap is {Width:>0} && turnLeft.Length==turnRight.Length && turnLeft.Length>1 &&
            turnHuman.Length>1 && turnAI.Length>1 &&
            turnLeft.Zip(turnRight).All(pair=>Math.Abs(pair.First.DistanceTo(pair.Second)-historyMap.Width)<.01f),
            "saved layout width bounds both selected corner paths");
        TurnGate gate=new(2,90,32);
        TracePoint[] Samples(bool ai)=>Enumerable.Range(0,50).Select(i=>{
            float step=ai?6:5,exit=ai?4:8;
            float d=i*step>120?120+(i-120/step)*exit:i*step;
            return new TracePoint { Tick=i*12,AI=ai,Metres=d,X=d,Y=ai?2:-2,
                Speed=10*(d>120?exit:step),WithinTrackLimits=true };
        }).ToArray();
        var human=Samples(false);
        var review=new TurnReview(2,MeasureTurn(human,gate,false),MeasureTurn(Samples(true),gate,false));
        check(review.Gain<0 && review.ThroughGain>0,"exit speed reverses the lead after 80 m");
        var legacy=human.Select(p=>p with {WithinTrackLimits=null}).ToArray();
        check(MeasureTurn(legacy,gate,false) is {LimitsUnknown:true,ExitLimitsUnknown:true,ThroughTime:null} &&
            MeasureTurn(legacy,gate,true) is {LimitsUnknown:false,ExitLimitsUnknown:false,ThroughTime:not null} &&
            MeasureTurn(legacy[..30],gate,false) is {LimitsUnknown:true,ExitLimitsUnknown:false,ThroughTime:null},
            "distinguish unrecorded limits, a timed lap and a missing exit stretch");
        var path=CornerPath(human.Select(p=>new Vector2(p.X,p.Y)).ToArray(),review.Human);
        check(path.Length>2 && Math.Abs(path[0].X-58)<.001f && Math.Abs(path[^1].X-122)<.001f,
            "zoom clips the recorded line to matched entry and exit");
        foreach(var bad in new[]{human[20] with {Surface="Pit"},human[20] with {WithinTrackLimits=false},
            human[20] with {LimitAt=97},human[20] with {Metres=0},human[20] with {AI=true}})
        {
            var broken=Samples(false);
            broken[20]=bad;
            check(MeasureTurn(broken,gate,false)==null,"no split across pit, limits, lap seam or handoff");
        }
        foreach(var bad in new[]{human[30] with {LimitAt=165},human[30] with {AI=true},
            human[30] with {Tick=420},human[30] with {WithinTrackLimits=null}})
        {
            var broken=Samples(false);
            broken[30]=bad;
            check(MeasureTurn(broken,gate,false) is {ThroughTime:null},
                "an incomplete or unverified exit stretch keeps only the corner split");
        }
    }

    void DrawTurnReview(Rect2 area,Vector2 origin,float scale)
    {
        if(reviews.Length==0)
        {
            Center(reviewTurns.Length==0?"No saved turn positions for this layout":"No complete on-track turns in these traces",area,16,White);
            return;
        }
        float x=area.Position.X,y=area.Position.Y,r=area.End.X;
        var turn=reviews[turnIndex];
        Color human=new("FF993D"),ai=new("44DFFF"),muted=new("B4C4D0");
        foreach(var t in reviews)
        {
            var at=origin+t.Position*scale;
            Dot(at,5,new("101820"));
            Dot(at,3,t.Gain switch { >.01f=>human, < -.01f=>ai, _=>muted });
        }
        var chosen=origin+turn.Position*scale;
        DrawArc(chosen,9,0,Mathf.Tau,28,White,2,true);
        Button(new(x+12,y+10,38,32),"‹",()=>SelectTurn(turnIndex-1),hint:"Previous corner");
        Button(new(r-50,y+10,38,32),"›",()=>SelectTurn(turnIndex+1),hint:"Next corner");
        Label($"TURN {turn.Number}     /     {turnIndex+1} OF {reviews.Length}",x+228,y+26,14,White,bold,.5f);
        string Winner(float gain)=>Math.Abs(gain)<=.01f?"Within 0.01 s":
            $"{(gain>0?"You":"AI")} by {Math.Abs(gain):F2} s";
        Color Tint(float? delta)=>delta switch { >.01f=>human,< -.01f=>ai,_=>White };
        float middle=x+136;
        string message=turn.Gain is {} gain?Winner(gain):turn.Human==null?"No human split":"No AI split";
        if(turn.Gain!=null && (turn.Human?.LimitsUnknown==true || turn.AI?.LimitsUnknown==true))
            message="Est. "+message;
        Label(message,middle,y+66,21,Tint(turn.Gain),bold,.5f);
        Label("DRIVER",x+15,y+95,11,muted,bold);
        Label("TIME",x+124,y+95,11,muted,bold,1);
        Label("MIN km/h",x+189,y+95,11,muted,bold,1);
        Label("EXIT km/h",x+256,y+95,11,muted,bold,1);
        void Row(float row,Color tint,string name,Passage? p)
        {
            Label(name,x+15,row,15,tint,bold);
            Label(p==null?"—":$"{p.Value.Time:F2} s",x+124,row,15,White,bold,1);
            Label(p==null?"—":$"{p.Value.Minimum:F0}",x+189,row,15,White,bold,1);
            Label(p==null?"—":$"{p.Value.Exit:F0}",x+256,row,15,White,bold,1);
        }
        Row(y+119,human,"You",turn.Human);
        Row(y+143,ai,"AI",turn.AI);
        string takeaway="Choose another lap or run.";
        if(turn.Human is {} h && turn.AI is {} a)
        {
            int d=(int)Math.Round(h.Exit)-(int)Math.Round(a.Exit);
            takeaway=d==0?"Similar exit speeds":$"Your exit   {d:+0;-0} km/h vs AI";
        }
        Label(takeaway,middle,y+170,14,muted,medium,.5f,252);
        if(turn.ThroughGain is {} through)
            Label($"80 m past exit   ·   {Winner(through)}",middle,y+195,13,Tint(through),bold,.5f,252);
        else if(turn.Human is {} you && turn.AI is {} opponent)
        {
            bool missing=(you.ThroughTime==null && !you.ExitLimitsUnknown) ||
                (opponent.ThroughTime==null && !opponent.ExitLimitsUnknown);
            Label(missing?"No clean shared 80 m trace":"80 m · Track limits unrecorded",
                middle,y+195,13,muted,medium,.5f,252);
        }
        Line(x+271,y+51,x+271,y+204,GlassEdge);
        DrawCornerPlot(new(x+277,y+48,171,135),turn,human,ai);
        Label("Dots mark the apex",x+362,y+195,13,muted,medium,.5f);
    }
}
