using Godot;
using System;
using System.Linq;

namespace TrackLab;
public partial class Studio
{
    TraceMap? sessionMap,historyMap;

    static float[] CoursePoints(Layout course)
    {
        int count=Math.Clamp((int)Math.Ceiling(course.Length/8),128,512);
        var xy=new float[count*2];
        for(int i=0;i<count;i++)
        {
            float metres=(course.StartDistance+i*course.Length/count)%course.Length;
            var p=SurfaceMap.AtDistance(course.Road,metres);
            xy[2*i]=p.X;
            xy[2*i+1]=p.Y;
        }
        return xy;
    }

    // One distance cursor shared by both traces. The immutable route is
    // independent of who was driving and which parts of the lap they covered.
    sealed class TraceMap
    {
        internal readonly TurnGate[] Turns;
        internal readonly float[]? Sectors;
        internal readonly float Length;
        internal readonly float Width;
        readonly Vector2[] road;
        readonly Vector2 centre,extent;
        Vector2[] pixels=[];
        Rect2 bounds;
        float scale;
        public float Cursor {get;private set;}=-1;
        public bool Mouse {get;private set;}=true;
        public void FollowMouse()=>Mouse=true;
        public bool ShowIncident {get;private set;}
        public bool ShowLesson {get;private set;}
        public float LessonIndex=CornerPass.Steps*.5f;
        public void ResetCursor(){Cursor=-1;Mouse=true;ShowIncident=ShowLesson=false;LessonIndex=CornerPass.Steps*.5f;}
        public void Scrub(float travel)
        {
            Mouse=false;
            if(ShowLesson) LessonIndex=Math.Clamp(LessonIndex+travel*CornerPass.Steps,0,CornerPass.Steps);
            else Inspect((Cursor<0 && travel<0?Length:Math.Max(Cursor,0))+travel*Length);
        }
        public void ToggleIncident(float metres)
        {
            ShowIncident=!ShowIncident;
            Mouse=false;
            Cursor=ShowIncident?metres:-1;
        }
        public void NextLesson(LineCoach coach,int direction=1)
        {
            int first=NextTurn(direction);
            for(int i=0;i<Turns.Length;i++)
            {
                var gate=Turns[(first+i*direction+Turns.Length)%Turns.Length];
                if(!Reviewable(coach.Lesson(gate.Knot))) continue;
                OpenLesson(gate);
                return;
            }
        }
        public void OpenLesson(TurnGate gate)
        {
            ShowIncident=Mouse=false;
            ShowLesson=true;
            LessonIndex=CornerPass.Steps*.5f;
            Inspect(gate.Apex);
        }
        public string Summary {get;set;}="";
        public void Inspect(float metres)=>Cursor=Math.Clamp(metres,0,Length);
        int NextTurn(int direction)
        {
            int k=direction>0?Array.FindIndex(Turns,t=>t.Apex>Cursor+.01f):
                Array.FindLastIndex(Turns,t=>t.Apex<Cursor-.01f);
            return k<0?(direction>0?0:Turns.Length-1):k;
        }
        public void Step(int direction,LineCoach? coach=null)
        {
            if(ShowLesson && coach!=null) { NextLesson(coach,direction); return; }
            if(Turns.Length==0) return;
            Mouse=false;
            Inspect(Turns[NextTurn(direction)].Apex);
        }
        // Share geometry while keeping pause lessons, history and A/B cursors independent.
        public TraceMap(TraceMap source)
        {
            road=source.road;
            centre=source.centre;
            extent=source.extent;
            Length=source.Length;
            Width=source.Width;
            Turns=source.Turns;
            Sectors=source.Sectors;
            Cursor=source.Cursor;
        }
        public TraceMap(RunInfo info,TracePoint[]? samples=null)
        {
            var xy=info.Centreline;
            int n=xy is {Length:>=6 and <=1024} && xy.Length%2==0 && Array.TrueForAll(xy,float.IsFinite)?xy.Length/2:0;
            road=n==0?[]:new Vector2[n+1];
            for(int i=0;i<n;i++) road[i]=new(xy![i*2],xy[i*2+1]);
            if(n!=0) road[n]=road[0];
            float longest=1;
            Vector2 min=new(float.MaxValue,float.MaxValue),max=-min;
            void Include(Vector2 v)
            {
                min=min.Min(v); max=max.Max(v);
            }
            foreach(var p in road) Include(p);
            if(n==0 && samples!=null) foreach(ref readonly var p in samples.AsSpan())
            {
                if(!float.IsFinite(p.X+p.Y+p.Metres)) continue;
                Include(new(p.X,p.Y));
                longest=Math.Max(longest,p.Metres);
            }
            Length=info.Length>0 && float.IsFinite(info.Length)?info.Length:longest;
            Width=info.Width is >0 and <=100 ? info.Width : 0;
            Turns=(info.Turns??[]).Where(t=>t.Apex>=0 && t.Apex<Length && t.Number>0).OrderBy(t=>t.Apex).ToArray();
            Sectors=info.Sectors;
            centre=(min+max)*.5f;
            extent=(max-min).Max(Vector2.One);
        }
        internal Vector2 Project(Vector2 p)=>bounds.GetCenter()+(p-centre)*scale;
        internal Vector2[] Fit(Rect2 rect)
        {
            if(bounds==rect) return pixels;
            bounds=rect;
            scale=Math.Min((rect.Size.X-24)/extent.X,(rect.Size.Y-22)/extent.Y);
            return pixels=Array.ConvertAll(road,Project);
        }
        internal Vector2? At(float metres)=>Interpolate(pixels,metres);
        internal Vector2? RoadAt(float metres)=>Interpolate(road,metres);
        Vector2? Interpolate(Vector2[] points,float metres)
        {
            if(points.Length<2) return null;
            float u=Math.Clamp(metres/Length,0,1)*(points.Length-1);
            int i=Math.Min(points.Length-2,(int)u);
            return points[i].Lerp(points[i+1],u-i);
        }
        internal void InspectMap(Vector2 mouse,TracePoint[] you,TracePoint[] ai)
        {
            float closest=18*18;
            void Segment(Vector2 a,Vector2 b,float start,float end)
            {
                var v=b-a;
                float t=Math.Clamp((mouse-a).Dot(v)/Math.Max(v.LengthSquared(),.00001f),0,1);
                float d=mouse.DistanceSquaredTo(a+v*t);
                if(d>=closest) return;
                closest=d;
                Inspect(float.Lerp(start,end,t));
            }
            int n=pixels.Length-1;
            for(int i=0;i<n;i++) Segment(pixels[i],pixels[i+1],i*Length/n,(i+1)*Length/n);
            if(n>0) return;
            // Old, subsequently edited custom layout. Use only its recorded paths.
            void Scan(TracePoint[] trace)
            {
                for(int i=1;i<trace.Length;i++)
                {
                    ref readonly var a=ref trace[i-1];
                    ref readonly var b=ref trace[i];
                    if(Connected(a,b)) Segment(Project(new(a.X,a.Y)),Project(new(b.X,b.Y)),a.Metres,b.Metres);
                }
            }
            Scan(you); Scan(ai);
        }
        public TurnGate? TurnAt(float metres)
        {
            TurnGate? selected=null;
            float closest=float.MaxValue;
            foreach(var t in Turns)
            {
                float distance=Math.Abs(MathF.IEEERemainder(t.Apex-metres,Length));
                if(distance>t.Reach || distance>=closest) continue;
                closest=distance; selected=t;
            }
            return selected;
        }
    }

