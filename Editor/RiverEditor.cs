using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using V=System.Numerics.Vector2;

namespace TrackLab;

public partial class Studio
{
    bool riverTool,paintingRiver,moveRiverPoint;
    float riverWidth=14;
    int riverIndex=-1,bankIndex=-1;
    readonly List<RiverPoint> riverDraft=[];
    readonly Stack<int> riverStarts=new();
    readonly Stack<List<RiverPoint>> riverRedo=new();
    RiverPoint? riverGhost;
    List<RiverPoint>? River=>riverIndex>=0 && riverIndex<track.Rivers?.Count?track.Rivers[riverIndex]:null;

    void ClearRiver()
    {
        riverTool=paintingRiver=moveRiverPoint=false;
        riverDraft.Clear();
        riverStarts.Clear();
        riverRedo.Clear();
        riverGhost=null;
        riverIndex=bankIndex=-1;
    }

    void NewRiver()
    {
        PickProp(null);
        riverTool=paintingRiver=true;
    }

    void CancelRiver()
    {
        if(moveRiverPoint) { moveRiverPoint=false; riverGhost=null; }
        else if(riverDraft.Count!=0) NewRiver();
        else PickProp(null);
        QueueRedraw();
    }

    static V SceneryPoint(V p,bool snap)=>snap?
        new(MathF.Round(p.X/10)*10,MathF.Round(p.Y/10)*10):p;
    RiverPoint BrushPoint(bool shift=false)
    {
        var p=SceneryPoint(Ground(pointer),grid || shift);
        return new(p.X,p.Y,riverWidth);
    }

    void SelectPoint(int path,int index)
    {
        ClearRiver();
        riverTool=true;
        riverIndex=path;
        bankIndex=index;
        if(River is {} river && index>=0) riverWidth=river[index].Width;
        ReturnToMap();
    }

    bool PickPoint()
    {
        if(track.Rivers==null) return false;
        int line=-1,point=-1;
        float nearest=16;
        for(int i=0;i<track.Rivers.Count;i++)
        for(int j=0;j<track.Rivers[i].Count;j++)
        {
            float d=pointer.DistanceTo(Project(track.Rivers[i][j].Position));
            if(d>=nearest) continue;
            nearest=d;
            line=i;
            point=j;
        }
        if(line<0) return false;
        SelectPoint(line,point);
        return true;
    }

    bool ValidRiver(List<RiverPoint> points,bool add)
    {
        List<List<RiverPoint>> candidate=track.Rivers==null?[]:[..track.Rivers];
        if(add) candidate.Add(points);
        else candidate[riverIndex]=points;
        if(Watercourse.Error(candidate) is not {} error) return true;
        LogDesign($"Water edit rejected · river · reason={error}");
        Notify(error);
        return false;
    }

    void AppendRiver(bool start,bool shift=false)
    {
        var next=BrushPoint(shift);
        if(riverDraft.Count>0)
        {
            if(V.Distance(next.Position,riverDraft[^1].Position)<(start?1:Math.Max(1,8/zoom))) return;
            if(!ValidRiver([..riverDraft,next],true)) return;
        }
        else if(track.Rivers?.Count>=Watercourse.Paths || track.Rivers?.Sum(r=>r.Count)>Watercourse.Points-2)
        {
            LogDesign("Water edit rejected · river · reason=river limit reached");
            Notify("River limit reached. Erase a river or remove some points.");
            return;
        }
        if(start) riverStarts.Push(riverDraft.Count);
        riverDraft.Add(next);
        riverRedo.Clear();
        QueueRedraw();
    }

    bool RiverUndo(bool redo)
    {
        if(!paintingRiver) return false;
        if(redo && riverRedo.TryPop(out var segment))
        {
            riverStarts.Push(riverDraft.Count);
            riverDraft.AddRange(segment);
            LogDesign($"Editor redo · river draft points={riverDraft.Count}");
        }
        else if(!redo && riverStarts.TryPop(out int count))
        {
            riverRedo.Push(riverDraft.GetRange(count,riverDraft.Count-count));
            riverDraft.RemoveRange(count,riverDraft.Count-count);
            LogDesign($"Editor undo · river draft points={riverDraft.Count}");
        }
        else return riverDraft.Count!=0;
        QueueRedraw();
        return true;
    }

