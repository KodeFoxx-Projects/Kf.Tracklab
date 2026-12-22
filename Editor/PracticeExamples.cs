using Godot;
using System;
using Bend = TrackLab.PracticeExample.Bend;
using Pair = TrackLab.CornerPractice.Pair;

namespace TrackLab;

public partial class Studio
{
    PracticeExample? example;
    Rect2 examplesButton;
    int savedLessonCursor,prediction,exampleCar;
    static readonly string[] bends=["Hairpin","Fast crest","Linked turns"];
    static readonly string[] priorities=["Exit drive","Momentum","Positioning"];
    static readonly string[] exampleCars=["Formula","Clio Cup"];

    void OpenExamples()
    {
        savedLessonCursor=lessonCursor;
        exampleCar=0;
        ChooseExample(0);
    }

    void ChooseExample(int index)
    {
        example=new((Bend)index);
        prediction=-1;
        lessonCursor=example.Formula.Index(0);
        QueueRedraw();
    }

    void CloseExamples()
    {
        example=null;
        lessonCursor=savedLessonCursor;
        QueueRedraw();
    }

    static string ExplainExample(Pair pair)
    {
        var a=pair.Reference;
        var b=pair.Other;
        if(pair.Rejected || a==null || b==null || a.Manual || b.Manual ||
            a.Path[0]!=b.Path[0] || a.Pickup==null || b.Pickup==null)
            return "The passes do not match. No comparison is available.";
        float gap=b.Gate-a.Gate;
        if(Math.Abs(gap)<.005f) return "Less than 5 ms separates the lines at the gate. No clear advantage here.";
        if((b.Finish-a.Finish)*Math.Sign(gap)<.005f)
            return "The gate and finish give different evidence. Repeat before choosing a line.";
        if(gap<0 && b.ApexSpeed<a.ApexSpeed && b.ExitSpeed>a.ExitSpeed)
        {
            if(b.Pickup>a.Pickup+1)
                return "Positioning paid off. B gave up speed and waited for power, then exited the second turn faster.";
            if(b.Pickup<a.Pickup-1)
                return "Exit drive paid off. B traded apex speed for earlier power and carried more speed onto the straight.";
        }
        if(gap>0 && a.ApexSpeed>=b.ApexSpeed && a.ExitSpeed>=b.ExitSpeed-.1f)
            return "A kept its momentum. B’s later rotation cost time and gave no useful extra exit speed.";
        return "The runs differ at the gate. There is no single clear reason for the gap.";
    }

    void DrawPracticeExample(PracticeExample demo,float x,float y)
    {
        Label("Which matters most here?",x,y+29,22,Text,bold);
        Label($"A   Reference     /     B   {LineNames[(int)demo.Alternate]}     ·     Dry AI runs",x+880,y+29,14,Dim,bold,1);
        Choice(new(x,y+47,564,40),bends,(int)demo.Kind,ChooseExample,true);
        Choice(new(x+580,y+47,300,40),exampleCars,exampleCar,i=>exampleCar=i);
        Label(demo.Kind switch {
            Bend.Hairpin=>"A tight turn opens onto a long straight. B rotates more tightly than A.",
            Bend.Crest=>"The road rises through a fast sweep. B turns in later than A.",
            _=>"The road changes direction twice. B leaves room for the second turn."
        },x,y+108,15,Text,medium);
        var pair=exampleCar==0?demo.Formula:demo.Clio;
        bool reveal=prediction>=0;
        Label("Your prediction",x,y+144,14,Dim,bold);
        Choice(new(x+140,y+124,740,40),priorities,prediction,i=>prediction=i);
        if(pair.Comparison && !pair.Rejected)
        {
            DrawLessonGraphs(pair,new(x,y+177,318,163),new(x+334,y+177,546,163),reveal);
            if(reveal)
            {
                Label("B − A",x,y+364,13,Dim,bold);
                string[] headings=["Apex km/h","Power m","Exit km/h","+80 m","Finish"];
                for(int i=0;i<5;i++) Label(headings[i],x+203+i*153,y+364,13,Dim,bold,.5f);
                void Row(Pair p,int id)
                {
                    if(!p.Comparison || p.Rejected) return;
                    var a=p.Reference!;
                    var b=p.Other!;
                    var ink=id==exampleCar?Text:Dim;
                    string Speed(float delta)=>(3.6f*delta).ToString("+0.0;-0.0;0.0");
                    float at=y+390+id*24;
                    Label(exampleCars[id],x,at,14,ink,bold);
                    string[] values=[Speed(b.ApexSpeed-a.ApexSpeed),LessonMetres(b.Pickup-a.Pickup),
                        Speed(b.ExitSpeed-a.ExitSpeed),LessonGap(b.Gate-a.Gate),LessonGap(b.Finish-a.Finish)];
                    for(int i=0;i<5;i++) Label(values[i],x+203+i*153,at,14,ink,medium,.5f);
                }
                Row(demo.Formula,0);
                Row(demo.Clio,1);
                Label(ExplainExample(pair),x,y+452,15,Text,medium,0,880);
                Label("Negative time favours B. Negative power distance means earlier pickup.",x,y+476,13,Dim);
            }
            else
            {
                Label("Study the reference line A. Pick a priority above to reveal both runs.",x,y+388,17,Text,bold);
                Label("Compare the gap at the marked gate, 80 m after the exit. Check the finish before deciding.",x,y+426,15,Dim);
            }
        }
        else Label("No valid pair for this example. Try another class.",x,y+242,16,Warning);
        Button(new(x,y+496,130,38),"−  Step",()=>MoveLessonCursor(-1));
        Button(new(x+142,y+496,130,38),"+  Step",()=>MoveLessonCursor(1));
        Button(new(x+284,y+496,210,38),"Predict again",()=>prediction=-1);
        Button(new(x+620,y+496,260,38),"Back to lesson   Esc",CloseExamples);
    }
}