    static bool Connected(in TracePoint a,in TracePoint b)=>LapPlot.Connected(a,b);

    // Interpolate rather than snapping one driver to a different distance.
    // Always return a gap outside the actual recorded interval.
    static TracePoint? AtMetres(TracePoint[] trace,float metres)
    {
        for(int i=0;i<trace.Length;i++)
        {
            ref readonly var p=ref trace[i];
            if(p.Metres==metres) return p;
            if(i==0 || p.Metres<metres) continue;
            ref readonly var a=ref trace[i-1];
            if(a.Metres>metres || !Connected(a,p)) continue;
            return HistoryChart.Interpolate(a,p,metres);
        }
        return null;
    }

    void TurnTicks(TraceMap course,float left,float top,float width,float height,float span,int selected,int size=10)
    {
        // A chicane can span less than a label. Group adjacent numbers
        // but keep each tick and highlight the selected apex individually.
        var turns=course.Turns;
        float Position(int index)=>left+turns[index].Apex/span*width;
        float last=left-3;
        for(int i=0;i<turns.Length;)
        {
            if(turns[i].Apex>span) break;
            int first=i;
            bool highlight=false;
            do
            {
                float px=Position(i);
                bool active=turns[i].Number==selected;
                highlight|=active;
                Line(px,top+15,px,top+height,active?new Color(Soft,.5f):new Color(Soft,.11f));
                Line(px,top+13,px,top+18,active?White:Soft,active?2:1);
                ++i;
            }
            while(i<turns.Length && turns[i].Apex<=span && turns[i].Number==turns[i-1].Number+1 &&
                Position(i)-Position(i-1)<2.3f*size);
            string text="T"+turns[first].Number+(i>first+1?"–"+turns[i-1].Number:"");
            float half=Measure(text,size,bold)*.5f;
            float label=Math.Clamp((Position(first)+Position(i-1))*.5f,left+half,left+width-half);
            if(label-half<last+3) continue;
            Label(text,label,top+7,size,highlight?White:Soft,bold,.5f);
            last=label+half;
        }
    }

