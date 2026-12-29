using Godot;
using System;
using System.Collections.Generic;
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
        PreviewLand(LandRecipe.Create(LandPreset.Flat,Random.Shared.Next()),false);
    }

    void PreviewLand(LandRecipe recipe,bool remember=true)
    {
        if(remember && recipe!=landDraft)
        {
            if(landHistory.Count==32) landHistory.RemoveAt(0);
            landHistory.Add(landDraft);
        }
        if(recipe.Preset!=landDraft.Preset) padArea=default;
        landDraft=recipe;
        landHint="";
        var c=recipe.NewCircuit();
        // One small, synchronous relief map per change. No document edits or queued jobs.
        const int n=120;
        byte[] rgb=new byte[n*n*3];
        Span<LandRecipe.Basin> lakes=stackalloc LandRecipe.Basin[recipe.Lakes];
        for(int i=0;i<lakes.Length;i++) lakes[i]=new(c,c.Props![i]);
        Span<float> previous=stackalloc float[n];
        Color low=new("537e53"),high=new("cebe82"),water=new("3b9eb6");
        float min=100,max=-100;
        var rng=new Random(recipe.Seed);
        for(int j=0;j<n;j++)
        for(int i=n-1;i>=0;i--)
        {
            V p=new(i*10-595,j*10-595);
            float h=recipe.Height(p);
            bool wet=false;
            foreach(var lake in lakes)
            {
                h=lake.Shape(p,h);
                wet|=lake.Wet(p);
            }
            min=Math.Min(min,h);
            max=Math.Max(max,h);
            float slope=i==0 || j==0?0:previous[i-1]-h;
            previous[i]=h;
            Color color=low.Lerp(high,Math.Clamp(.42f+h/38,0,1))*Math.Clamp(1+.2f*slope,.55f,1.3f);
            if(i>0 && j>0 && MathF.Floor(h/4)!=MathF.Floor(previous[i-1]/4)) color=color.Darkened(.22f);
            if(rng.Next(24)<recipe.Trees*recipe.Trees) color=color.Darkened(.38f);
            if(wet) color=water;
            int k=(j*n+i)*3;
            rgb[k]=(byte)color.R8; rgb[k+1]=(byte)color.G8; rgb[k+2]=(byte)color.B8;
        }
        using var img=Image.CreateFromData(n,n,false,Image.Format.Rgb8,rgb);
        if(landPreview==null) landPreview=ImageTexture.CreateFromImage(img);
        else landPreview.Update(img);
        landHint=$"1.2 km square   ·   {Number(min)} to {Number(max)} m   ·   Tree cover preview";
        QueueRedraw();
    }

    void RerollLand()
    {
        int seed;
        do seed=Random.Shared.Next(); while(seed==landDraft.Seed || landHistory.Exists(r=>r.Seed==seed));
        PreviewLand(landDraft with {Seed=seed});
    }

    void PreviousLand()
    {
        if(landHistory.Count==0) return;
        var previous=landHistory[^1];
        landHistory.RemoveAt(landHistory.Count-1);
        PreviewLand(previous,false);
    }

    void UseLand()
    {
        var circuit=landDraft.NewCircuit();
        Open(Dialog.None);
        Switch(circuit);
    }

    Rect2 LandscapePanel => new((Size-new Vector2(800,510))*.5f,new Vector2(800,510));

    void DrawLandscape()
    {
        Rect2 panel=LandscapePanel;
        float x=panel.Position.X,y=panel.Position.Y;
        Box(panel,Panel,14);
        Register(panel);
        Label("New circuit",x+26,y+34,23,Text,bold);
        Label("Choose your starting terrain",x+195,y+35,15,Dim);
        IconButton(new(x+740,y+15,36,36),"close",CancelDialog,"Cancel");
        var d=landDraft;
        Choice(new(x+26,y+64,748,40),["Flat","Rolling","Lakeside","Ridge","Forest"],(int)d.Preset,
            v=>PreviewLand(LandRecipe.Create((LandPreset)v,d.Seed)));
        DrawTextureRect(landPreview!,new(x+26,y+120,268,268),false);
        float l=x+316;
        void Row(int index,string title,string[] choices,int value,Action<int> change)
        {
            float top=y+120+index*51;
            Label(title,l,top+19,14,Text,bold);
            Choice(new(l+90,top,368,38),choices,value,change);
        }
        Row(0,"Hills",["None","Gentle","Rolling","Steep"],d.Hills,i=>PreviewLand(d with {Hills=i}));
        Row(1,"Trees",["None","Sparse","Grove","Dense"],d.Trees,i=>PreviewLand(d with {Trees=i}));
        Row(2,"Lakes",["None","1","2","3"],d.Lakes,i=>PreviewLand(d with {Lakes=i}));
        Row(3,"Lake size",["Pond","Medium","Large","Mixed"],d.Size,i=>PreviewLand(d with {Size=i}));
        Label("TERRAIN CODE",l,y+339,12,High,bold);
        Label(d.Code,l,y+367,15,Text,bold);
        Button(new(l+250,y+346,96,39),"Copy",()=>{ DisplayServer.ClipboardSet(landDraft.Code); landHint="Terrain code copied"; });
        Button(new(l+356,y+346,102,39),"Paste",()=>{
            if(LandRecipe.TryParse(DisplayServer.ClipboardGet(),out var parsed)) PreviewLand(parsed);
            else landHint="Invalid terrain code. Copy a full TL1 code and try again.";
        });
        Label(landHint,x+26,y+411,14,Dim);
        Button(new(x+26,y+444,102,42),"Cancel",CancelDialog,bare:true);
        Button(new(x+151,y+444,119,42),"Previous",landHistory.Count>0?PreviousLand:null);
        Button(new(x+280,y+444,223,42),"Generate another",RerollLand,padDefault:d.Preset!=LandPreset.Flat);
        Button(new(x+516,y+444,258,42),d.Preset==LandPreset.Flat?"Draw track":"Use this terrain",UseLand,"draw",true,padDefault:d.Preset==LandPreset.Flat);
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
        { Notify("Choose dry land and check the terrain edit limit"); return; }
        brushCentre=p;
        Change(()=>track=next);
    }

    int LakeSpan=>layout.Conflict is {Kind:ConflictKind.WaterSpan} conflict?conflict.First:selected;
    void BridgeLake()
    {
        if(!WaterBridge.TryBuild(track,LakeSpan,out var next,out string error)) { Notify(error); return; }
        Change(()=>track=next);
        Notify("Bridge built · Check both approaches in 3D");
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
        if(track.Land==null || !Canvas.HasPoint(pointer)) return track.Points.Count<3
            ?"Click to place each point":"Click the first point or press Enter to close";
        var p=Snap(Ground(pointer),Input.IsKeyPressed(Key.Shift));
        if(LandRecipe.OnWater(track,p)) return "Water · Place bridge ends on dry land either side";
        float h=LandRecipe.Ground(track,p);
        if(track.Points.Count==0) return $"First point  ·  {Number(h)} m elevation";
        var from=track.Points[^1];
        float run=V.Distance(from.Position,p);
        if(run<6) return "Keep points at least 6 m apart";
        return $"Next point   {Number(h)} m    ·    Grade   {(h-from.Elevation)/run:+0.0%;-0.0%;0%}";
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
