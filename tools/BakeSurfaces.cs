#:property PublishAot=false
#:package SkiaSharp@3.119.1
// Offline art tool. From the repository root run
// dotnet run --file tools/BakeSurfaces.cs -- <directory containing the CC0 source folders>
using SkiaSharp;
using System.Security.Cryptography;
using static System.Math;

const int Tile=256,Pad=16,N=Tile-2*Pad;
var library=args.Length==1?args[0]:"Builds/Research-0.7/Library";
var groups=File.ReadLines("tools/PavingSources.tsv").Skip(1).Select(line=>line.Split('\t'))
    .GroupBy(row=>int.Parse(row[0])).OrderBy(g=>g.Key).ToArray();
if(!groups.Select(g=>g.Key).SequenceEqual(Enumerable.Range(1,40))) throw new InvalidDataException("Expected 40 treatments.");
using var atlas=new SKBitmap(Tile*8,Tile*5);
using var sheet=new SKBitmap(8*210+32,5*217+108);
using var canvas=new SKCanvas(sheet);
using var font=new SKFont(SKTypeface.Default,14);
using var paint=new SKPaint{Color=SKColors.White,IsAntialias=true};
canvas.Clear(new SKColor(20,25,30));
font.Size=25;
canvas.DrawText("TRACKLAB    /    SURFACE STUDIES",20,42,SKTextAlign.Left,font,paint);
font.Size=15;
canvas.DrawText("Asphalt 4 m    /    Repairs 8 m    /    Concrete 6 m    /    Verges 6 m    /    Fields 12 m      •      Base colour samples before live weather and tyre wear",20,71,SKTextAlign.Left,font,paint);
foreach(var group in groups)
{
    int id=group.Key,col=(id-1)%8,row=(id-1)/8;
    using var first=Source(group.First());
    using var second=group.Count()==2?Source(group.Last()):null;
    using var panel=new SKBitmap(N,N);
    for(int y=0;y<N;y++)
    for(int x=0;x<N;x++)
    {
        double u=(x+.5)/N,v=(y+.5)/N,dx=u-.5,dy=v-.5;
        double a=Abs(dx),b=Abs(dy),r=Sqrt(dx*dx+dy*dy);
        double wave=Sin(u*Tau),bend=Sin(v*Tau);
        double noise=Sin(2*Tau*u+bend)+Cos(5*Tau*v-2*wave)+.5*Cos(13*Tau*u+3*bend);
        // The narrow wheel-strip source has painted lane stripes. Sample
        // only its interior so it cannot mimic an extra racing line.
        SKColor c=id==11?first.GetPixel(40+x%42,y):first.GetPixel(x,y);
        double tone=(.3*c.Red+.6*c.Green+.1*c.Blue)/255;
        double grain=((x*2137L^y*56417L^id*2719L)*1640531535L%65535)/65535.0-.5;
        double trench=Abs(dy-.07*wave-.025*Sin(4*Tau*u+bend)-.012*noise);
        double track=Abs(b-.19);
        double ramp=Sin(Tau*12*v+.6*wave);
        double edge=Max(a,b);
        // Distance and coverage masks in travel (u) and cross-road (v) coordinates.
        double gain=id switch
        {
            1=>.88+.06*Cos(Tau*2*v+.13*wave),
            2=>tone+grain*.14<.23?.55:1.04,
            3=>1-.34*Exp(-track*track*190),
            4=>1+.28*Max(0,noise*.4+.5)*(1-b),
            5=>tone>.49?1.13:.78,
            6=>1+.19*Sin(Tau*31*v)*Min(1,Abs(wave)*4),
            7=>1-.34*Max(0,.65-tone)*Max(0,1+noise),
            8=>1-.3*Exp(-dy*dy*440)+.13*Exp(-Pow(dy-.04,2)*1600),
            9=>Abs(edge-.33)<.012?.36:edge<.33?.78:1,
            10=>r<.31+.048*noise?.62:1,
            11=>track<.06 && Abs(dx+.16*Sign(dy))<.32?.64:1,
            12=>trench<.013 || (u>.32 && Abs(dy+.35*(u-.32)-.04*wave)<.007)?.35:1,
            13=>1-Max(0,.4-tone)*Exp(-r*r*5),
            14=>Abs(a-.17)<.009?.33:Abs(a-.17)<.02?1.29:1,
            15=>dx>.03*noise?.74:1.04,
            16=>r<.15?(.8+.24*Cos(Tau*21*v)):r<.17?1.3:1,
            17=>1+.085*Sin(v*Tau*58+wave),
            18=>Abs(dx)<.009 || Abs(dy)<.009?.61:1,
            19=>edge+.033*noise+.04*grain>.4?.67:1.02,
            20=>a<.021?.27:a<.036?1.1:1,
            21=>edge+.015*noise<.31?.77:1,
            22=>Abs(a-.26+.37*dy)<.048 && grain+.2*noise>-.3?1.6:.97,
            23=>edge+.13*grain+.03*noise>.4?.53:1,
            24=>1+grain*.27+.15*noise,
            25=>1+.09*Cos(Tau*4*v+.2*wave),
            26=>1+grain*.26+.12*noise,
            27=>1+.11*noise,
            28=>1-.28*Max(0,bend+.22*noise),
            29=>track<.05?.53:track<.075?1.2:1,
            30=>1+.23*noise*grain,
            31=>1+.32*Exp(-trench*trench*28),
            32=>1+.08*noise,
            33=>1+.18*Sin(Tau*2*v+.68*wave),
            34=>1+.21*Pow(Abs(bend),14),
            35=>1+.12*noise-.14*Max(bend,0),
            36=>1+.13*noise,
            37=>1+.23*Max(0,ramp+grain),
            38=>1+.31*ramp,
            39=>1-.18*Max(0,noise),
            _=>1+.27*Max(0,grain+.25*noise)
        };
        if(second!=null)
        {
            bool overlay=id switch
            {
                2=>tone+.05*grain<.28, 15=>dx<.03*noise, 16=>r>.15,
                21=>edge+.015*noise<.31, 28=>bend+.22*noise>0,
                _=>noise+grain>.18
            };
            if(overlay) c=second.GetPixel(x,y);
        }
        static byte Byte(double n)=>(byte)Clamp(n,0,255);
        var pixel=new SKColor(Byte(gain*c.Red),Byte(gain*c.Green),Byte(gain*c.Blue));
        if(id==36 && noise>1 && grain>.39)
            pixel=grain>.46?new(246,204,49):new(237,224,202);
        panel.SetPixel(x,y,pixel);
    }
    if(id is 26 or 34 or 37)
    {
        using var cover=new SKCanvas(panel);
        using var blade=new SKPaint{IsAntialias=true,StrokeWidth=1};
        var rng=new Random(72*id);
        for(int i=0;i<6200;i++)
        {
            float x=rng.NextSingle()*N,y=rng.NextSingle()*N;
            if(id==37 && Sin(y*12*Tau/N)<0) continue;
            blade.Color=id==26?new(138,162,69,(byte)rng.Next(80,180)):new(229,192,109,(byte)rng.Next(70,170));
            float l=id==34?10:id==26?6:3;
            cover.DrawLine(x,y,x+l*(rng.NextSingle()-.5f),y-l*rng.NextSingle(),blade);
        }
    }
    // Wrapped gutters isolate adjacent cells under trilinear filtering.
    for(int y=0;y<Tile;y++)
    for(int x=0;x<Tile;x++)
        atlas.SetPixel(col*Tile+x,row*Tile+y,panel.GetPixel((x+N-Pad)%N,(y+N-Pad)%N));
    int left=20+210*col,top=90+217*row;
    canvas.DrawBitmap(panel,new SKRect(left,top,left+196,top+172));
    font.Size=13;
    canvas.DrawText($"{id:D2}   {group.First()[1]}",left,top+193,SKTextAlign.Left,font,paint);
}
Save(atlas,"Assets/Paving/surface_atlas.jpg",95);
Save(sheet,"docs/Surface-Studies.jpg",90);

SKBitmap Source(string[] row)
{
    byte[] data=File.ReadAllBytes(Path.Combine(library,row[2]));
    if(row[5]!="CC0-1.0" || Convert.ToHexStringLower(SHA256.HashData(data))!=row[6])
        throw new InvalidDataException(row[2]);
    using var source=SKBitmap.Decode(data);
    return source.Resize(new SKImageInfo(N,N),new SKSamplingOptions(SKCubicResampler.Mitchell));
}

static void Save(SKBitmap bitmap,string path,int quality)
{
    using var encoded=bitmap.Encode(SKEncodedImageFormat.Jpeg,quality);
    File.WriteAllBytes(path,encoded.ToArray());
    Console.WriteLine($"{path}  {bitmap.Width} × {bitmap.Height}  {encoded.Size} bytes");
}
