using Godot;
using System;
using System.Linq;

namespace TrackLab;

public partial class CircuitWorld
{
    internal void SetKerbPaint(uint? stripe,uint? band,uint? accent,KerbPattern pattern,bool emblem,KerbMark mark)
    {
        static Vector3 Rgb(uint v) => new((v>>16)/255f,((v>>8)&255)/255f,(v&255)/255f);
        _finish.SetShaderParameter("kerb_stripe",stripe is uint a ? Rgb(a) : new Vector3(.94f,.19f,.16f));
        _finish.SetShaderParameter("kerb_band",band is uint b ? Rgb(b) : new Vector3(.99f,.97f,.92f));
        _finish.SetShaderParameter("kerb_accent",Rgb(accent??Circuit.DefaultAccent));
        _finish.SetShaderParameter("kerb_pattern",(int)pattern);
        _finish.SetShaderParameter("kerb_emblem",emblem);
        _finish.SetShaderParameter("kerb_mark",(int)mark);
        // A custom palette, including an unsaved preview, replaces the venue markings.
        _finish.SetShaderParameter("daytona_kerbs",_daytona && pattern==KerbPattern.Classic && !emblem &&
            (stripe,band) is (Daytona.Blue,Daytona.Yellow) or (Daytona.Yellow,Circuit.DefaultBand));
    }
}

