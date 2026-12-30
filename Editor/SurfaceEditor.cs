using Godot;
using System;
using System.Linq;

namespace TrackLab;

public partial class Studio
{
    static readonly string[] CircuitFinishes=["Auto","Asphalt","Fresh","Worn","Patched","Concrete"];
    static readonly string[] SectionFinishes=["Inherit","Asphalt","Fresh","Worn","Patched","Concrete"];
    static readonly string[] StripNames=["Full width","Left","Centre","Right"];
    Circuit pavingDraft=null!;
    ImageTexture? pavingImage;
    int[] pavingSections=[];
    int pavingSection,pavingStart,pavingEnd;
    int PavingKnot=>pavingSections[pavingSection];

    void OpenPaving()
    {
        if(layout.Road.Length<2)
        {
            LogDesign("Surface edit rejected · reason=fewer than 2 points");
            Notify("Place two points to choose a road surface");
            return;
        }
        pavingDraft=track.Copy();
        pavingSections=layout.Road.SkipLast(1).Select(s=>s.Segment).Distinct().ToArray();
        pavingSection=Math.Max(0,Array.IndexOf(pavingSections,selected));
        Open(Dialog.Paving);
        PreviewPaving();
    }

    void StepPaving(int step)
    {
        pavingSection=(pavingSection+step+pavingSections.Length)%pavingSections.Length;
        PreviewPaving();
    }

    void ApplyPaving()
    {
        selected=PavingKnot;
        if(track.Paving!=pavingDraft.Paving || track.PatchSeed!=pavingDraft.PatchSeed ||
            track.DressingSeed!=pavingDraft.DressingSeed ||
            !track.Points.SequenceEqual(pavingDraft.Points))
        {
            int overrides=pavingDraft.Points.Count(k=>k.Paving!=RoadFinish.Auto);
            Change("Surface edit",()=>
            {
                track.Paving=pavingDraft.Paving;
                track.PatchSeed=pavingDraft.PatchSeed;
                track.DressingSeed=pavingDraft.DressingSeed;
                track.Points=pavingDraft.Points;
            },$"finish={pavingDraft.Paving} patchSeed={pavingDraft.PatchSeed} dressingSeed={pavingDraft.DressingSeed} overrides={overrides}");
        }
        Open(Dialog.None);
    }

    // Unroll the selected section from bottom to top. Sample the same finish
    // and repair pattern as the road, rebuilding the texture only after edits.
    void PreviewPaving()
    {
        var road=layout.Road;
        pavingStart=Array.FindIndex(road,s=>s.Segment==PavingKnot);
        pavingEnd=pavingStart+1;
        while(pavingEnd<road.Length-1 && road[pavingEnd].Segment==PavingKnot) pavingEnd++;
        const int across=120,along=160;
        using var sample=Image.CreateEmpty(across,along,false,Image.Format.Rgb8);
        float start=road[pavingStart].Distance,length=road[pavingEnd].Distance-start;
        int at=pavingStart;
        for(int row=0;row<along;row++)
        {
            float distance=start+(row+.5f)*length/along;
            while(at+1<pavingEnd && road[at+1].Distance<=distance) at++;
            for(int col=0;col<across;col++)
            {
                float offset=((col+.5f)/across-.5f)*road[at].Width;
                var surface=RoadPaving.At(pavingDraft,road[at],distance,offset);
                float tone=surface switch
                {
                    RoadFinish.Fresh=>.21f,
                    RoadFinish.Patched=>.17f,
                    RoadFinish.Worn=>.48f,
                    RoadFinish.Concrete=>.70f,
                    _=>.34f
                };
                if(surface==RoadFinish.Concrete && (col==across/2 || RoadPaving.JointDistance(distance)<Math.Min(.5f,length/(2*along)))) tone-=.24f;
                tone+=((col*73+row*47+col*row*31)%17-8)*.003f;
                sample.SetPixel(col,along-row-1,new Color(tone,tone,tone+.015f));
            }
        }
        if(pavingImage==null) pavingImage=ImageTexture.CreateFromImage(sample);
        else pavingImage.Update(sample);
        QueueRedraw();
    }

    Rect2 PavingPanel
    {
        get
        {
            Vector2 size=new(736,Math.Clamp(Size.Y-24,510,568));
            return new((Size-size)/2,size);
        }
    }

