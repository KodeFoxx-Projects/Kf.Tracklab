using Godot;
using System;
using V=System.Numerics.Vector2;

namespace TrackLab;

public partial class Studio
{
    bool roadTools;
    int roadRow;
    bool EditingRoad=>roadTools && Plan && mode==Mode.Edit && Selected;

    enum EventCopy { Surface, Jump, JumpWithBar }

    void MakeEventCopy(EventCopy action)
    {
        if(!EditingRoad || !track.Closed) return;
        bool surface=action==EventCopy.Surface, bar=action==EventCopy.JumpWithBar;
        var next=surface ? track.Copy() : Geometry.JumpCopy(track,layout,selected,bar);
        if(next==null)
        {
            LogDesign("Road edit rejected · jump · reason=no clear straight");
            Notify(bar ? "Jump + bar needs a clear 180 m straight at least 12 m wide" :
                "Jump needs a flat 180 m straight away from pits and bridges");
            return;
        }
        if(surface) next.DirtCourse=!track.DirtCourse;
        next.Name=store.SuggestCopyName(track.Name,ReservedTrackNames());
        int crest=bar?next.Points.FindIndex(k=>k.JumpBar && !track.Points.Contains(k)):-1;
        roadTools=false;
        Switch(next);
        if(bar) selected=crest;
        LogDesign(surface ? "Road edit · changed course surface on copy" :
            bar ? "Road edit · jump with bar added on copy" : "Road edit · jump added on copy");
        Notify(surface ? (next.DirtCourse?"Packed dirt copy":"Paved copy") :
            bar ? "Jump + bar added · Monster and Stadium Trucks only" : "Jump added · Monster and Stadium Trucks only");
    }

    void RemoveJumpBar()
    {
        if(!EditingRoad || !track.Points[selected].JumpBar) return;
        var crest=track.Points[selected];
        Change("Road edit",()=>track.Points[selected]=crest with { JumpBar=false,JumpRamp=true },$"removed jump bar · point={selected+1}");
        Notify("Bar removed · jump kept");
    }

    void ToggleRoadTools()
    {
        if(EditingRoad) { roadTools=false; QueueRedraw(); return; }
        if(track.Points.Count<2 || layout.Length<=0)
        {
            LogDesign("Road edit rejected · road tools · reason=fewer than 2 points");
            Notify("Draw a road first");
            return;
        }
        SetMode(Mode.Edit);
        if(!Selected) selected=0;
        roadRow=0;
        roadTools=true;
        QueueRedraw();
    }

    bool RoadToolKey(Key key,bool fine=false)
    {
        if(key==Key.R && mode is not (Mode.Align or Mode.Calibrate or Mode.Props))
        { ToggleRoadTools(); return true; }
        if(!EditingRoad) return false;
        int rows=track.Closed?6:2;
        switch(key)
        {
            case Key.Pageup: case Key.Pagedown:
                selected=(selected+(key==Key.Pageup?-1:1)+track.Points.Count)%track.Points.Count;
                break;
            case Key.Down: case Key.Up: roadRow=(roadRow+(key==Key.Up?-1:1)+rows)%rows; break;
            case Key.Left or Key.Right when roadRow==5: MakeEventCopy(key==Key.Left?EventCopy.Surface:EventCopy.Jump); break;
            case Key.Space when roadRow==5: MakeEventCopy(EventCopy.JumpWithBar); break;
            case Key.Delete when roadRow==5: RemoveJumpBar(); break;
            case Key.Left: case Key.Right: AdjustProfile(roadRow,key==Key.Left?-1:1,fine); break;
            case Key.Space: AdjustProfile(roadRow,0,snap:true); break;
            case Key.Delete: AdjustProfile(roadRow,0); break;
            case Key.Enter: ToggleRoadTools(); break;
            default: return false;
        }
        QueueRedraw();
        return true;
    }

    float PitStation(bool exit)
    {
        if((exit?track.PitExitDistance:track.PitEntryDistance) is { } d) return d;
        if(layout.Pit.Length==0) return exit?layout.Length*.4f:0;
        var target=layout.Pit[exit?layout.Pit.Length-1:0].Position;
        float distance=0,best=float.PositiveInfinity;
        foreach(var s in layout.Road)
        {
            float delta=V.DistanceSquared(s.Position,target);
            if(delta>=best) continue;
            best=delta;
            distance=s.Distance;
        }
        return distance;
    }