    void ScrubTelemetry(float axis,float dt)
    {
        if(controllerOpen || ConfirmingRecovery || confirmExit || mixOpen || deskOpen || drag!=Drag.None || Math.Abs(axis)<=.2f) return;
        // A small deflection makes metre-scale corrections possible on a long lap.
        float strength=(Math.Abs(axis)-.2f)/.8f;
        if(lapScreen)
        {
            if(!LapListOnly) LapMap.Scrub(MathF.CopySign(strength*strength*dt*.24f,axis));
            usingPad=true;
            QueueRedraw();
            return;
        }
        if(dialog==Dialog.Telemetry && reviewTab==ReviewTab.Graphs && !loadingHistory)
        {
            if(historyChart is { Samples.Length:>1 } chart)
            {
                MoveHistoryGraph(MathF.CopySign(strength*strength*dt*chart.Samples.Length*.24f,axis));
                usingPad=true;
            }
            return;
        }
        var course=dialog==Dialog.Telemetry && reviewTab==ReviewTab.Times && !loadingHistory ? historyMap :
            dialog==Dialog.None && view==View.Race && racePaused && !pauseHelp && !pitPanel && weatherChoice<0 && practice==null ? sessionMap : null;
        if(course==null) return;
        course.Scrub(MathF.CopySign(strength*strength*dt*(course.ShowLesson?.8f:.24f),axis));
        usingPad=true;
        QueueRedraw();
    }

    static bool Reviewable(CornerLesson? lesson)=>lesson?.Human!=null || lesson?.ManualBest!=null;
    static (string label,int winner) LessonWinner(CornerLesson lesson)
    {
        if((lesson.Human??lesson.ManualBest) is not {} you || lesson.Reference is not {} ai) return ("Waiting for a comparison",0);
        // Compare the same rounded thousandths shown in the saved pass labels.
        long ms=(long)Math.Round(ai.Seconds*1000d)-(long)Math.Round(you.Seconds*1000d);
        string split=ms==0?"Even split":$"{(ms>0?"You":"AI")} faster by {Math.Abs(ms)/1000f:F3} s";
        int exit=(int)Math.Round(you.Exit*3.6f)-(int)Math.Round(ai.Exit*3.6f);
        string pace=exit==0?"Equal exit speed":$"{(exit>0?"You":"AI")} +{Math.Abs(exit)} km/h at exit";
        return ($"{split}   ·   {pace}",Math.Sign(ms));
    }