    void DrawPaving()
    {
        Rect2 panel=PavingPanel;
        Vector2 size=panel.Size;
        Register(panel);
        FloatBox(panel,15);
        Box(panel,Panel,15);
        float x=panel.Position.X+26,y=panel.Position.Y,w=size.X-52,r=x+w;
        Label("Road surface",x,y+34,23,Text,bold);
        Button(new(r-276,y+16,70,36),"Prev",()=>StepPaving(-1),hint:"Previous section");
        Label($"Point {PavingKnot+1} of {pavingDraft.Points.Count}",r-138,y+34,14,Text,bold,.5f);
        Button(new(r-70,y+16,70,36),"Next",()=>StepPaving(1),hint:"Next section");

        var road=layout.Road;
        var points=pavingDraft.Points;
        var knot=points[PavingKnot];
        float previewHeight=size.Y-398;
        Rect2 map=new(x,y+64,374,previewHeight),sample=new(x+386,y+64,298,previewHeight);
        Box(map,Ink,8);
        Box(sample,Ink,8);
        var (lo,hi)=Bounds(layout);
        float scale=Math.Min((map.Size.X-34)/Math.Max(1,hi.X-lo.X),(map.Size.Y-34)/Math.Max(1,hi.Y-lo.Y));
        Vector2 At(int i)=>map.GetCenter()+Screen(road[i].Position-(lo+hi)*.5f)*scale;
        for(int i=0;i<road.Length-1;i+=5)
            DrawLine(At(i),At(Math.Min(i+5,road.Length-1)),Dim,2.4f,true);
        for(int i=pavingStart;i<pavingEnd;i++)
            DrawLine(At(i),At(i+1),Accent,5,true);
        Dot(At(pavingStart),6,Ink);
        Dot(At(pavingStart),4,High);
        Register(map,()=>
        {
            int nearest=0;
            float best=float.MaxValue;
            for(int i=0;i<road.Length-1;i++)
            {
                float distance=At(i).DistanceSquaredTo(pointer);
                if(distance<best) { best=distance; nearest=i; }
            }
            pavingSection=Array.IndexOf(pavingSections,road[nearest].Segment);
            PreviewPaving();
        },"Choose a section on the map");
        Rect2 swatch=sample.Grow(-10);
        DrawTextureRect(pavingImage,swatch,false);
        float third=swatch.Size.X/3;
        for(int col=1;col<3;col++)
        {
            float left=swatch.Position.X+third*col;
            Line(left,swatch.Position.Y,left,swatch.End.Y,new Color(1,1,1,.35f));
        }
        Rect2 strip=swatch;
        if(knot.Strip!=RoadStrip.Full)
            strip=new(swatch.Position.X+((int)knot.Strip-1)*third,swatch.Position.Y,third,swatch.Size.Y);
        DrawRect(strip,Accent,false,3);
        float metres=road[pavingEnd].Distance-road[pavingStart].Distance;
        y+=previewHeight-170;
        Label($"{metres:0} m    ·    "+(usingPad?"LB / RB":"PgUp / PgDn")+"   Change section",x,y+253,13,Dim);
        Label("Travel ↑    ·    Left   /   Centre   /   Right",sample.GetCenter().X,y+253,13,Dim,medium,.5f);

        Label("Whole circuit",x,y+288,15,Text,bold);
        Label(pavingDraft.Paving==RoadFinish.Auto?$"Venue finish here   ·   {RoadPaving.Base(pavingDraft,road[pavingStart])}":
            "Auto uses the venue surface.",r,y+288,13,Dim,medium,1);
        Choice(new(x,y+304,w,39),CircuitFinishes,(int)pavingDraft.Paving,n=>{
            pavingDraft.Paving=(RoadFinish)n;
            PreviewPaving();
        },true);
        Label("Selected section",x,y+367,15,Text,bold);
        Label("Inherit follows the whole circuit.",r,y+367,13,Dim,medium,1);
        Choice(new(x,y+383,w,39),SectionFinishes,(int)knot.Paving,n=>{
            points[PavingKnot]=points[PavingKnot] with {Paving=(RoadFinish)n,Strip=n==0?RoadStrip.Full:points[PavingKnot].Strip};
            PreviewPaving();
        });
        Label("Strip",x,y+452,14,Text,bold);
        if(knot.Paving==RoadFinish.Auto)
            Label("Choose a section finish to apply a strip.",x+68,y+452,14,Dim);
        else
            Choice(new(x+68,y+433,w-68,38),StripNames,(int)knot.Strip,n=>{
                points[PavingKnot]=points[PavingKnot] with {Strip=(RoadStrip)n};
                PreviewPaving();
            });
        Line(x,y+491,r,y+491,Divider);
        Button(new(x,y+506,158,40),"Shuffle repairs",()=>{
            pavingDraft.PatchSeed=unchecked((byte)(pavingDraft.PatchSeed+1));
            PreviewPaving();
        },hint:"Move repairs. This changes wet grip and starts separate lap records.");
        Button(new(x+170,y+506,150,40),"Shuffle look",()=>{
            pavingDraft.DressingSeed=unchecked((byte)(pavingDraft.DressingSeed+1));
            PreviewPaving();
        },hint:"Change textures without moving repairs or changing grip and lap records.");
        if(world.Imports.Surfaces is {} atlas)
        {
            int look=RoadPaving.Dressing(pavingDraft);
            int section=(int)(road[pavingStart].Distance/109);
            int swatchId=look+section*3;
            bool slab=(knot.Paving==RoadFinish.Auto?RoadPaving.Base(pavingDraft,road[pavingStart]):knot.Paving)==RoadFinish.Concrete;
            DrawTextureRectRegion(atlas,new(x+330,y+506,48,40),new(swatchId%(slab?5:8)*256+16,(slab?2:0)*256+16,224,224));
            DrawTextureRectRegion(atlas,new(x+384,y+506,48,40),new(look%8*256+16,3*256+16,224,224));
        }
        Button(new(r-226,y+506,100,40),"Cancel",CancelDialog);
        Button(new(r-112,y+506,112,40),"Apply",ApplyPaving,primary:true);
    }
}
