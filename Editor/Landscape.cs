using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using V=System.Numerics.Vector2;

namespace TrackLab;

public partial class Studio
{
    readonly List<LandRecipe> landHistory=[];
    LandRecipe landDraft=LandRecipe.Create(LandPreset.Flat,0);
    ImageTexture? landPreview;
    int landPage;
    string landHint="";

    void BlankCircuit()
    {
        landPage=dialog==Dialog.Library?page:-1;
        landHistory.Clear();
        Open(Dialog.Landscape);
        PreviewLand(LandRecipe.Create(LandPreset.Flat,Random.Shared.Next()),false,"open");
    }

    void PreviewLand(LandRecipe recipe,bool remember=true,string action="preview")
    {
        if(remember && recipe!=landDraft)
        {
            if(landHistory.Count==32) landHistory.RemoveAt(0);
            landHistory.Add(landDraft);
        }
        if(recipe.Preset!=landDraft.Preset) padArea=default;
        landDraft=recipe;
        landHint="";
        LogDesign($"Terrain preview · action={action} · code={recipe.Code} · preset={recipe.Preset} hills={recipe.Hills} trees={recipe.Trees} lakes={recipe.Lakes} size={recipe.Size} shape={recipe.Shape}");
        var c=recipe.NewCircuit();
        // One small, synchronous relief map per change. No document edits or queued jobs.
        const int n=120;
        byte[] rgb=new byte[n*n*3];
        int lakeCount=c.Props?.Count??0;
        Span<LandRecipe.Basin> lakes=stackalloc LandRecipe.Basin[lakeCount];
        for(int i=0;i<lakeCount;i++) lakes[i]=new(c,c.Props![i]);
        Span<float> previous=stackalloc float[n];
        Color low=new("537e53"),high=new("cebe82"),shallow=new("5aa8b0"),deep=new("184f68");
        float min=100,max=-100;
        var rng=new Random(recipe.Seed);
        for(int j=0;j<n;j++)
        for(int i=n-1;i>=0;i--)
        {
            V p=new(i*10-595,j*10-595);
            float h=recipe.Height(p);
            float depth=0;
            bool wet=false;
            foreach(var lake in lakes)
            {
                h=lake.Shape(p,h);
                if(lake.Wet(p)) { wet=true; depth=Math.Max(depth,lake.Depth(p)); }
            }
            min=Math.Min(min,h);
            max=Math.Max(max,h);
            float slope=i==0 || j==0?0:previous[i-1]-h;
            previous[i]=h;
            Color color=low.Lerp(high,Math.Clamp(.42f+h/38,0,1))*Math.Clamp(1+.2f*slope,.55f,1.3f);
            if(i>0 && j>0 && MathF.Floor(h/4)!=MathF.Floor(previous[i-1]/4)) color=color.Darkened(.22f);
            if(rng.Next(24)<recipe.Trees*recipe.Trees) color=color.Darkened(.38f);
            if(wet) color=shallow.Lerp(deep,Math.Clamp(depth/5f,0,1));
            int k=(j*n+i)*3;
            rgb[k]=(byte)color.R8; rgb[k+1]=(byte)color.G8; rgb[k+2]=(byte)color.B8;
        }
        using var img=Image.CreateFromData(n,n,false,Image.Format.Rgb8,rgb);
        if(landPreview==null) landPreview=ImageTexture.CreateFromImage(img);
        else landPreview.Update(img);
        string waterSummary=lakeCount==0?"No lakes":
            $"{lakeCount} {(lakeCount==1?"lake":"lakes")} ({string.Join(", ",c.Props!.ConvertAll(p=>p.Shape.ToString()).Distinct().Take(3))})";
        landHint=$"1.2 km square   ·   {Number(min)} to {Number(max)} m   ·   {waterSummary}";
        QueueRedraw();
    }

    void RerollLand()
    {
        int seed;
        do seed=Random.Shared.Next(); while(seed==landDraft.Seed || landHistory.Exists(r=>r.Seed==seed));
        PreviewLand(landDraft with {Seed=seed},action:"reroll");
    }

    void PreviousLand()
    {
        if(landHistory.Count==0) return;
        var previous=landHistory[^1];
        landHistory.RemoveAt(landHistory.Count-1);
        PreviewLand(previous,false,"previous");
    }

    void UseLand()
    {
        var circuit=landDraft.NewCircuit();
        LogDesign($"Terrain accepted · code={landDraft.Code} · preset={landDraft.Preset} lakes={circuit.Props?.Count??0}");
        Open(Dialog.None);
        Switch(circuit);
    }

    static readonly int[] SizeOrder=[0,1,2,4,3];
    Rect2 LandscapePanel => new((Size-new Vector2(896,552))*.5f,new Vector2(896,552));