public partial class Studio
{
    static readonly (string Name,uint Rgb)[] KerbPaints = [
        ("Red",Circuit.DefaultStripe),("Blue",0x1464da),("Black",0x161b22),("White",Circuit.DefaultBand),
        ("Yellow",Circuit.DefaultAccent),("Orange",0xff8126),("Green",0x17865e),("Teal",0x00bfb6),
        ("Sky",0x6ac9ff),("Purple",0x793acf),("Pink",0xf34691),("Silver",0xa9b8c2)
    ];
    readonly record struct KerbStyle(uint? Stripe,uint? Band,uint? Accent,KerbPattern Pattern,bool Emblem,
        CircuitFlag Flag=default,KerbMark Mark=default)
    {
        internal static KerbStyle From(Circuit c)=>new(c.KerbStripe,c.KerbBand,c.KerbAccent,c.Pattern,c.KerbEmblem,c.Flag,c.KerbMark);
    }
    static string FlagLabel(CircuitFlag flag)=>flag switch
    {
        CircuitFlag.None=>"No flag", CircuitFlag.SouthAfrica=>"South Africa", _=>flag.ToString()
    };
    static bool ClubFlag(CircuitFlag flag)=>flag is >=CircuitFlag.Vertical and <=CircuitFlag.Chequer
        or >=CircuitFlag.Apex and <=CircuitFlag.Compass;
    static readonly CircuitFlag[] FlagOptions=Enum.GetValues<CircuitFlag>()
        .OrderBy(f=>f==CircuitFlag.None ? 0 : ClubFlag(f) ? 1 : 2)
        .ThenBy(f=>f.ToString(),StringComparer.Ordinal).ToArray();
    static readonly KerbMark[] MarkOptions=Enum.GetValues<KerbMark>();
    readonly Vector2[] flagTriangle=new Vector2[3];
    bool browsingFlags;
    KerbStyle kerbStyle;
    static Color KerbColour(uint rgb) => Color.Color8((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb);

    // Same longitudinal intervals as the road shader. Even the toolbar
    // thumbnail shows one complete repeat of the selected paint.
    void KerbSample(Rect2 area,KerbStyle style,int repeats)
    {
        var stripe=KerbColour(style.Stripe??Circuit.DefaultStripe);
        var band=KerbColour(style.Band??Circuit.DefaultBand);
        var accent=KerbColour(style.Accent??Circuit.DefaultAccent);
        float width=area.Size.X/repeats,metre=width/(style.Pattern==KerbPattern.Classic?8:12);
        Box(area,band);
        for(int i=0;i<repeats;i++)
        {
            float left=area.Position.X+i*width;
            void Block(float from,float length,Color colour) =>
                Box(new(left+from*metre,area.Position.Y,length*metre,area.Size.Y),colour);
            float mark=2;
            if(style.Pattern==KerbPattern.Classic) Block(4,4,stripe);
            else if(style.Pattern==KerbPattern.Tricolour)
            {
                Block(0,4,stripe);
                Block(8,4,accent);
                mark=10;
            }
            else
            {
                for(int s=0;s<4;s++) Block(s*1.5f,.85f,stripe);
                Block(7,3,accent);
                mark=8.5f;
            }
            if(!style.Emblem) continue;
            var background=style.Pattern==KerbPattern.Classic?band:accent;
            var ink=background.Luminance>.55f?Colors.Black:Colors.White;
            float cx=left+mark*metre,cy=area.GetCenter().Y,h=Math.Min(area.Size.Y*.28f,metre);
            float stroke=Math.Max(1,.34f*h);
            void Stroke(float x,float y,float endX,float endY)=>Line(cx+x*h,cy+y*h,cx+endX*h,cy+endY*h,ink,stroke);
            switch(style.Mark)
            {
                case KerbMark.Chevron:
                    Stroke(-.48f,-1,.48f,0); Stroke(.48f,0,-.48f,1); break;
                case KerbMark.Diamond:
                    Stroke(-.8f,0,0,-.8f); Stroke(0,-.8f,.8f,0);
                    Stroke(.8f,0,0,.8f); Stroke(0,.8f,-.8f,0); break;
                case KerbMark.Bolt:
                    Stroke(.52f,-1,-.28f,0); Stroke(-.28f,0,.28f,0); Stroke(.28f,0,-.52f,1); break;
                case KerbMark.Chequer:
                    Box(new(cx-h,cy-h,h,h),ink); Box(new(cx,cy,h,h),ink); break;
                case KerbMark.Ring:
                    DrawCircle(new(cx,cy),.72f*h,ink,false,stroke,true); break;
                default:
                    Stroke(-.76f,1,.04f,-1); Stroke(-.04f,1,.76f,-1); break;
            }
        }
    }

    void OpenKerbPaint()
    {
        if(!Plan || drag!=Drag.None) return;
        browsingFlags=false;
        kerbStyle=KerbStyle.From(track);
        Open(Dialog.KerbPaint);
    }

    void PreviewPaint(KerbStyle paint)
    {
        kerbStyle=paint;
        world.SetKerbPaint(paint.Stripe,paint.Band,paint.Accent,paint.Pattern,paint.Emblem,paint.Mark);
        QueueRedraw();
    }

    void ApplyPaint()
    {
        if(KerbStyle.From(track)!=kerbStyle)
            Change("Kerb paint",()=>
            {
                track.KerbStripe=kerbStyle.Stripe;
                track.KerbBand=kerbStyle.Band;
                track.KerbAccent=kerbStyle.Accent;
                track.Pattern=kerbStyle.Pattern;
                track.KerbEmblem=kerbStyle.Emblem;
                track.KerbMark=kerbStyle.Mark;
                track.Flag=kerbStyle.Flag;
            },$"pattern={kerbStyle.Pattern} emblem={kerbStyle.Emblem} mark={kerbStyle.Mark} flag={kerbStyle.Flag}");
        Open(Dialog.None);
    }

    void DrawCircuitFlag(float x,float y)
    {
        var flag=kerbStyle.Flag;
        int index=Array.IndexOf(FlagOptions,flag);
        void Step(int delta)
        {
            // Repeated clicks may arrive before the next draw pass.
            int current=Array.IndexOf(FlagOptions,kerbStyle.Flag);
            PreviewPaint(kerbStyle with {Flag=FlagOptions[(current+delta+FlagOptions.Length)%FlagOptions.Length]});
        }
        Button(new(x,y-18,108,36),browsingFlags?"Paint colours":"Browse flags",
            ()=>{ browsingFlags=!browsingFlags; QueueRedraw(); },primary:browsingFlags);
        DrawBadge(new(x+120,y-15,48,30),kerbStyle);
        Button(new(x+204,y-18,44,36),"‹",()=>Step(-1),hint:"Previous circuit flag");
        Label(FlagLabel(flag),x+267,y,15,Text,bold);
        Label($"{index+1} / {FlagOptions.Length}",x+497,y,13,Dim,medium,1);
        Button(new(x+516,y-18,44,36),"›",()=>Step(1),hint:"Next circuit flag");
    }

    void FlagGrid(float x,float y)
    {
        for(int i=0;i<FlagOptions.Length;i++)
        {
            CircuitFlag flag=FlagOptions[i];
            var area=new Rect2(x+i%9*62,y+i/9*41,59,38);
            bool selected=flag==kerbStyle.Flag;
            Box(area,selected?Accent:Hot(area)?Divider:Hover,6);
            DrawBadge(new(area.GetCenter()-new Vector2(21,14),new Vector2(42,28)),kerbStyle with {Flag=flag});
            Register(area,()=>
            {
                browsingFlags=false;
                PreviewPaint(kerbStyle with {Flag=flag});
            },FlagLabel(flag),PadFocus.Item);
        }
    }

    float TrackBadge(float x,float y)
    {
        if(track.Flag==CircuitFlag.None) return 0;
        DrawBadge(new(x,y-10,30,20),KerbStyle.From(track));
        return 42;
    }

    void DrawBadge(Rect2 badge,KerbStyle paint)
    {
        var flag=paint.Flag;
        Box(badge.Grow(3),Ink,3);
        Vector2 At(System.Numerics.Vector2 p)=>badge.Position+new Vector2(p.X,p.Y)*badge.Size;
        void Triangle(Vector2 a,Vector2 b,Vector2 c,Color colour)
        {
            if(Math.Abs((b-a).Cross(c-a))<.001f) return;
            flagTriangle[0]=a;
            flagTriangle[1]=b;
            flagTriangle[2]=c;
            DrawColoredPolygon(flagTriangle,colour);
        }
        CircuitFlags.Paint(flag,paint.Stripe,paint.Band,paint.Accent,(a,b,c,d,rgb)=>
        {
            Triangle(At(a),At(b),At(c),KerbColour(rgb));
            Triangle(At(a),At(c),At(d),KerbColour(rgb));
        });
        if(flag==CircuitFlag.None) Line(badge.Position.X+2,badge.End.Y-2,badge.End.X-2,badge.Position.Y+2,Dim,2);
    }

    void DrawKerbPaint()
    {
        var panel=new Rect2((Size-new Vector2(612,560))/2,new(612,560));
        Register(panel);
        FloatBox(panel,15);
        Box(panel,Panel,15);
        float x=panel.Position.X+26,y=panel.Position.Y;
        Label("Kerbs & flag",x,y+35,23,Text,bold);
        void ChangeMark(int delta)=>PreviewPaint(kerbStyle with { Emblem=true,
            Mark=MarkOptions[((int)kerbStyle.Mark+delta+MarkOptions.Length)%MarkOptions.Length] });
        Button(new(x+166,y+17,36,36),"‹",()=>ChangeMark(-1),hint:"Previous kerb emblem");
        Toggle(x+212,y+35,168,kerbStyle.Emblem?kerbStyle.Mark.ToString():"Emblem",kerbStyle.Emblem,
            ()=>PreviewPaint(kerbStyle with {Emblem=!kerbStyle.Emblem}));
        Button(new(x+390,y+17,36,36),"›",()=>ChangeMark(1),hint:"Next kerb emblem");
        Button(new(x+440,y+17,120,36),"Reset all",()=>{ browsingFlags=false; PreviewPaint(default); });
        void Pattern(float left,KerbPattern pattern,string name,string hint)
        {
            Button(new(x+left,y+68,180,38),name,()=>PreviewPaint(kerbStyle with {Pattern=pattern}),
                primary:kerbStyle.Pattern==pattern,hint:hint);
        }
        Pattern(0,KerbPattern.Classic,"Classic","Two alternating colours");
        Pattern(190,KerbPattern.Tricolour,"Tricolour","Three equal blocks");
        Pattern(380,KerbPattern.Grouped,"Grouped   4 + 1","Four short stripes and one long accent");
        KerbSample(new(x,y+122,560,38),kerbStyle,4);
        Box(new(x,y+160,560,5),Ink);
        Box(new(x,y+165,560,4),Colors.White);

        void Palette(float top,string title,uint current,uint fallback,Func<uint?,KerbStyle> set)
        {
            string name=Array.Find(KerbPaints,p=>p.Rgb==current).Name??$"#{current:X6}";
            Label(title,x,top,15,Text,bold);
            Label(name,x+560,top,14,Dim,bold,1);
            for(int i=0;i<KerbPaints.Length;i++)
            {
                var colour=KerbPaints[i];
                var rect=new Rect2(x+i*47,top+18,43,43);
                bool selected=colour.Rgb==current;
                Box(rect,selected?Text:Hot(rect)?Hover:Ink,7);
                Box(rect.Grow(-4),KerbColour(colour.Rgb),4);
                if(selected)
                {
                    Dot(rect.GetCenter(),8,Colors.Black);
                    Dot(rect.GetCenter(),4,Colors.White);
                }
                Register(rect,()=>PreviewPaint(set(colour.Rgb==fallback?null:colour.Rgb)),
                    title+" · "+colour.Name,pad:PadFocus.Item);
            }
        }
        uint a=kerbStyle.Stripe??Circuit.DefaultStripe,b=kerbStyle.Band??Circuit.DefaultBand;
        uint c=kerbStyle.Accent??Circuit.DefaultAccent;
        bool classic=kerbStyle.Pattern==KerbPattern.Classic;
        if(browsingFlags)
        {
            Box(new(x,y+117,560,300),Panel);
            FlagGrid(x,y+122);
        }
        else
        {
            Palette(y+193,"Stripe",a,Circuit.DefaultStripe,v=>kerbStyle with {Stripe=v});
            Palette(y+275,"Band",b,Circuit.DefaultBand,v=>kerbStyle with {Band=v});
            if(!classic || ClubFlag(kerbStyle.Flag))
                Palette(y+357,"Accent",c,Circuit.DefaultAccent,v=>kerbStyle with {Accent=v});
            else
            {
                Box(new(x,y+357,560,58),Ink,7);
                Label("Accent",x+16,y+386,15,Dim,bold);
                Label("Choose Tricolour or Grouped to add a third colour.",x+544,y+386,14,Dim,medium,1);
            }
        }
        DrawCircuitFlag(x,y+449);
        bool low=Math.Abs(KerbColour(a).Luminance-KerbColour(b).Luminance)<.20f;
        string tip=a==b?"Choose different colours for the stripe and band.":
            low?"Low contrast. Try a lighter stripe or band.":"Paint leaves the white track limit and grip unchanged.";
        Label(tip,x,y+484,14,low?Warning:Dim);
        Button(new(x,y+500,171,42),"Cancel",CancelDialog);
        Button(new(x+183,y+500,377,42),"Apply to circuit",a==b?null:ApplyPaint,primary:a!=b,padDefault:true);
    }
}