    bool SaveRiver()
    {
        if(!ValidRiver(riverDraft,true)) return false;
        int count=riverDraft.Count;
        Change(()=>(track.Rivers??=[]).Add([..riverDraft]));
        LogDesign($"Water edit · river added · points={count} rivers={track.Rivers!.Count}");
        SelectPoint(track.Rivers!.Count-1,count-1);
        return true;
    }

    void AdjustPoint(RiverPoint next)
    {
        if(River is not {} path || bankIndex<0) return;
        var copy=new List<RiverPoint>(path){[bankIndex]=next};
        if(!ValidRiver(copy,false)) return;
        if(path[bankIndex]!=next)
        {
            Change(()=>path[bankIndex]=next);
            LogDesign($"Water edit · river {riverIndex+1} point {bankIndex+1} width={Number(next.Width)}m");
        }
        riverWidth=next.Width;
        moveRiverPoint=false;
        QueueRedraw();
    }

    void ResizeRiver(float amount)
    {
        float width=Math.Clamp(riverWidth+amount,Watercourse.Minimum,Watercourse.Maximum);
        if(River is {} path && bankIndex>=0) AdjustPoint(path[bankIndex] with {Width=width});
        else riverWidth=width;
        QueueRedraw();
    }

    void EraseRiver(bool entire)
    {
        if(River is not {} path || bankIndex<0) return;
        if(!entire)
        {
            if(path.Count<=2)
            {
                LogDesign($"Water edit rejected · river {riverIndex+1} · reason=keep at least two points");
                Notify("Keep two points or choose Erase river");
                return;
            }
            var next=new List<RiverPoint>(path);
            next.RemoveAt(bankIndex);
            if(!ValidRiver(next,false)) return;
            Change(()=>path.RemoveAt(bankIndex));
            LogDesign($"Water edit · river {riverIndex+1} point removed · remaining={path.Count}");
            SelectPoint(riverIndex,Math.Min(bankIndex,path.Count-1));
        }
        else
        {
            int removed=riverIndex+1;
            Change(()=>track.Rivers!.RemoveAt(riverIndex));
            LogDesign($"Water edit · river {removed} erased · remaining={track.Rivers!.Count}");
            SelectPoint(-1,-1);
        }
    }

    void RiverClick()
    {
        if(paintingRiver) AppendRiver(true);
        else if(moveRiverPoint) AdjustPoint(BrushPoint());
        else if(!PickPoint()) Notify("Choose a river point");
    }

    int riverStart;
    void RiverPress()
    {
        if(moveRiverPoint) { RiverClick(); return; }
        gripStart=pointer;
        if(paintingRiver)
        {
            riverStart=riverDraft.Count;
            AppendRiver(true,!isolated && Input.IsKeyPressed(Key.Shift));
            if(riverStart==riverDraft.Count) return;
        }
        else if(!PickPoint()) return;
        drag=Drag.River;
    }

    void DragRiver(bool shift)
    {
        if(!Canvas.HasPoint(pointer)) return;
        if(paintingRiver) AppendRiver(false,shift);
        else if(River is {} path)
        {
            var old=path[bankIndex];
            var p=SceneryPoint(old.Position+Data(pointer-gripStart)/zoom,grid || shift);
            riverGhost=old with{X=p.X,Y=p.Y};
        }
    }

    void FinishRiverDrag(bool cancel)
    {
        if(paintingRiver && cancel && riverDraft.Count>riverStart)
        {
            riverStarts.Pop();
            riverDraft.RemoveRange(riverStart,riverDraft.Count-riverStart);
        }
        else if(!cancel && riverGhost is {} p && Canvas.HasPoint(pointer)) AdjustPoint(p);
        riverGhost=null;
    }

    bool RiverKey(Key key)
    {
        switch(key)
        {
            case Key.Q: ResizeRiver(-2); break;
            case Key.R: ResizeRiver(2); break;
            case Key.X:
                if(paintingRiver) SaveRiver();
                else NewRiver();
                break;
            case Key.M:
                if(River is {} path)
                {
                    moveRiverPoint=!moveRiverPoint;
                    toolCursor=Project(path[bankIndex].Position);
                    ReturnToMap();
                }
                break;
            case Key.Backspace: case Key.Delete:
                if(paintingRiver) RiverUndo(false); else EraseRiver(false);
                break;
            default:return false;
        }
        return true;
    }

