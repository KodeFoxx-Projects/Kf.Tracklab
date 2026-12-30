using Godot;
using System;
using System.Collections.Generic;
using V = System.Numerics.Vector2;

namespace TrackLab;
public partial class Studio
{
    void DrawMap()
    {
        if (grid)
        {
            float step=10*zoom;
            while (step<9) step*=5;
            Vector2 origin=Project(V.Zero);
            Color tint=new("f2ffe035");
            for (float x=Mathf.PosMod(origin.X,step);x<MapWidth;x+=step) Line(x,Header,x,Size.Y-Footer,tint);
            for (float y=Mathf.PosMod(origin.Y,step);y<Size.Y;y+=step) Line(0,y,MapWidth,y,tint);
        }
        if(layout.HasBridge)
        {
            // Trace the upper parapets across the lower road in plan view.
            float offset=track.Width*.5f+Geometry.BridgeShoulder;
            for(int i=1;i<layout.Road.Length;i++)
            {
                var a=layout.Road[i-1]; var b=layout.Road[i];
                if(!a.OnBridge || !b.OnBridge) continue;
                for(int sign=-1;sign<=1;sign+=2)
                {
                    var from=Project(a.Position+SurfaceMap.Right(a.Tangent)*(sign*offset));
                    var to=Project(b.Position+SurfaceMap.Right(b.Tangent)*(sign*offset));
                    DrawLine(from,to,Shade,4,true);
                    DrawLine(from,to,AiPaint,1.8f,true);
                }
            }
        }
        foreach(var bar in layout.JumpBars)
        {
            var p=Project(bar.Center);
            var side=Screen(SurfaceMap.Right(bar.Forward));
            if(side.Dot(MapCentre-p)<0) side=-side;
            var edge=side*(bar.HalfWidth*zoom);
            DrawLine(p-edge,p+edge,Ink,6,true);
            DrawDashedLine(p-edge,p+edge,Warning,4,5);
            // Fit view can put the entire bar under a single point handle.
            if(hidePoints) continue;
            var tag=p+side*Math.Max(42,edge.Length()+24);
            DrawLine(p+edge,tag,Ink,4,true);
            DrawLine(p+edge,tag,Warning,1.5f,true);
            Box(new(tag.X-19,tag.Y-10,38,20),Ink,4);
            Label("BAR",tag.X,tag.Y,12,Warning,bold,.5f);
        }
        if (hidePoints) return;
        bool onMap=Canvas.HasPoint(pointer) && dialog==Dialog.None && drag==Drag.None && Hit(pointer)==null;
        int hover = onMap ? Handle(pointer) : -1;
        if (mode==Mode.Draw && !track.Closed && onMap && apex.Length>0)
        {
            Vector2 end=hover==0 && apex.Length>=3 ? Project(apex[0]) : Project(Snap(Ground(pointer),Input.IsKeyPressed(Key.Shift)));
            var from=Project(apex[^1]);
            DrawDashedLine(from,end,Accent,2,7);
            if (from.DistanceTo(end)>76)
            {
                string dist=Number(from.DistanceTo(end)/zoom,"0")+" m";
                Vector2 c=(from+end)/2;
                var r=new Rect2(c-new Vector2(32,12),new(64,24));
                Box(r,Ink,6); Center(dist,r,12,Accent,bold);
            }
            Dot(end,5,Accent);
        }
        if (track.Closed && layout.Length>0)
        {
            var a=Project(OnLap(layout.StartDistance));
            var dir=(Project(OnLap(layout.StartDistance+2))-a).Normalized();
            var up=dir.Orthogonal()*layout.PitSide;
            var flag=a+up*57;
            DrawLine(a,flag,Ink,2,true);
            Dot(flag,14,Ink);
            Icon("flag",flag,Text,18);
            DrawPolyline(new Vector2[]{a+dir*23+up*4,a+dir*29,a+dir*23-up*4},Accent,2.2f,true);
            if (layout.Pit.Length>1 && drag==Drag.None)
            {
                var gantry=Project(TrackEquipment.Gantry(layout).Position);
                var panel=flag+up*29;
                DrawLine(gantry,flag,new Color(Ink,.6f),1,true);
                Box(new(panel.X-23,panel.Y-7,46,15),Shade,3);
                for(int i=0;i<5;i++) Dot(panel+new Vector2(8*(i-2),0),2.8f,SignalRed);
                foreach(var post in details.Boards)
                {
                    var p=Project(post.Position);
                    if(!Canvas.HasPoint(p)) continue;
                    var side=Screen(SurfaceMap.Right(post.Forward))*post.Side;
                    if(zoom<.51f && mode!=Mode.Pit && !showGuide && pointer.DistanceSquaredTo(p)>4800)
                    {
                        Dot(p,3.8f,Shade); Dot(p,2.6f,White); continue;
                    }
                    var location=p+side*25;
                    DrawLine(p,location,Shade,1.4f,true);
                    Dot(p,3,Shade);
                    Box(new(location.X-16,location.Y-10,32,20),Shade,3);
                    Box(new(location.X-15,location.Y-9,30,18),White,2);
                    Label(post.Metres.ToString(),location.X,location.Y,12,Shade,bold,.5f);
                }
            }
        }
        if (onMap && mode is Mode.Draw or Mode.Pit or Mode.Kerbs)
        {
            int sample=PickRoad(pointer);
            if (sample>=0)
            {
                var s=layout.Road[sample];
                if (mode==Mode.Pit)
                {
                    List<Vector2> line=new();
                    foreach (var pt in layout.Road)
                        if (pt.Segment==s.Segment && pt.Distance<layout.Length) line.Add(Project(pt.Position));
                    if (line.Count>1) DrawPolyline(line.ToArray(),Accent,3,true);
                }
                else if (mode==Mode.Kerbs || track.Closed)
                {
                    var q=Project(s.Position);
                    Dot(q,10,Accent); Icon("plus",q,Ink,16);
                }
            }
        }
        void Marker(int i)
        {
            Vector2 p=Project(apex[i]);
            if (!Canvas.Grow(22).HasPoint(p)) return;
            bool active=i==selected;
            bool highlighted=i==hover || (i==0 && mode==Mode.Draw && !track.Closed && apex.Length>=3);
            bool crest=track.Points[i].JumpBar;
            if (!active && !highlighted && !crest && zoom<.32f)
            {
                Dot(p,4.6f,Ink); Dot(p,3,Text);
                return;
            }
            float radius=active?13:highlighted?12:10;
            if (active)
            {
                DrawCircle(p,18,new Color("131919bc"),false,3,true);
                DrawCircle(p,18,Accent,false,1.8f,true);
            }
            Dot(p+new Vector2(0,1.5f),radius+2,new Color("0d141957"));
            Dot(p,radius+1.5f,active||highlighted?Ink:Text);
            Dot(p,radius,active||highlighted?Accent:Panel);
            int turn=layout.TurnNumber(i);
            string marker=crest?"!":track.Closed && mode is not Mode.Pit && layout.Conflict==null
                ? turn>0?"T"+turn:"·" : (i+1).ToString();
            Label(marker,p.X,p.Y,marker.Length>=4?8:marker.Length==3?10:active?13:11,
                active||highlighted?OnAccent:crest?Warning:Text,bold,.5f);
            if (track.Points[i].Kerb!=KerbMode.Auto) Dot(p+new Vector2(9,-9),3,Accent);
        }
        for (int i=0;i<apex.Length;i++) if (i!=selected) Marker(i);
        if (Selected) Marker(selected);
    }