    void AdjustProfile(int row,int direction,bool fine=false,bool snap=false)
    {
        if(!EditingRoad || layout.Length<=0 || row>=2 && !track.Closed || snap && row<2) return;
        roadRow=row;
        var k=track.Points[selected];
        float step=fine?1:10;
        float Move(float d)=>snap?knotDistance[selected]:((d+step*direction)%layout.Length+layout.Length)%layout.Length;
        float entry=PitStation(false),exit=PitStation(true);
        string setting=row switch { 0=>"banking", 1=>"width", 2=>"start", 3=>"pit-entry", _=>"pit-exit" };
        string modeTag=snap?"snap":direction==0?"reset":fine?"fine":"step";
        string value="";
        Change(()=>
        {
            switch(row)
            {
                case 0:
                    float bank=direction==0?0:
                        Math.Clamp(MathF.Round(k.Banking+direction*.1f,1),-Geometry.MaxBanking,Geometry.MaxBanking);
                    track.Points[selected]=k with {Banking=bank};
                    value=$"bank={Number(bank,"0.0")}°";
                    break;
                case 1:
                    float? width=direction==0?null:
                        Math.Clamp(MathF.Round((k.Width??track.Width)+direction*(fine?.01f:.1f),2),1,100);
                    track.Points[selected]=k with {Width=width};
                    value=width is {} w?$"width={Number(w,"0.00")}m":"width=auto";
                    break;
                case 2:
                    float? startDist=direction==0 && !snap?null:Move(layout.StartDistance);
                    track.StartDistance=startDist;
                    value=startDist is {} sd?$"dist={Number(sd)}m":"dist=auto";
                    break;
                default:
                    bool reset=direction==0 && !snap;
                    track.PitEntryDistance=reset?null:row==3?Move(entry):entry;
                    track.PitExitDistance=reset?null:row==4?Move(exit):exit;
                    value=reset?"pit=auto":$"entry={Number(track.PitEntryDistance??0)}m exit={Number(track.PitExitDistance??0)}m";
                    break;
            }
        });
        var problem=Geometry.ProfileError(track,layout);
        LogDesign($"Road edit · profile {setting} · point={selected+1} mode={modeTag} {value}" +
            (problem==null?"":$" · warning={problem}"));
        if(problem!=null) Notify(problem);
    }

    void DrawRoadTools(float l,float y,float w)
    {
        var k=track.Points[selected];
        Label("Road & pit tools",l,y+34,18,Text,bold);
        Button(new(l+w-68,y+17,68,34),"Done",ToggleRoadTools,hint:"Enter / B");
        IconButton(new(l,y+64,34,32),"minus",()=>RoadToolKey(Key.Pageup),"Previous point  ·  PgUp / LB");
        IconButton(new(l+w-34,y+64,34,32),"plus",()=>RoadToolKey(Key.Pagedown),"Next point  ·  PgDn / RB");
        Center($"Point {selected+1}   ·   {Number(knotDistance[selected])} m",new(l+36,y+64,w-72,32),14,Text,bold);
        const int rowHeight=72;
        void Row(int id,string title,string value,bool auto)
        {
            float top=y+118+id*rowHeight;
            Label(title,l,top,14,roadRow==id?High:Text,bold);
            if(auto) Label("Auto",l+w,top,12,Dim,medium,1);
            var field=new Rect2(l+44,top+14,w-88,36);
            Box(field,roadRow==id?Active:Ink,6);
            Center(value,field,14,Text,bold);
            Register(field,()=>{roadRow=id; QueueRedraw();},"Select this setting");
            IconButton(new(l,top+14,38,36),"minus",()=>AdjustProfile(id,-1,Input.IsKeyPressed(Key.Shift)),"Decrease");
            IconButton(new(l+w-38,top+14,38,36),"plus",()=>AdjustProfile(id,1,Input.IsKeyPressed(Key.Shift)),"Increase");
        }
        int rows=track.Closed?5:2;
        roadRow=Math.Min(roadRow,track.Closed?5:rows-1);
        Row(0,"Banking",Number(k.Banking,"0.0")+"°",false);
        Row(1,"Width at point",Number(k.Width??track.Width,"0.00")+" m",k.Width==null);
        if(track.Closed)
        {
            Row(2,"Timing line",Number(track.StartDistance??layout.StartDistance)+" m",track.StartDistance==null);
            Row(3,"Pit entry",Number(PitStation(false))+" m",track.PitEntryDistance==null);
            Row(4,"Pit exit",Number(PitStation(true))+" m",track.PitExitDistance==null);
        }
        float bottom=y+118+rowHeight*rows;
        Button(new(l,bottom,w*.56f-4,36),"Use point",roadRow is >=2 and <5?()=>AdjustProfile(roadRow,0,snap:true):null,hint:"Snap to selected point  ·  Space / X");
        Button(new(l+w*.56f+4,bottom,w*.44f-4,36),roadRow>=3?"Reset pits":"Reset",roadRow==5?null:()=>AdjustProfile(roadRow,0),hint:"Reset selection  ·  Delete / Y");
        Label(roadRow switch { 0 or 1=>"Arrows or D-pad · Shift for fine steps",
            5=>k.JumpBar?"Space/X adds · Del/Y removes":"Space / X adds a jump with a bar",
            _=>"Distances start at point 1" },l,bottom+60,13,Dim);
        if(track.Closed)
        {
            Label(roadRow==5?"← Surface copy   ·   Jump copy →":"Layout copies",l,bottom+84,13,roadRow==5?High:Text,bold);
            Button(new(l,bottom+94,w*.5f-3,34),track.DirtCourse?"Paved copy":"Dirt copy",()=>MakeEventCopy(EventCopy.Surface),
                hint:"Left · change surface on a copy");
            Button(new(l+w*.5f+3,bottom+94,w*.5f-3,34),"Add jump",()=>MakeEventCopy(EventCopy.Jump),
                hint:"Right · find a clear straight for a jump on a copy");
            Button(new(l,bottom+136,w*.5f-3,34),"Jump + bar",()=>MakeEventCopy(EventCopy.JumpWithBar),
                hint:"Space / X · add a jump and a low bar on a copy");
            Button(new(l+w*.5f+3,bottom+136,w*.5f-3,34),"Remove bar",k.JumpBar?RemoveJumpBar:null,
                hint:k.JumpBar?"Delete / Y · keep the jump on this layout":"Select the crest marked ! to remove its bar");
            Label("Too slow and you’ll hit the 14 cm bar",l,bottom+192,13,Warning);
        }

    }
}
