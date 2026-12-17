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
    readonly record struct Passage(float Time,float Minimum,float Exit,Vector2 Position);
    readonly record struct TurnReview(int Number,Passage? Human,Passage? AI)
    {
        internal float? Gain=>AI?.Time-Human?.Time;
        internal Vector2 Position=>(Human??AI)!.Value.Position;
    }

    static TurnGate[] Gates(Layout course)
    {
        if(course.Length<=0) return [];
        return course.Road.DistinctBy(p=>p.Segment).Where(p=>course.Radii[p.Segment]>0)
            .Select(p=>new TurnGate(p.Segment+1,(p.Distance-course.StartDistance+course.Length)%course.Length,
                LineCoach.Reach(course,p.Segment))).OrderBy(t=>t.Apex).ToArray();
    }

    // Older runs have no gate snapshot. A matching name alone is unsafe
    // because changing the layout can move every turn.
    static RunInfo ReviewCourse(RunInfo info,Circuit current)
    {
        if(info.Turns!=null && info.Centreline!=null) return info;
        if(!Enum.TryParse<CarClass>(info.Car,out var car) || string.IsNullOrEmpty(info.Layout)) return info;
        foreach(var circuit in Examples.All().Prepend(current))
        {
            if(!circuit.Closed) continue;
            var course=Geometry.Build(circuit);
            if(info.Layout.Split('-')[0]==LapRecords.Key(circuit,course,car))
                return info with { Turns=info.Turns??Gates(course),Length=course.Length,
                    Sectors=info.Sectors??new RaceLine(circuit,course).Sectors,Centreline=CoursePoints(course) };
        }
        return info;
    }

    // Compare the same two gates at 10 Hz. Never bridge a missing batch,
    // timing line, handoff, backwards section or jump in projected distance.
    // These are estimates for review, independent of the 120 Hz AI approval.
    static Passage? MeasureTurn(HistoryPass? pass,TurnGate gate) =>
        pass==null?null:MeasureTurn(pass.Trace.Span,gate);

    static Passage? MeasureTurn(ReadOnlySpan<TracePoint> points,TurnGate gate)
    {
        if(gate.Reach<=0) return null;
        float start=gate.Apex-gate.Reach,end=gate.Apex+gate.Reach;
        float entry=-1,minimum=float.MaxValue;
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
            }
            if(a.Metres<=gate.Apex && b.Metres>=gate.Apex)
                centre=new Vector2(a.X,a.Y).Lerp(new(b.X,b.Y),(gate.Apex-a.Metres)/step);
            if(b.Metres>=end)
            {
                float t=(end-a.Metres)/step,exit=float.Lerp(a.Speed,b.Speed,t);
                return new((i-1+t-entry)*.1f,Math.Min(minimum,exit)*3.6f,exit*3.6f,centre);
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
        int note=Array.FindLastIndex(detail.Briefings,n=>n.StartsWith(prefix,StringComparison.Ordinal));
        if(note>=0) briefIndex=note;
    }

    void SelectTurn(int index)
    {
        if(reviews.Length==0) return;
        turnIndex=(index+reviews.Length)%reviews.Length;
        FocusNote();
        QueueRedraw();
    }

    bool CompatibleRun(int index) => detail!=null && runHistory[index].Layout==detail.Info.Layout &&
        runHistory[index].Car==detail.Info.Car && !string.IsNullOrEmpty(detail.Info.Layout);

    // Change one source at a time, keeping the other driver's selection.
    // Read one run on demand instead of retaining 60 full traces in memory.
    async void NextSource(bool ai)
    {
        if(loadingHistory || detail==null || telemetry==null) return;
        int token=++historyToken;
        loadingHistory=true;
        int index=ai?aiSource:humanSource;
        for(int i=1;i<runHistory.Length;i++)
        {
            int next=(index+i)%runHistory.Length;
            if(!CompatibleRun(next)) continue;
            var run=next==runIndex?detail:await telemetry.Load(runHistory[next]);
            if(token!=historyToken || !IsInsideTree()) return;
            var pair=await Task.Run(()=>HistoryPass.Read(run));
            if(token!=historyToken || !IsInsideTree()) return;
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

    void DrawTurnReview(Rect2 area,Vector2 origin,float scale)
    {
        if(reviews.Length==0)
        {
            Center(reviewTurns.Length==0?"No saved turn positions for this layout":"No complete turns in these traces",area,16,White);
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
        string message=turn.Gain switch {
            null=>turn.Human==null?"Missing human trace":"Missing AI trace",
            >.01f=>$"You gained {turn.Gain:F2} s", < -.01f=>$"AI gained {-turn.Gain:F2} s", _=>"Within 0.01 s"
        };
        Label(message,x+228,y+66,24,turn.Gain switch { >.01f=>human,< -.01f=>ai,_=>White },bold,.5f);
        Label("DRIVER",x+22,y+104,12,muted,bold);
        Label("TIME",x+205,y+104,12,muted,bold,1);
        Label("MIN km/h",x+315,y+104,12,muted,bold,1);
        Label("EXIT km/h",r-22,y+104,12,muted,bold,1);
        void Row(float row,Color tint,string name,Passage? p)
        {
            Label(name,x+22,row,16,tint,bold);
            Label(p==null?"—":$"{p.Value.Time:F2} s",x+205,row,16,White,bold,1);
            Label(p==null?"—":$"{p.Value.Minimum:F0}",x+315,row,16,White,bold,1);
            Label(p==null?"—":$"{p.Value.Exit:F0}",r-22,row,16,White,bold,1);
        }
        Row(y+130,human,"You",turn.Human);
        Row(y+158,ai,"AI",turn.AI);
        string takeaway="Switch runs with ↻ or choose another lap.";
        if(turn.Human is {} h && turn.AI is {} a)
        {
            int d=(int)Math.Round(h.Exit)-(int)Math.Round(a.Exit);
            takeaway=d==0?"Both exits were within 1 km/h.":$"You exited {Math.Abs(d)} km/h {(d>0?"faster":"slower")} than the AI.";
        }
        Label(takeaway,x+228,y+194,15,muted,medium,.5f,422);
    }
}