    void MiniMap(Layout circuit,Rect2 r,bool live=false,bool racing=false)
    {
        var (lo,hi)=Bounds(circuit);
        float scale=Math.Min(r.Size.X/Math.Max(hi.X-lo.X,1),r.Size.Y/Math.Max(hi.Y-lo.Y,1));
        Vector2 At(V p) => r.GetCenter()+Screen(p-(lo+hi)/2)*scale;
        var line=new List<Vector2>();
        for(int i=0;i<circuit.Road.Length;i+=4) line.Add(At(circuit.Road[i].Position));
        if (line.Count<2) return;
        line.Add(At(circuit.Road[^1].Position));
        DrawPolyline(line.ToArray(),live?Text:High,3,true);
        if (live)
        {
            if (guide!=null)
            {
                var portion=new Vector2[121];
                for(int i=0;i<3;i++)
                {
                    float start=i==0?0:guide.Sectors[i-1], end=i==2?layout.Length:guide.Sectors[i];
                    for(int j=0;j<portion.Length;j++)
                        portion[j]=At(OnLap(layout.StartDistance+Mathf.Lerp(start,end,j/120f)));
                    DrawPolyline(portion,SectorColours[i],3,true);
                }
            }
            var p=At(racing ? race.Position : OnLap(layout.StartDistance+lapDistance));
            Dot(p,7,Ink); Dot(p,5,Accent);
        }
    }

    void DrawPlayback()
    {
        Rect2 map=new(22,Header+22,205,151);
        FloatBox(map);
        MiniMap(layout,map.Grow(-22),true);
        float y=Size.Y-Footer-82, x=(Size.X-712)/2;
        FloatBox(new Rect2(x,y,712,60));
        IconButton(new(x+10,y+10,40,40),paused?"play":"pause",()=>paused=!paused,"Play / pause  ·  Space",true,true);
        Label(Number(lapDistance/1000,"0.00")+" / "+Number(layout.Length/1000,"0.00")+" km",x+69,y+30,14,Text,bold);
        Rect2 rail = new(x+203,y+28,267,5);
        Box(rail,Divider,3);
        float progress=lapDistance/layout.Length;
        if (progress>.001f) Box(new Rect2(rail.Position,new(rail.Size.X*progress,5)),Accent,3);
        Dot(new(rail.Position.X+rail.Size.X*progress,y+30),6,Accent);
        Register(new Rect2(x+203,y+8,267,44),()=>{slider=rail; BeginDrag(Drag.Seek);},"Jump along lap");
        Button(new(x+490,y+10,64,40),Number(speed)+"×",()=>speed=speed==1?2:speed==2?.5f:1,hint:"Change preview speed");
        Button(new(x+565,y+10,136,40),"Exit preview",()=>SetView(beforeLap),"close",bare:true);
    }
}
