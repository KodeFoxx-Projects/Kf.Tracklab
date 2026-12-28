using System;
using System.Globalization;
using Godot;
using V = System.Numerics.Vector2;

namespace TrackLab;

// Two faces share one upload. The circuit, racing line and fixed labels
// are painted once. Each refresh restores those pixels before adding data.
internal sealed class GarageScreen
{
    const int Width=256, HeightPx=128;
    const uint Ink=0x091827, Panel=0x142e41, White=0xeaf8ff, Mint=0x53ffc1,
        Cyan=0x41dff5, Amber=0xffbc42, Coral=0xff504f;
    readonly byte[] pixels=new byte[Width*HeightPx*2*3];
    readonly byte[] background=new byte[Width*HeightPx*2*3];
    readonly Image image=new();
    readonly ImageTexture texture;
    Layout? course;
    RaceLine? line;
    V centre;
    float scale;
    int lastTick=-1;

    internal static Vector2 Size(bool large)=>large?new(1.78f,.89f):new(1.28f,.64f);
    internal static float Height(bool large)=>large?1.68f:1.56f;

    internal GarageScreen(Node3D analyst,Node3D engineer)
    {
        image.SetData(Width,2*HeightPx,false,Image.Format.Rgb8,pixels);
        image.GenerateMipmaps();
        texture=ImageTexture.CreateFromImage(image);
        Mount(analyst,true);
        Mount(engineer,false);
    }

    void Mount(Node3D desk,bool large)
    {
        var skin=new StandardMaterial3D {
            AlbedoTexture=texture, ShadingMode=BaseMaterial3D.ShadingModeEnum.Unshaded,
            Uv1Scale=new(1,.5f,1), Uv1Offset=new(0,large?0:.5f,0),
            TextureFilter=BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps
        };
        desk.AddChild(new MeshInstance3D {
            Name="LiveScreen", Position=new(0,Height(large),-.729f),
            Mesh=new QuadMesh { Size=Size(large), Material=skin },
            CastShadow=GeometryInstance3D.ShadowCastingSetting.Off
        });
    }

    internal void Update(Layout layout,RaceLine? guide,HotLap race,int tick)
    {
        if(course!=layout || line!=guide)
        {
            course=layout;
            line=guide;
            DrawBackground(layout,guide);
        }
        else if(tick>=lastTick && tick-lastTick<15) return;
        lastTick=tick;
        background.CopyTo(pixels,0);
        var car=Project(race.Position);
        int x=Math.Clamp((int)car.X,6,155),y=Math.Clamp((int)car.Y,25,121);
        Rect(x-5,y-5,11,11,Ink);
        Rect(x-4,y-4,9,9,White);
        Rect(x-3,y-3,7,7,Coral);
        if(race.Lap==0) Text(204,6,"OUT",2,Amber);
        else Number(204,6,race.Lap,2,Amber);
        Number(174,30,(int)MathF.Round(race.Speed*3.6f),6,White);
        Span<char> clock=stackalloc char[12];
        int tenths=(int)(race.LapTime*10);
        if(clock.TryWrite(CultureInfo.InvariantCulture,$"{tenths/600}:{tenths/10%60:00}.{tenths%10}",out int n))
            Text(174,98,clock[..n],2,Mint);

        if(race.Gear<=0) Text(22,185,race.Gear<0?"R":"N",9,White);
        else Number(22,185,race.Gear,9,White);
        Gauge(161,race.Rpm,Amber);
        Gauge(185,race.Throttle,Mint);
        Gauge(209,race.Brake,Coral);
        Gauge(233,race.Fuel,Cyan);
        image.SetData(Width,2*HeightPx,false,Image.Format.Rgb8,pixels);
        image.GenerateMipmaps();
        texture.Update(image);
    }

    void Gauge(int y,float value,uint tint) =>
        Rect(130,y,(int)(116*Math.Clamp(value,0,1)),11,tint);

    V Project(V position)=>(position-centre)*scale+new V(81,73);

    void DrawBackground(Layout layout,RaceLine? guide)
    {
        Rect(0,0,Width,HeightPx*2,Ink);
        Rect(0,0,Width,21,Panel);
        Rect(0,0,4,21,Mint);
        Text(12,6,"TRACK LIVE",2,Mint);
        Text(168,6,"LAP",2,White);
        Rect(162,21,2,104,Panel);
        Text(174,65,"KM/H",2,Cyan);
        Text(174,83,"LAP TIME",2,Cyan);
        Rect(0,128,Width,21,Panel);
        Rect(0,128,4,21,Amber);
        Text(12,134,"POWERTRAIN",2,Amber);
        Text(211,134,"LIVE",2,Mint);
        Text(20,162,"GEAR",2,Cyan);
        Text(73,162,"RPM",2,White);
        Text(73,186,"GAS",2,White);
        Text(73,210,"BRAKE",2,White);
        Text(73,234,"FUEL",2,White);
        for(int i=0;i<4;i++) Rect(130,161+i*24,116,11,Panel);

        var road=layout.Road;
        V lo=road[0].Position,hi=lo;
        foreach(var s in road)
        {
            lo=V.Min(lo,s.Position);
            hi=V.Max(hi,s.Position);
        }
        centre=(hi+lo)*.5f;
        scale=Math.Min(144/Math.Max(1,hi.X-lo.X),87/Math.Max(1,hi.Y-lo.Y));
        int stride=Math.Max(1,road.Length/2048);
        for(int i=0;i<road.Length-1;i+=stride)
            Stroke(road[i].Position,road[Math.Min(i+stride,road.Length-1)].Position,2,0x537188);
        if(guide!=null && guide.Positions.Length==road.Length)
            for(int i=0;i<road.Length-1;i+=stride)
            {
                int j=Math.Min(i+stride,road.Length-1);
                Stroke(guide.Positions[i],guide.Positions[j],0,guide.Speeds[j]<guide.Speeds[i]?Amber:Mint);
            }
        pixels.CopyTo(background,0);
    }

    void Stroke(V from,V to,int radius,uint tint)
    {
        var a=Project(from);
        var b=Project(to);
        int steps=Math.Max(1,(int)MathF.Ceiling(V.Distance(a,b)));
        for(int i=0;i<=steps;i++)
        {
            V point=V.Lerp(a,b,i/(float)steps);
            Rect((int)point.X-radius,(int)point.Y-radius,radius*2+1,radius*2+1,tint);
        }
    }

    void Number(int x,int y,int value,int size,uint tint)
    {
        Span<char> digits=stackalloc char[10];
        if(value.TryFormat(digits,out int n,provider:CultureInfo.InvariantCulture))
            Text(x,y,digits[..n],size,tint);
    }

    void Text(int x,int y,ReadOnlySpan<char> text,int size,uint tint)
    {
        foreach(char c in text)
        {
            if(x+size*3>Width) break;
            int dots=TrackStencil.Glyph(c);
            for(int i=0;i<15;i++)
                if((dots & (1<<(14-i)))!=0)
                    Rect(x+i%3*size,y+i/3*size,size,size,tint);
            x+=size*4;
        }
    }

    void Rect(int x,int y,int w,int h,uint tint)
    {
        for(int row=Math.Max(0,y);row<Math.Min(HeightPx*2,y+h);row++)
        for(int col=Math.Max(0,x);col<Math.Min(Width,x+w);col++)
        {
            int p=(row*Width+col)*3;
            pixels[p]=(byte)(tint>>16);
            pixels[p+1]=(byte)(tint>>8);
            pixels[p+2]=(byte)tint;
        }
    }
}
