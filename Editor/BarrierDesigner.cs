using Godot;
using System;
using System.Linq;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class Studio
{
    readonly ClearanceMap barrierPreview=new();
    Circuit barrierDraft=null!;
    Layout barrierLayout=null!;
    int barrierKnot;
    static readonly string[] BarrierChoice=["Auto","Open","Concrete","Rail","Tyres","Modular","Foam","End pack"];

    void OpenBarriers()
    {
        if(layout.Road.Length<2)
        {
            LogDesign("Barrier edit rejected · reason=fewer than 2 points");
            Notify("Place two points to plan barriers");
            return;
        }
        barrierDraft=track.Copy();
        barrierKnot=Selected?selected:0;
        PreviewBarrier();
        Open(Dialog.Barriers);
    }

    void PreviewBarrier()
    {
        barrierLayout=Geometry.Build(barrierDraft);
        barrierPreview.Build(barrierLayout,barrierDraft.Width*.5f,barrierDraft.Forest);
        QueueRedraw();
    }

    void SetBarrier(int side,int option)
    {
        BarrierMaterial? value=option==0?null:(BarrierMaterial)(option-1);
        var knot=barrierDraft.Points[barrierKnot];
        barrierDraft.Points[barrierKnot]=side<0?knot with { LeftBarrier=value }:knot with { RightBarrier=value };
        PreviewBarrier();
    }

    void ApplyBarriers()
    {
        selected=barrierKnot;
        int changed=0;
        for(int i=0;i<Math.Min(track.Points.Count,barrierDraft.Points.Count);i++)
            if(track.Points[i]!=barrierDraft.Points[i]) changed++;
        if(changed>0 || track.Points.Count!=barrierDraft.Points.Count)
        {
            string conflict=barrierLayout.Conflict is {} c ? $" conflict={c.Kind}" : "";
            Change("Barrier edit",()=>track.Points=barrierDraft.Points,
                $"changedPoints={changed} point={barrierKnot+1}{conflict}");
        }
        Open(Dialog.None);
    }

    void DrawBarriers()
    {
        var size=new Vector2(684,478);
        Rect2 panel=new((Size-size)*.5f,size);
        Register(panel);
        FloatBox(panel,15);
        Box(panel,Panel,15);
        float x=panel.Position.X+24,y=panel.Position.Y,w=size.X-48;
        Label("Runoff & barriers",x,y+34,22,Text,bold);
        var points=barrierDraft.Points;
        void Step(int delta)
        {
            barrierKnot=(barrierKnot+delta+points.Count)%points.Count;
            QueueRedraw();
        }
        Button(new(x+w-243,y+16,72,35),"Prev",()=>Step(-1));
        Label($"Point {barrierKnot+1}",x+w-120,y+34,14,Text,bold,.5f);
        Button(new(x+w-69,y+16,69,35),"Next",()=>Step(1));
        var road=barrierLayout.Road;
        Rect2 plan=new(x,y+64,w,133);
        Box(plan,Ink,8);
        var knot=points[barrierKnot];
        var bounds=Rect2FromRoad();
        float scale=Math.Min((plan.Size.X-24)/Math.Max(1,bounds.Size.X),(plan.Size.Y-18)/Math.Max(1,bounds.Size.Y));
        Vector2 At(V p)=>plan.GetCenter()+(new Vector2(p.X,p.Y)-bounds.GetCenter())*scale;
        Rect2 Rect2FromRoad()
        {
            Rect2 area=new(new Vector2(road[0].Position.X,road[0].Position.Y),Vector2.Zero);
            foreach(var p in road) area=area.Expand(new(p.Position.X,p.Position.Y));
            return area.Grow(barrierDraft.Width*.5f+30);
        }
        int start=-1,end=-1;
        for(int i=0;i<road.Length-1;i++)
        {
            if(road[i].Segment==barrierKnot)
            {
                if(start==-1) start=i;
                end=i;
            }
            if(i%6==0)
            {
                var a=At(road[i].Position);
                var b=At(road[Math.Min(i+6,road.Length-1)].Position);
                DrawLine(a,b,Dim,2,true);
            }
        }
        if(start>=0)
        {
            for(int i=start;i<=end;i++)
            {
                DrawLine(At(road[i].Position),At(road[i+1].Position),Accent,3,true);
                for(int sign=-1;sign<=1;sign+=2)
                {
                    var face=barrierPreview.Face(i,sign);
                    if(face.Material!=BarrierMaterial.Open)
                        DrawLine(At(face.A),At(face.B),sign<0?High:Warning,1.4f,true);
                }
            }
            Dot(At(road[start].Position),4,Text);
        }
        else Center("No outgoing span at this point",plan,14,Warning,bold);
        bool needsGap=false,portal=false;
        void Row(int side,float top,BarrierMaterial? choice)
        {
            string label=side<0?"LEFT":"RIGHT";
            Label(label,x,top+14,12,side<0?High:Warning,bold);
            if(start<0) return;
            int peak=start;
            bool limited=false,gap=false;
            for(int i=start;i<=end;i++)
            {
                var sample=barrierPreview.Edge(i,side);
                portal|=sample.Portal;
                var previous=barrierPreview.Edge(peak,side);
                if(sample.Portal!=previous.Portal?sample.Portal:sample.Residual>previous.Residual) peak=i;
                limited|=sample.Limited;
                gap|=choice is not (null or BarrierMaterial.Open) && sample.Material==BarrierMaterial.Open;
            }
            var p=barrierPreview.Edge(peak,side);
            string material=BarrierChoice[1+(int)p.Material];
            var (inner,outer)=barrierPreview.Gravel(peak,side);
            string offset=p.Material==BarrierMaterial.Open?"":$" {p.Offset-barrierDraft.Width*.5f:0.#} m out";
            string reason=$"{material}{offset}  ·  {outer-inner:0.#} m gravel  ·  {p.Approach*3.6f:0} km/h in  ·  {p.Residual*3.6f:0} km/h normal";
            Label(reason,x+62,top+14,13,Text,medium,0,w-156);
            if(gap || limited) Label(gap?"Gap required":"Space limited",x+w,top+14,12,Warning,bold,1);
            needsGap|=gap;
            Choice(new(x,top+30,w,36),BarrierChoice,choice.HasValue?(int)choice.Value+1:0,n=>SetBarrier(side,n),side<0);
        }
        Row(-1,y+205,knot.LeftBarrier);
        Row(1,y+284,knot.RightBarrier);
        Label(portal?"Underpass · Auto protects both sides using approach speed, turn direction and space.":
            "Peak risk on the outgoing section. Auto estimates a wet escape and keeps pit access open.",x,y+373,13,Dim);
        Label(portal?"Open keeps protection under the bridge. Gravel tapers into a paved strip. Pit access stays clear.":
            needsGap?"Apply keeps your choice. Gaps leave room for nearby roads, pits, water or objects.":
            "The normal speed is the predicted speed into the wall. Limited sections may keep a gap.",x,y+394,13,needsGap?Warning:Dim);
        if(portal)
        {
            Label("Runoff",x,y+437,13,Text,bold);
            Choice(new(x+61,y+418,302,38),["Auto","Paved","Gravel"],(int)knot.Runoff,n=>{
                points[barrierKnot]=knot with {Runoff=(RunoffMode)n};
                PreviewBarrier();
            });
        }
        Button(new(x+w-225,y+418,100,38),"Cancel",CancelDialog);
        Button(new(x+w-112,y+418,112,38),"Apply",ApplyBarriers,primary:true);
    }
}