    // Reconstruct the coach's 21 distance gates on the current layout. A
    // lesson is a comparison of saved paths, not the AI's blended target.
    static (Vector2 centre,Vector2 normal) LessonGate(Layout layout,TurnGate gate,int sample)
    {
        float d=(layout.StartDistance+gate.Apex+gate.Reach*(2f*sample/CornerPass.Steps-1)+layout.Length)%layout.Length;
        var path=layout.Road;
        int i=SurfaceMap.Interval(path,d);
        var a=path[i]; var b=path[i+1];
        float f=Math.Clamp((d-a.Distance)/Math.Max(.0001f,b.Distance-a.Distance),0,1);
        var tangent=System.Numerics.Vector2.Lerp(a.Tangent,b.Tangent,f);
        var point=System.Numerics.Vector2.Lerp(a.Position,b.Position,f);
        return (new(point.X,point.Y),new Vector2(-tangent.Y,tangent.X).Normalized());
    }

    void LessonTrace(TraceMap course,TurnGate gate,CornerLesson lesson,Rect2 graph,Rect2 map,Color human,Color ai)
    {
        float x=graph.Position.X,y=graph.Position.Y-39;
        Button(new(x,y,32,32),"‹",()=>course.Step(-1,coach),hint:"Previous lesson");
        Button(new(x+38,y,32,32),"›",()=>course.Step(1,coach),hint:"Next lesson");
        var (label,winner)=LessonWinner(lesson);
        Label($"T{gate.Number}   /   {label}",x+82,y+16,13,winner==0?Text:winner>0?human:ai,bold,0,map.End.X-x-228);
        Button(new(map.End.X-140,y,140,32),"Session traces",course.ResetCursor);
        var you=(lesson.Human??lesson.ManualBest)!;
        var other=lesson.Reference;
        const int steps=CornerPass.Steps;
        float zoom=Math.Clamp(graph.Size.X*.31f,128,165);
        Rect2 detail=new(graph.End.X-zoom,graph.Position.Y,zoom,graph.Size.Y);
        float width=graph.Size.X-zoom-60;
        float X(float i)=>x+30+width*i/steps;
        Line(detail.Position.X,detail.Position.Y+6,detail.Position.X,detail.End.Y-6,GlassEdge);
        // Fit the two road edges and both demonstrations with one scale.
        Vector2[] left=new Vector2[steps+1],right=new Vector2[steps+1],player=new Vector2[steps+1],robot=new Vector2[steps+1];
        Vector2 min=Vector2.Inf,max=-Vector2.Inf;
        for(int i=0;i<=steps;i++)
        {
            var (p,n)=LessonGate(layout,gate,i);
            left[i]=p-n*(track.Width*.5f);
            right[i]=p+n*(track.Width*.5f);
            player[i]=p+n*you.Offsets[i];
            robot[i]=other==null?player[i]:p+n*other.Offsets[i];
            min=min.Min(left[i]).Min(right[i]).Min(player[i]).Min(robot[i]);
            max=max.Max(left[i]).Max(right[i]).Max(player[i]).Max(robot[i]);
        }
        var scale=(detail.Size-Vector2.One*22)/(max-min).Max(Vector2.One);
        float closest=18*18;
        void Fit(Vector2[] line,bool interactive)
        {
            for(int i=0;i<=steps;i++)
            {
                line[i]=detail.GetCenter()+(line[i]-(min+max)*.5f)*Math.Min(scale.X,scale.Y);
                if(!interactive || !course.Mouse || !Hot(detail)) continue;
                float distance=pointer.DistanceSquaredTo(line[i]);
                if(distance<closest) { closest=distance; course.LessonIndex=i; }
            }
        }
        Fit(left,false); Fit(right,false); Fit(player,true); Fit(robot,other!=null);
        if(course.Mouse && Hot(graph) && !Hot(detail))
            course.LessonIndex=Math.Clamp((pointer.X-X(0))*steps/width,0,steps);
        int selected=(int)MathF.Round(course.LessonIndex);
        DrawPolyline(left,new Color("535f74"),1.5f,true);
        DrawPolyline(right,new Color("535f74"),1.5f,true);
        if(other!=null) DrawPolyline(robot,AiPaint,3,true);
        DrawPolyline(player,HumanPaint,1.8f,true);
        Dot(player[selected],6,HumanPaint);
        if(other!=null) { Dot(robot[selected],4,Dark); Dot(robot[selected],3,AiPaint); }
        var road=course.Fit(map);
        if(road.Length>1) DrawPolyline(road,new Color("535f74"),5,true);
        foreach(var turn in course.Turns)
        {
            if(course.At(turn.Apex) is not {} p) continue;
            var saved=coach?.Lesson(turn.Knot);
            if(saved==null || !Reviewable(saved)) continue;
            Dot(p,4,saved.Active?GoColor:saved.Pending?CoastColor:Soft);
        }
        float offset=gate.Reach*(2f*selected/steps-1);
        if(course.At((gate.Apex+offset+course.Length)%course.Length) is {} at)
            DrawArc(at,8,0,Mathf.Tau,32,White,2,true);
        Label("T"+gate.Number,map.Position.X+9,map.Position.Y+13,12,White,bold);
        float low=Math.Min(you.Speeds.Min(),other?.Speeds.Min()??float.MaxValue);
        float high=Math.Max(you.Speeds.Max(),other?.Speeds.Max()??0);
        float Y(float speed)=>graph.End.Y-11-(speed-low)*(graph.Size.Y-56)/Math.Max(2,high-low);
        for(int i=0;i<=steps;i+=steps/2)
        {
            float px=X(i);
            Line(px,y+78,px,graph.End.Y-6,GlassEdge);
            Label(i==0?"ENTRY":i==steps?"EXIT":"APEX",px,y+52,11,Soft,bold,.5f);
            Label($"{you.Speeds[i]*3.6f:0}",px-(other==null?0:14),y+68,12,HumanPaint,bold,.5f);
            if(other!=null) Label($"{other.Speeds[i]*3.6f:0}",px+14,y+68,12,AiPaint,bold,.5f);
        }
        Line(X(selected),y+78,X(selected),graph.End.Y-6,White);
        void Plot(CornerPass trace,Color tint,float radius)
        {
            for(int i=1;i<=steps;i++)
                Line(X(i-1),Y(trace.Speeds[i-1]),X(i),Y(trace.Speeds[i]),tint,2);
            Dot(new(X(selected),Y(trace.Speeds[selected])),radius,tint);
        }
        Plot(you,HumanPaint,5);
        if(other!=null) Plot(other,AiPaint,3);
        string Sample(CornerPass pass)=>$"{pass.Seconds:F3} s   ·   {pass.Speeds[selected]*3.6f:0} km/h";
        Label("You   "+Sample(you),x,graph.End.Y+14,13,human,bold);
        string source=lesson.Simulated?"Simulated AI":"Recorded AI";
        Label(other==null?"Awaiting AI reference":source+"   "+Sample(other),
            x+(map.End.X-x)*.47f,graph.End.Y+14,13,ai,bold);
        string state=lesson.Pending?"PENDING":lesson.Active
            ? lesson.Regressions==1?"AI RETRYING":"ACTIVE LINE"
            : lesson.Regressions>=2?"AI REVERTED":"AI KEPT LINE";
        string location=selected==steps/2?"Apex":$"{Math.Abs(offset):0} m {(offset<0?"before":"after")} apex";
        string hint=usingPad?"Right stick":"Hover";
        course.Summary=$"{state}   ·   {location}   ·   {hint} to scrub";
    }

