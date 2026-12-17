using Godot;
using System;

namespace TrackLab;

public partial class CircuitWorld
{
    internal void SetKerbPaint(uint? stripe,uint? band)
    {
        static Vector3 Rgb(uint v) => new((v>>16)/255f,((v>>8)&255)/255f,(v&255)/255f);
        _finish.SetShaderParameter("kerb_stripe",stripe is uint a ? Rgb(a) : new Vector3(.94f,.19f,.16f));
        _finish.SetShaderParameter("kerb_band",band is uint b ? Rgb(b) : new Vector3(.99f,.97f,.92f));
    }
}

public partial class Studio
{
    static readonly (string Name,uint Rgb)[] KerbPaints = [
        ("Red",Circuit.DefaultStripe),("Blue",0x1464da),("Black",0x161b22),("White",Circuit.DefaultBand),
        ("Yellow",0xffd833),("Orange",0xff8126),("Green",0x17865e),("Teal",0x00bfb6),
        ("Sky",0x6ac9ff),("Purple",0x793acf),("Pink",0xf34691),("Silver",0xa9b8c2)
    ];
    uint? stripePaint,bandPaint;
    static Color KerbColour(uint rgb) => Color.Color8((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb);

    void KerbSample(Rect2 area,uint? stripe,uint? band,int count)
    {
        float w=area.Size.X/count;
        for(int i=0;i<count;i++)
            Box(new(area.Position+new Vector2(i*w,0),new(w,area.Size.Y)),
                KerbColour(i%2==0?stripe??Circuit.DefaultStripe:band??Circuit.DefaultBand));
    }

    void OpenKerbPaint()
    {
        if(!Plan || drag!=Drag.None) return;
        stripePaint=track.KerbStripe;
        bandPaint=track.KerbBand;
        Open(Dialog.KerbPaint);
    }

    void PreviewPaint(uint? stripe,uint? band)
    {
        stripePaint=stripe==Circuit.DefaultStripe?null:stripe;
        bandPaint=band==Circuit.DefaultBand?null:band;
        world.SetKerbPaint(stripePaint,bandPaint);
        QueueRedraw();
    }

    void ApplyPaint()
    {
        if(track.KerbStripe!=stripePaint || track.KerbBand!=bandPaint)
            Change(()=>{ track.KerbStripe=stripePaint; track.KerbBand=bandPaint; });
        Open(Dialog.None);
    }

    void DrawKerbPaint()
    {
        var panel=new Rect2((Size-new Vector2(612,450))/2,new(612,450));
        Register(panel);
        FloatBox(panel,15);
        Box(panel,Panel,15);
        float x=panel.Position.X+26,y=panel.Position.Y;
        Label("Circuit kerbs",x,y+38,23,Text,bold);
        Button(new(x+424,y+20,136,36),"Reset colours",()=>PreviewPaint(null,null));
        KerbSample(new(x,y+72,560,36),stripePaint,bandPaint,14);
        Box(new(x,y+108,560,5),Ink);
        Box(new(x,y+113,560,4),Colors.White);

        void Palette(float top,string title,uint current,bool first)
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
                Register(rect,()=>PreviewPaint(first?colour.Rgb:stripePaint,first?bandPaint:colour.Rgb),
                    title+" · "+colour.Name,pad:PadFocus.Item);
            }
        }
        uint a=stripePaint??Circuit.DefaultStripe,b=bandPaint??Circuit.DefaultBand;
        Palette(y+149,"First stripe",a,true);
        Palette(y+240,"Second stripe",b,false);
        bool low=Math.Abs(KerbColour(a).Luminance-KerbColour(b).Luminance)<.20f;
        Label(low?"Low contrast. Try a lighter second stripe.":"The white track limit and grip stay the same.",
            x,y+340,14,low?Warning:Dim);
        Button(new(x,y+380,171,44),"Cancel",CancelDialog);
        Button(new(x+183,y+380,377,44),"Apply to circuit",a==b?null:ApplyPaint,primary:true,padDefault:true);
    }
}