    void DrawLandscape()
    {
        Rect2 panel=LandscapePanel;
        float x=panel.Position.X,y=panel.Position.Y;
        Box(panel,Panel,14);
        Register(panel);
        Label("New circuit",x+24,y+33,23,Text,bold);
        Label("Choose your starting terrain",x+192,y+34,15,Dim);
        IconButton(new(x+836,y+15,36,36),"close",CancelDialog,"Cancel");
        var d=landDraft;
        Choice(new(x+24,y+62,848,40),["Flat","Rolling","Lakeside","Ridge","Forest"],(int)d.Preset,
            v=>PreviewLand(LandRecipe.Create((LandPreset)v,d.Seed),action:"preset"));
        Box(new Rect2(x+24,y+114,296,296),Ink,8);
        DrawTextureRect(landPreview!,new(x+28,y+118,288,288),false);
        float l=x+338;
        void Row(int index,string title,string[] choices,int value,Action<int> change)
        {
            float top=y+116+index*46;
            Label(title,l,top+18,14,Text,bold);
            Choice(new(l+84,top,450,36),choices,value,change);
        }
        Row(0,"Hills",["None","Gentle","Rolling","Steep"],d.Hills,i=>PreviewLand(d with {Hills=i},action:"option"));
        Row(1,"Trees",["None","Sparse","Grove","Dense"],d.Trees,i=>PreviewLand(d with {Trees=i},action:"option"));
        Row(2,"Lakes",["None","1","2","3","4–5","6–8","Varied"],d.Lakes,i=>PreviewLand(d with {Lakes=i},action:"option"));
        int sizeIndex=Array.IndexOf(SizeOrder,d.Size);
        Row(3,"Lake size",["Pond","Medium","Large","Vast","Mixed"],sizeIndex<0?4:sizeIndex,i=>PreviewLand(d with {Size=SizeOrder[i]},action:"option"));
        Row(4,"Lake shape",["Varied","Round","Crescent","Bay","Long","Twin","Elbow"],d.Shape,i=>PreviewLand(d with {Shape=i},action:"option"));
        Label("TERRAIN CODE",l,y+360,12,High,bold);
        Label(d.Code,l,y+387,15,Text,bold);
        Button(new(l+326,y+366,98,38),"Copy",()=>{ DisplayServer.ClipboardSet(landDraft.Code); landHint="Terrain code copied"; });
        Button(new(l+432,y+366,102,38),"Paste",()=>{
            if(LandRecipe.TryParse(DisplayServer.ClipboardGet(),out var parsed)) PreviewLand(parsed,action:"paste");
            else { landHint="Invalid terrain code. Copy a full TL1 code and try again."; LogDesign("Terrain code rejected · invalid TL1 code"); }
        });
        Label(landHint,x+24,y+438,14,Dim);
        Button(new(x+24,y+478,104,44),"Cancel",CancelDialog,bare:true);
        Button(new(x+148,y+478,128,44),"Previous",landHistory.Count>0?PreviousLand:null);
        Button(new(x+288,y+478,266,44),"Generate another",RerollLand,padDefault:d.Preset!=LandPreset.Flat);
        Button(new(x+566,y+478,306,44),d.Preset==LandPreset.Flat?"Draw track":"Use this terrain",UseLand,"draw",true,padDefault:d.Preset==LandPreset.Flat);
    }

    V brushCentre;
    LandTool brushTool;
    int brushSize=1,brushStrength=1;
    static readonly float[] BrushRadii=[20,50,100,180],BrushSteps=[.5f,2,5,10];
    void StartSculpt()
    {
        brushCentre=centre;
        SetMode(Mode.Sculpt);
    }

    void SculptAt(V p)
    {
        var next=track.Copy();
        if(!LandRecipe.Stamp(next,p,brushTool,BrushRadii[brushSize],BrushSteps[brushStrength]))
        {
            string reason=next.Sculpt?.Count>=LandRecipe.StrokeLimit ? "stroke limit reached" :
                LandRecipe.OnWater(next,p) ? "point is on water" : "invalid terrain bounds";
            LogDesign($"Terrain edit rejected · tool={brushTool} · reason={reason}");
            Notify("Choose dry land and check the terrain edit limit");
            return;
        }
        brushCentre=p;
        Change(()=>track=next);
        LogDesign($"Terrain edit · tool={brushTool} radius={Number(BrushRadii[brushSize])}m step={Number(BrushSteps[brushStrength])}m · strokes={next.Sculpt?.Count??0}");
    }

    int LakeSpan=>layout.Conflict is {Kind:ConflictKind.WaterSpan} conflict?conflict.First:selected;
    void BridgeLake()
    {
        int span=LakeSpan;
        bool repair=span>=0 && span<track.Points.Count && track.Points[span].WaterBridge;
        string modeLabel=repair?"repair":"manual";
        if(!WaterBridge.TryBuild(track,span,out var next,out string error,out int adjusted))
        {
            LogDesign($"Bridge rejected · span={span+1} · mode={modeLabel} · reason={error}");
            Notify(error);
            return;
        }
        int end=(span+1)%next.Points.Count;
        Change(()=>track=next);
        BridgeCue();
        LogDesign($"Bridge {(repair?"repaired":"built")} · span={span+1}-{end+1} · mode={modeLabel} · deck={Number(next.Points[span].Elevation)}m · adjusted={adjusted}");
        Notify(repair
            ? $"Bridge {span+1:00}–{end+1:00} repaired · {adjusted} point(s) adjusted (single Undo)"
            : $"Bridge {span+1:00}–{end+1:00} built · Check both approaches in 3D");
    }