    void DrawMemory(TraceMap course,Rect2 graph,Rect2 map,float y)
    {
        float x=graph.Position.X,left=x+14,width=graph.Size.X-28,top=graph.Position.Y;
        var road=course.Fit(map);
        if(course.Mouse && Hot(graph)) course.Inspect((pointer.X-left)/width*course.Length);
        if(course.Mouse && Hot(map)) course.InspectMap(pointer,[],[]);
        bool turns=course.Turns.Length>0;
        Button(new(x,y,32,32),"‹",turns?()=>course.Step(-1):null,hint:"Previous turn");
        Button(new(x+38,y,32,32),"›",turns?()=>course.Step(1):null,hint:"Next turn");
        float cursor=course.Cursor<0?race.Progress:course.Cursor;
        var turn=course.TurnAt(cursor);
        var here=race.LearningAt(cursor);
        string title=(turn is {} t?$"T{t.Number}   ·   ":"")+$"{cursor:0} m";
        Label(title,x+82,y+16,14,Text,bold);
        Label(here.Familiarity==0?"No AI pass here yet":$"{here.Familiarity:P0} familiar    ·    Target adjustment {PacePercent(here.Adjustment)}",
            left,top+18,15,Text,bold);
        Label(here.Slide?"Recent slide · check the approach":here.Overrun?"Recent overshoot · review braking":
            here.Familiarity==0?"A clean AI pass builds experience here.":
            here.Adjustment>=HotLap.PaceCeiling?"At the pace limit · try a different line":
            here.Adjustment<0?"Below baseline · review entry speed":"Adjustment is relative to the speed plan.",
            left,top+39,13,Dim);
        // Fixed display work even on an exceptionally long custom circuit.
        const int strips=160;
        Color slow=new("ffae52"),unseen=new("526176");
        for(int i=0;i<strips;i++)
        {
            var sample=race.LearningAt(course.Length*(i+.5f)/strips);
            Color tint=sample.Familiarity==0?unseen:sample.Adjustment<0?slow:AiPaint;
            float start=left+width*i/strips;
            float height=4+sample.Familiarity*28;
            Line(start,top+89,start,top+89-height,tint,width/strips+.3f);
        }
        float mark=left+width*cursor/course.Length;
        Line(mark,top+54,mark,top+94,White,2);
        Label("Height = familiarity",left,top+107,12,Text);
        Label("Below plan",left+137,top+107,12,slow);
        Label("At or above",left+226,top+107,12,AiPaint);
        Label("Unseen",left+318,top+107,12,Dim);
        if(road.Length>1) DrawPolyline(road,new Color("535f74"),4,true);
        foreach(var gate in course.Turns)
        {
            var sample=race.LearningAt(gate.Apex);
            if(course.At(gate.Apex) is {} p)
                Dot(p,3,sample.Familiarity==0?unseen:sample.Adjustment<0?slow:AiPaint);
        }
        if(course.At(cursor) is {} point) Dot(point,5,White);
        course.Summary=changingWeather?"Changing weather · this run only":
            race.LoadedPace?"Started with saved pace for this layout and setup":"Started fresh for this layout and setup";
    }

