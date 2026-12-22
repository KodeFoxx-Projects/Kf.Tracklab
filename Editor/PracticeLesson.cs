using Godot;
using System;
using Pair = TrackLab.CornerPractice.Pair;

namespace TrackLab;

public partial class Studio
{
    int lessonCursor;
    LineChoice lessonChoice;
    string lessonQuestion="";
    bool ReviewingCorner => practice is {Finished:true,Lesson:not null} && view==View.Race &&
        !racePaused && !deskOpen && !mixOpen && !confirmExit && dialog==Dialog.None;

    void SelectLessonTurn(int direction)
    {
        if(!track.Closed || layout.Conflict!=null || layout.Pit.Length<2) return;
        int n=layout.Radii.Length;
        for(int i=1;i<=n;i++)
        {
            int knot=((Selected?selected:direction>0?-1:0)+direction*i+n)%n;
            if(!CornerPractice.CanStart(layout,knot)) continue;
            selected=knot;
            QueueRedraw();
            return;
        }
    }

    void StartGuidedCorner()
    {
        if(!track.Closed || layout.Conflict!=null || layout.Pit.Length<2)
        { Notify("Choose a clear closed circuit with a pit lane."); return; }
        if(!Selected || !CornerPractice.CanStart(layout,selected))
        {
            int i=0;
            while(i<layout.Radii.Length && !CornerPractice.CanStart(layout,i)) i++;
            if(i==layout.Radii.Length) { Notify("Round a corner before starting a lesson."); return; }
            selected=i;
        }
        bool tight=CornerPractice.VLineCandidate(layout,selected);
        bool linked=Array.Exists(CornerGroups.Find(layout),group=>group[0]==selected);
        lessonChoice=tight?LineChoice.VLine:linked?LineChoice.Compromise:LineChoice.LateApex;
        lessonQuestion=tight?"Can a tighter rotation buy earlier power on the straight?":
            linked?"Can giving up speed here set up the next turn?":
            layout.Radii[selected]>=100?"Can a later turn-in beat a smooth arc through this sweep?":
            "Which line gets you to the next gate first?";
        StartCornerPractice(true);
    }

    void StartLessonPass(bool manual)
    {
        if(practice?.Lesson is not {} pair) return;
        wantManual=manual && pair.Reference!=null;
        SetDrill(pair.Reference==null?LineChoice.Reference:lessonChoice);
    }

    void MoveLessonCursor(int step)
    {
        lessonCursor=Math.Clamp(lessonCursor+step,0,Pair.Steps);
        QueueRedraw();
    }

    void DrawGuidedDrive(CornerPractice p)
    {
        float x=Size.X/2-328;
        Glass(x,20,656,68,.93f,.8f);
        string title=p.Manual?p.Running?"Your turn":"Take control at the gate":
            p.Choice==LineChoice.Reference?"Watch A   /   Reference":"Watch B   /   "+LineNames[(int)p.Choice];
        Label($"T{layout.TurnNumber(p.Knot)}   ·   {title}",x+16,42,16,White,bold);
        string marker=p.Driven.Out!=null?"Track-out":p.Driven.Inside!=null && p.ApexTime>0?"Inside point":
            p.Driven.Turn!=null?"Turn-in":p.Driven.Brake!=null?"Braking":p.Driven.Lift!=null?"Lift":"Approach";
        Label($"{marker}    /    {race.Speed*3.6f:F0} km/h    ·    Private lesson",x+16,68,14,Soft);
        Button(new(x+412,36,100,36),"Retry   R",()=>SetDrill(p.Choice));
        Button(new(x+520,36,120,36),"Exit   Esc",EndSession);
        Dash(Size.X/2,Size.Y-92);
        DrawRadio(24,105);
    }

    static string LessonGap(float seconds)=>seconds.ToString("+0.000;-0.000;0.000")+" s";
    static string LessonMetres(float? metres)=>metres?.ToString("+0.0;-0.0;0.0")??"—";

    static string LessonAdvice(Pair.Pass a,Pair.Pass b)
    {
        if(b.Missed) return "B missed the inside target. Try A’s turn-in point and check the gap at the exit.";
        if(Math.Abs(a.Gate-b.Gate)>=.005f && (b.Finish-a.Finish)*Math.Sign(b.Gate-a.Gate)<.005f)
            return "The gate and finish disagree. Try both lines again through the next braking zone.";
        if(Math.Abs(a.Gate-b.Gate)<.005f) return "Under 5 ms at the gate. Try one change and repeat before choosing a line.";
        bool wins=b.Gate<a.Gate;
        if(b.Pickup>a.Pickup+1 && wins)
            return "B waited longer for power and led at the gate. Try that pickup point and check the exit speed.";
        if(b.Pickup<a.Pickup-1)
            return wins?"B picked up power earlier and gained by the gate. Try unwinding the steering on exit.":
                "B picked up power earlier but lost by the gate. Try waiting for A’s pickup point.";
        return wins?"B gained by the gate. Match its inside point and compare the exit speed on your next run.":
            "A reached the gate first. Try the reference path again and keep the car flowing through the turn.";
    }