    bool SculptKey(Key key)
    {
        if(key==Key.Y && mode!=Mode.Sculpt) { StartSculpt(); return true; }
        if(mode!=Mode.Sculpt) return false;
        float step=BrushRadii[brushSize]*.5f;
        switch(key)
        {
            case Key.Left: brushCentre.X-=step; break;
            case Key.Right: brushCentre.X+=step; break;
            case Key.Up: brushCentre.Y-=step; break;
            case Key.Down: brushCentre.Y+=step; break;
            case Key.Bracketleft: brushTool=(LandTool)(((int)brushTool+3)%4); break;
            case Key.Bracketright: brushTool=(LandTool)(((int)brushTool+1)%4); break;
            case Key.End: brushStrength=(brushStrength+1)%4; break;
            case Key.Space: brushSize=(brushSize+1)%4; break;
            case Key.Enter: case Key.KpEnter: SculptAt(brushCentre); break;
            case Key.J: BridgeLake(); break;
            case Key.V: SetMode(track.Closed?Mode.Edit:Mode.Draw); break;
            default: return false;
        }
        brushCentre=V.Clamp(brushCentre,new(-6000),new(6000));
        QueueRedraw();
        return true;
    }

    string TerrainPrompt()
    {
        if(track.Land==null && track.Props is not {Count:>0} || !Canvas.HasPoint(pointer)) return track.Points.Count<3
            ?"Click to place each point":"Click the first point or press Enter to close";
        var p=Snap(Ground(pointer),Input.IsKeyPressed(Key.Shift));
        if(LandRecipe.OnWater(track,p)) return "Water · Move onto dry land on the far bank to build a bridge";
        float h=LandRecipe.Ground(track,p);
        if(track.Points.Count==0) return $"First point  ·  {Number(h)} m elevation";
        var from=track.Points[^1];
        float run=V.Distance(from.Position,p);
        if(run<6) return "Keep points at least 6 m apart";
        if(WaterBridge.CrossesLine(track,from.Position,p,track.Width,out string? warning))
            return warning ?? "Lake bridge ready  ·  Click to build elevated crossing automatically";
        return $"Next point   {Number(h)} m    ·    Grade   {(h-from.Elevation)/run:+0.0%;-0.0%;0%}";
    }

    void DrawLakeCrossingPreview()
    {
        if(mode!=Mode.Draw || track.Closed || track.Points.Count==0 || !Canvas.HasPoint(pointer) || drag!=Drag.None) return;
        var p=Snap(Ground(pointer),Input.IsKeyPressed(Key.Shift));
        var from=track.Points[^1].Position;
        if(V.DistanceSquared(from,p)<36) return;
        Vector2 a=Project(from), b=Project(p);
        bool crosses=WaterBridge.CrossesLine(track,from,p,track.Width,out string? warning);
        bool onWater=LandRecipe.OnWater(track,p);
        if(!crosses && !onWater)
        {
            DrawDashedLine(a,b,new Color(Text,.35f),1.6f,7);
            return;
        }
        bool ok=crosses && !onWater && warning==null;
        Color tint=ok?new Color("5ce2f2"):Warning;
        DrawLine(a,b,Shade,ok?7f:5f,true);
        DrawDashedLine(a,b,tint,ok?3.5f:2.5f,8);
        Dot(b,ok?7:6,tint);
    }

    void DrawBrush()
    {
        Vector2 point=Project(brushCentre);
        if(!Canvas.HasPoint(point)) return;
        DrawCircle(point,BrushRadii[brushSize]*zoom,new Color("ffffff30"));
        DrawArc(point,BrushRadii[brushSize]*zoom,0,Mathf.Tau,48,Text,2,true);
        DrawCircle(point,3,Text);
    }

    void DrawSculpt(float x,float y,float w)
    {
        Label("SHAPE THE LAND",x,y+9,13,High,bold);
        Choice(new(x,y+30,w,38),["Raise","Lower","Smooth","Level"],(int)brushTool,i=>brushTool=(LandTool)i);
        Label("Radius  ·  metres",x,y+88,13,Text);
        Choice(new(x,y+104,w,38),["20","50","100","180"],brushSize,i=>brushSize=i);
        Label("Strength  ·  metres per press",x,y+162,13,Text);
        Choice(new(x,y+178,w,38),["0.5","2","5","10"],brushStrength,i=>brushStrength=i);
        Label(usingPad?"D-pad move  ·  LB / RB tool":"Arrows move  ·  [ / ] tool",x,y+240,13,Dim);
        Label(usingPad?"A stamp  ·  X size  ·  LS depth":"Enter stamp · Space size · End depth",x,y+262,13,Dim);
        Label($"Ground  {Number(LandRecipe.Ground(track,brushCentre))} m",x,y+286,14,Text,bold);
        Button(new(x,y+310,w,38),"Bridge lake   ·   "+(usingPad?"Y":"J"),BridgeLake);
        Button(new(x,y+360,w,38),"Done",()=>SculptKey(Key.V),primary:true);
    }
}