    void LinkedTelemetry(SessionComparison data,TraceMap? course,float x,float y,float right,bool history,Color human,Color ai)
    {
        float w=right-x,h=history?91:123;
        float mapW=Math.Clamp(w*.26f,162,210);
        var graph=new Rect2(x,y+39,w-mapW-8,h);
        var map=new Rect2(right-mapW,y+39,mapW,h);
        Color bg=new("0d1320");
        Box(graph,bg,7); Box(map,bg,7);
        if(course!=null) course.Summary="";
        if(!history && course is {ShowLesson:true} && course.TurnAt(course.Cursor) is {} selected &&
            coach?.Lesson(selected.Knot) is {} lesson && Reviewable(lesson))
        {
            LessonTrace(course,selected,lesson,graph,map,human,ai);
            return;
        }
        bool live=!history && course!=null;
        if(live)
            Choice(new(right-336,y,336,32),["Speed","Throttle","Brake","AI memory"],comparisonChannel,i=>comparisonChannel=i);
        else
            Choice(new(right-244,y,244,32),["Speed","Throttle","Brake"],comparisonChannel==3?0:comparisonChannel,i=>comparisonChannel=i);
        if(live && comparisonChannel==3)
        {
            DrawMemory(course!,graph,map,y);
            return;
        }
        int channel=comparisonChannel==3?0:comparisonChannel;
        bool available=course!=null && data.LimitAt is >=0 && data.LimitAt<course.Length && data.Incident.Trace.Length>=2;
        if(course==null || !available && data.You.Trace.Length<2 && data.AI.Trace.Length<2)
        {
            Label("TELEMETRY",x,y+16,12,Dim,bold);
            Center(!history && runId.Length==0?"Telemetry recording is off":"No recorded samples yet",graph,14,Soft);
            if(course!=null && course.Fit(map) is {Length:>1} outline) DrawPolyline(outline,Soft,2,true);
            return;
        }
        float gx=x+34,gw=graph.Size.X-46,baseY=graph.End.Y-10,gh=h-32;
        bool reviewing=available && course.ShowIncident;
        bool aiIncident=available && data.Incident.Trace[0].AI;
        var you=reviewing && !aiIncident?data.Incident:data.You;
        var robot=reviewing && aiIncident?data.Incident:data.AI;
        if(available)
        {
            float at=data.LimitAt!.Value;
            Button(new(right-(live?478:386),y,134,32),reviewing?"Back to best":$"Limits  ·  L{data.Incident.TraceLap}",
                ()=>course.ToggleIncident(at),hint:reviewing?"Return to the selected best traces":
                    $"Show the last lap lost to track limits at {at:0.0} m");
        }
        var road=course.Fit(map);
        if(course.Mouse && Hot(graph)) course.Inspect((pointer.X-gx)/gw*course.Length);
        if(course.Mouse && Hot(map)) course.InspectMap(pointer,you.Trace,robot.Trace);
        float cursor=course.Cursor;
        var turn=cursor>=0?course.TurnAt(cursor):null;
        float px=gx+gw*cursor/course.Length;
        bool canStep=course.Turns.Length>0;
        Button(new(x,y,32,32),"‹",canStep?()=>course.Step(-1):null,hint:"Previous turn");
        Button(new(x+38,y,32,32),"›",canStep?()=>course.Step(1):null,hint:"Next turn");
        string title=cursor<0?(usingPad?"Right stick · Scrub":available?"Explore graph or map":"Hover over the graph or map"):
            (turn is {} t?$"T{t.Number}   ·   ":"")+$"{cursor:0} m";
        Label(title,x+82,y+16,13,Text,bold,0,w-(available?476:334)-(live?92:0));
        if(reviewing) course.Summary=$"{(aiIncident?"AI":"You")}   ·   All tyres outside at {data.LimitAt:0.0} m   ·   L{data.Incident.TraceLap}";
        else if(turn is {} gate) course.Summary=TurnSummary(gate,you.Trace,robot.Trace);
        float scale=channel==0?Math.Max(50,MathF.Ceiling(Math.Max(you.TopSpeed,robot.TopSpeed)*3.6f/50)*50):100;
        for(int i=0;i<3;i++)
        {
            float row=baseY-i*.5f*gh;
            Line(gx,row,gx+gw,row,GlassEdge);
            Label(Number(scale*i/2,"0"),gx-6,row,10,Soft,medium,1);
        }
        Label(channel==0?"km/h":"%",gx-5,graph.Position.Y+9,10,Soft,bold,1);
        TurnTicks(course,gx,graph.Position.Y+1,gw,h-11,course.Length,turn?.Number??0);
        if(course.Sectors is {Length:2} gates && gates[0]>0 && gates[1]>gates[0] && gates[1]<course.Length)
        {
            for(int i=0;i<3;i++)
            {
                float begin=gx+(i==0?0:gw*gates[i-1]/course.Length);
                float end=gx+(i==2?gw:gw*gates[i]/course.Length);
                if(i>0) Line(begin,baseY-gh,begin,baseY,new Color(Soft,.35f));
                Line(begin,baseY+5,end,baseY+5,SectorColours[i],2);
            }
        }
        if(road.Length>1)
        {
            DrawPolyline(road,new Color("535f74"),5,true);
            foreach(var gate in course.Turns)
                if(course.At(gate.Apex) is {} p) Dot(p,2,Soft);
            Dot(road[0],3,White);
        }
        float Read(in TracePoint p)=>channel switch {0=>p.Speed*3.6f,1=>p.Gas*100,_=>p.Brake*100};
        float Y(float value)=>baseY-gh*Math.Clamp(value/scale,0,1);
        void Plot(SessionComparison.Driver d,Color tint)
        {
            var trace=d.Trace;
            for(int i=1;i<trace.Length;i++)
            {
                ref readonly var a=ref trace[i-1];
                ref readonly var b=ref trace[i];
                if(!Connected(a,b)) continue;
                Line(gx+gw*a.Metres/course.Length,Y(Read(a)),gx+gw*b.Metres/course.Length,Y(Read(b)),tint,1.65f);
                if(road.Length==0) DrawLine(course.Project(new(a.X,a.Y)),course.Project(new(b.X,b.Y)),tint,2,true);
            }
        }
        Plot(robot,AiPaint);
        Plot(you,HumanPaint);
        if(reviewing)
        {
            float limit=data.LimitAt!.Value;
            float lx=gx+gw*limit/course.Length;
            Color alert=new("ff5864");
            Line(lx,baseY-gh,lx,baseY,alert,3);
            Dot(new(lx,baseY),4,alert);
            if(course.At(limit) is {} p) DrawArc(p,10,0,Mathf.Tau,32,alert,2,true);
        }
        if(cursor>=0)
        {
            Line(px,baseY-gh,px,baseY,White);
            if(course.At(cursor) is {} position) Dot(position,3,White);
            if(turn is {} corner)
            {
                float tx=map.Position.X+9;
                if(course.At(cursor) is {} near && near.X<tx+40 && near.Y<map.Position.Y+30)
                    tx=map.End.X-42;
                Label("T"+corner.Number,tx,map.Position.Y+13,12,White,bold);
            }
        }
        void Marker(SessionComparison.Driver d,bool manual,float left)
        {
            Color tint=manual?HumanPaint:AiPaint;
            float ly=graph.End.Y+14;
            string info=d.Trace.Length<2?"No trace":$"L{d.TraceLap}  "+(d==data.Incident?"limits":d.Partial?"partial":d.Best[0]>0?"best":"untimed");
            if(cursor>=0 && d.Trace.Length>=2)
            {
                if(AtMetres(d.Trace,cursor) is {} sample)
                {
                    float value=Read(sample);
                    info+="   ·   "+Number(value,"0")+(channel==0?" km/h":"%");
                    Vector2 car=course.Project(new(sample.X,sample.Y));
                    Vector2 dot=new(px,Y(value));
                    // Two concentric marks keep close cars visible at map scale.
                    Dot(car,manual?7.5f:4.7f,bg); Dot(car,manual?6.5f:3.6f,tint);
                    Dot(dot,manual?6:4,bg); Dot(dot,manual?5:3,tint);
                }
                else info+="   ·   No sample";
            }
            else if(d.Trace.Length>=2)
                info+="   ·   "+(channel==0?"Peak "+Number(d.TopSpeed*3.6f,"0")+" km/h":
                    "Avg "+Number(100*(channel==1?d.AverageGas:d.AverageBrake),"0")+"%");
            Label(manual?"You":"AI",left,ly,13,manual?human:ai,bold);
            Label(info,left+37,ly,12,Text,medium,0,w*.5f-42);
        }
        Marker(you,true,x);
        Marker(robot,false,x+w*.5f);
    }
}