    void DrawRiverPanel(float x,float y,float width)
    {
        float half=(width-8)/2;
        bool edit=River!=null, drawing=riverDraft.Count!=0;
        Label(paintingRiver?"RIVER BRUSH":"RIVER POINTS",x,y+11,12,High,bold);
        Label($"{track.Rivers?.Count??0} / {Watercourse.Paths}",x+width,y+11,13,Text,bold,1);
        Button(new(x,y+30,half,32),"Paint",drawing?null:NewRiver,primary:paintingRiver);
        Button(new(x+half+8,y+30,half,32),"Edit points",drawing?null:()=>SelectPoint(-1,-1),primary:!paintingRiver);
        Label(edit?"Point width":"Brush width",x,y+88,14,Text,bold);
        Label(Number(riverWidth)+" m",x+width,y+88,15,High,bold,1);
        int i=0;
        foreach(int n in new[]{-10,-2,2,10})
        {
            string label=n>0?"+"+n:n.ToString();
            Button(new(x+i++*(width+6)/4,y+111,(width-18)/4,32),label,()=>ResizeRiver(n),hint:"River width "+label+" m");
        }
        if(paintingRiver)
        {
            Label($"{riverDraft.Count} points   ·   Drag or add points",x,y+169,14,Text,bold,limit:width);
            Button(new(x,y+190,half,32),"Finish  X",riverDraft.Count<2?null:()=>SaveRiver(),primary:drawing);
            Button(new(x+half+8,y+190,half,32),"Cancel",drawing?NewRiver:null);
        }
        else
        {
            Label(edit?$"River {riverIndex+1}   ·   Point {bankIndex+1} / {River!.Count}":"Choose a point on the map",
                x,y+165,14,Text,bold,limit:width);
            Button(new(x,y+183,half,30),moveRiverPoint?"Cancel move":"Move",edit?()=>RiverKey(Key.M):null);
            Button(new(x+half+8,y+183,half,30),"Next point",track.Rivers?.Count>0?()=>{
                int next=edit && bankIndex+1<River!.Count?bankIndex+1:0;
                int index=next==0?(riverIndex+1)%track.Rivers!.Count:riverIndex;
                SelectPoint(index,next);
                pointer=Project(River![bankIndex].Position);
                if(!Canvas.HasPoint(pointer)) { centre=River[bankIndex].Position; pointer=MapCentre; UpdateCamera(); }
            }:null);
            Button(new(x,y+220,half,30),"Erase point",River?.Count>2?()=>EraseRiver(false):null);
            Button(new(x+half+8,y+220,half,30),"Erase river",edit?()=>EraseRiver(true):null);
        }
        Button(new(x,y+257,width,28),drawing?"Q / R   Adjust width":"Back to objects",drawing?null:()=>PickProp(null));
    }

    void DrawRivers(bool onMap)
    {
        void Path(List<RiverPoint> points,bool active)
        {
            if(points.Count==0) return;
            var colour=new Color(active?"28caed8c":"3eb9e86a");
            var previous=points[0];
            foreach(var p in Watercourse.Sample(points))
            {
                if(p==previous) continue;
                float size=Math.Max(2,zoom*(previous.Width+p.Width)*.5f);
                DrawLine(Project(previous.Position),Project(p.Position),colour,size,true);
                previous=p;
            }
            if(riverTool)
                foreach(var p in points) Dot(Project(p.Position),5,active?High:White);
        }
        var preview=riverGhost??(onMap && moveRiverPoint?BrushPoint():null);
        if(track.Rivers!=null)
            for(int i=0;i<track.Rivers.Count;i++)
            {
                var path=track.Rivers[i];
                if(i==riverIndex && preview is {} p) path=new List<RiverPoint>(path){[bankIndex]=p};
                Path(path,i==riverIndex);
                if(i==riverIndex) DrawCircle(Project(path[bankIndex].Position),10,High,false,2,true);
            }
        if(!riverTool) return;
        Path(riverDraft,true);
        if(onMap && paintingRiver)
        {
            var tip=Project(BrushPoint().Position);
            if(riverDraft.Count>0) DrawLine(Project(riverDraft[^1].Position),tip,new Color("65d9ee90"),2,true);
            DrawCircle(tip,Math.Max(3,riverWidth*zoom*.5f),new Color("65d9ee"),false,2,true);
        }
    }
}