    void DrawLessonReview(CornerPractice p,Pair pair)
    {
        var a=pair.Reference;
        var b=pair.Other;
        float x=(Size.X-920)/2,y=(Size.Y-556)/2;
        var panel=new Rect2(x,y,920,556);
        Box(new(Vector2.Zero,Size),new Color(Shade,.5f));
        FloatBox(panel,16);
        Box(panel,Panel,16);
        x+=20;
        if(example!=null) { DrawPracticeExample(example,x,y); return; }
        Label($"Turn {layout.TurnNumber(p.Knot)}    /    Compare lines",x,y+29,22,Text,bold);
        Label($"{CarNames[ClassId]}    ·    Dry    ·    Private lesson",x+880,y+29,14,Dim,bold,1);
        bool bad=!p.Valid || pair.Rejected;
        string cue=bad?"Attempt excluded. Retry from the same approach and stay inside track limits.":
            b!=null?LessonAdvice(a!,b):lessonQuestion+"   Watch line B or drive it yourself.";
        Label(cue,x,y+58,15,bad?Warning:Text,medium,0,880);
        if(a!=null)
        {
            DrawLessonGraphs(pair,new(x,y+81,318,174),new(x+334,y+81,546,174));
            Label("METRES FROM MIDPOINT",x,y+280,11,Dim,bold);
            string[] headings=["Brake / lift","Turn-in","Release","Inside","Min speed","Power","Track-out"];
            for(int i=0;i<headings.Length;i++)
                Label(headings[i],x+214+i*104,y+280,13,Dim,bold,.5f);
            void Row(Pair.Pass pass,string title,float at,Color color)
            {
                Label(title,x,at,14,color,bold,0,164);
                var m=pass.Marks;
                float?[] values=[m.Brake??m.Lift,m.Turn,pass.Release,m.Inside?.Metres,pass.Minimum,pass.Pickup,m.Out?.Metres];
                for(int i=0;i<values.Length;i++)
                {
                    string suffix=i==0 && m.Brake==null && m.Lift!=null?" L":i==3 && pass.Missed?" miss":"";
                    Label(LessonMetres(values[i])+suffix,x+214+i*104,at,14,color,medium,.5f);
                }
            }
            Row(a,"A   /   Reference",y+308,LapColor(true));
            if(b!=null) Row(b,"B   /   "+(b.Manual?"You":LineNames[(int)b.Line]),y+332,LapColor(false));
            string gate=pair.Short?"Shared gate":"Exit +80 m";
            if(b!=null)
            {
                string lead=pair.LeadChange is {} change?LessonMetres(change)+" m":"none";
                Label($"B − A    /    Exit   {LessonGap(b.Exit-a.Exit)}      {gate}   {LessonGap(b.Gate-a.Gate)}      "+
                    $"Finish   {LessonGap(b.Finish-a.Finish)}      Last lead change   {lead}",x,y+368,14,Text,bold,0,880);
            }
            else Label($"A    /    Exit   {a.Exit:F3} s      {gate}   {a.Gate:F3} s      Finish   {a.Finish:F3} s",x,y+368,14,Text,bold);
            Label("Move on graph   ·   Shift + Left / Right   ·   LB / RB",x,y+403,13,Dim);
            Button(new(x+636,y+387,117,32),"−  Step",()=>MoveLessonCursor(-1));
            Button(new(x+761,y+387,119,32),"+  Step",()=>MoveLessonCursor(1));
            Label("Line B",x,y+452,14,Text,bold);
            var lines=p.HasInsideKerb?LineNames:UnpaintedLines;
            Choice(new(x+70,y+432,810,40),lines[1..],(int)lessonChoice-1,i=>lessonChoice=(LineChoice)(i+1));
        }
        else Label("A clean reference is required before comparing two runs.",x,y+110,16,Dim);
        examplesButton=new(x+440,y+387,182,32);
        Button(examplesButton,"3 guided examples",OpenExamples,hint:"Predict the quicker approach");
        Button(new(x,y+494,218,40),a==null?"Retry reference":"Watch line B",()=>StartLessonPass(false),
            primary:true,hint:"Watch matched drive",padDefault:true);
        Button(new(x+230,y+494,214,40),"Drive myself",a==null?null:()=>StartLessonPass(true),hint:"Drive a matched attempt");
        Button(new(x+456,y+494,200,40),"Replay reference",()=>{wantManual=false;SetDrill(LineChoice.Reference);});
        Button(new(x+668,y+494,212,40),"Designer   Esc",EndSession);
    }
}
