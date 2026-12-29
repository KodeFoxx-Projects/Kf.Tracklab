using System;
using System.Globalization;
using System.Text.Json.Serialization;
using V = System.Numerics.Vector2;

namespace TrackLab;

public enum LandPreset { Flat, Rolling, Lakeside, Ridge, Forest }
public enum LandTool { Raise, Lower, Smooth, Level }

public readonly record struct LandStroke(LandTool Tool,float X,float Y,float Radius,float Strength,float Target)
{
    internal bool Valid => Enum.IsDefined(Tool) && X is >=-100000 and <=100000 &&
        Y is >=-100000 and <=100000 && Radius is >=5 and <=200 &&
        Strength is >=.1f and <=10 && Target is >=-50 and <=150;

    internal float Apply(V p,float height)
    {
        float t=1-V.DistanceSquared(p,new(X,Y))/(Radius*Radius);
        if(t<=0) return height;
        float delta=Tool switch {
            LandTool.Raise=>Strength, LandTool.Lower=>-Strength,
            _=>Math.Clamp(Target-height,-Strength,Strength)
        };
        return Math.Clamp(height+t*t*delta,-50,150);
    }
}

/// <summary>Version 1 uses a 1200 m initial view on an expandable world grid.
/// The recipe describes the starting land. Edited lake footprints and road
/// elevations are saved separately and never regenerated on load.</summary>
public sealed record LandRecipe(LandPreset Preset,int Seed,int Hills,int Trees,int Lakes,int Size)
{
    public int Version { get; init; }=1;
    internal bool Valid=>Version==1 && Enum.IsDefined(Preset) && Hills is >=0 and <=3 &&
        Trees is >=0 and <=3 && Lakes is >=0 and <=3 && Size is >=0 and <=3;
    public const int StrokeLimit=512;

    public static LandRecipe Create(LandPreset preset,int seed)=>preset switch {
        LandPreset.Flat=>new(preset,seed,0,0,0,0),
        LandPreset.Rolling=>new(preset,seed,1,1,0,1),
        LandPreset.Lakeside=>new(preset,seed,1,2,2,3),
        LandPreset.Ridge=>new(preset,seed,3,1,0,1),
        LandPreset.Forest=>new(preset,seed,2,3,1,0),
        _=>throw new ArgumentOutOfRangeException(nameof(preset))
    };

    [JsonIgnore]
    public string Code=>FormattableString.Invariant($"TL{Version}-1200-{Seed:X8}-{(int)Preset}{Hills}{Trees}{Lakes}{Size}");

    public static bool TryParse(string? code,out LandRecipe recipe)
    {
        recipe=Create(LandPreset.Flat,0);
        if(code==null || code.Length>64) return false;
        string value=code.Trim();
        if(value.Length!=23 || !value.StartsWith("TL1-1200-",StringComparison.OrdinalIgnoreCase) || value[17]!='-' ||
            !int.TryParse(value.AsSpan(9,8),NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out int seed)) return false;
        var parsed=new LandRecipe((LandPreset)(value[18]-'0'),seed,value[19]-'0',value[20]-'0',value[21]-'0',value[22]-'0');
        if(!parsed.Valid) return false;
        recipe=parsed;
        return true;
    }

    // Independent spatial keys prevent a change in road bounds or a tree
    // density adjustment from moving hills and water.
    uint Hash(int x,int y)
    {
        unchecked
        {
            uint a=(uint)Seed ^ (uint)x*0x9e3779b9u ^ (uint)y*0x85ebca6bu;
            a=(a^(a>>16))*0x7feb352du;
            a=(a^(a>>15))*0x846ca68bu;
            return a^(a>>16);
        }
    }

    public Circuit NewCircuit()
    {
        if(!Valid) throw new InvalidOperationException("Unsupported landscape settings.");
        var c=new Circuit {Land=this};
        for(int i=0;i<Lakes;i++)
        {
            // Independent, separated sites, leaving a broad dry strip along the southern edge.
            int Offset(int key)=>(int)(Hash(i+11,key)%121)-60;
            var (width,length)=(Size==3 ? (i+1)%3 : Size) switch { 0=>(68,50), 1=>(164,112), _=>(300,206) };
            int x=(i==0 ? 0 : i==1 ? -370 : 370)+Offset(2);
            int y=(i==0 ? 40 : -270)+Offset(3);
            (c.Props??=[]).Add(new TrackProp(width<100?PropKind.Pond:PropKind.Lake,x,y,Offset(4))
                { Width=width, Length=length });
        }
        return c;
    }

    public float Height(V p)
    {
        if(Hills==0) return 0;
        double Field(double x,double y,int salt)
        {
            int ix=(int)Math.Floor(x),iy=(int)Math.Floor(y);
            double u=x-ix,v=y-iy;
            u=u*u*(3-2*u); v=v*v*(3-2*v);
            double Row(int j)=>((Hash(ix+salt,j)&65535)*(1-u)+(Hash(ix+1+salt,j)&65535)*u)/32767.5-1;
            return Row(iy)*(1-v)+Row(iy+1)*v;
        }
        double h=Preset==LandPreset.Ridge ? Field(p.X/290d,p.Y/720d,13) : Field(p.X/430d,p.Y/430d,13);
        h+=.17*Field(p.X/155d,p.Y/155d,97);
        return (float)(Math.Round(h*Hills*800)/100);
    }

    internal static float Soil(Circuit c,V p)
    {
        float h=c.Land?.Height(p)??0;
        if(c.Sculpt!=null) foreach(var edit in c.Sculpt) h=edit.Apply(p,h);
        return h;
    }

    // A lake is a level patch of the grass mesh. Keep its transition outside
    // the painted shore, including a cell of padding for bilinear sampling.
    internal readonly struct Basin
    {
        readonly V centre,forward,extent;
        readonly PropKind kind;
        internal readonly float Level;
        internal Basin(Circuit c,TrackProp prop)
        {
            kind=prop.Kind;
            centre=new(prop.X,prop.Y);
            forward=PropPlacement.Forward(prop.Angle);
            var (w,d)=PropPlacement.Size(prop);
            extent=new(w*.5f,d*.5f);
            Level=Soil(c,centre);
        }
        V Offset(V p)
        {
            V delta=p-centre;
            return new(V.Dot(delta,new(-forward.Y,forward.X)),V.Dot(delta,forward));
        }
        internal bool Covers(V p,float margin)=> (Offset(p)/(extent+new V(margin))).LengthSquared()<=1;
        internal bool Wet(V p)=>WetAt(kind,Offset(p)/extent);
        internal bool CrossedBy(Sample sample)
        {
            if(!Covers(sample.Position,sample.Width)) return false;
            V edge=new V(-sample.Tangent.Y,sample.Tangent.X)*(sample.Width*.5f);
            return Wet(sample.Position) || Wet(sample.Position-edge) || Wet(sample.Position+edge);
        }
        internal float Shape(V p,float h)
        {
            V edge=V.Max(V.Zero,V.Abs(Offset(p))-extent);
            float t=Math.Clamp((edge.Length()-12)/60,0,1);
            return Level+(h-Level)*(t*t*(3-2*t));
        }
    }

    public static float Ground(Circuit c,V p)
    {
        float h=Soil(c,p);
        if(c.Props!=null)
            foreach(var prop in c.Props)
                if(PropPlacement.IsWater(prop.Kind)) h=new Basin(c,prop).Shape(p,h);
        return h;
    }

    static bool WetAt(PropKind kind,V uv)=>uv.LengthSquared()<1 &&
        uv.Length()<PropPlacement.Shore(kind,MathF.Atan2(uv.Y,uv.X)).Length()-.1f;

    public static bool OnWater(Circuit c,V p)
    {
        if(c.Props==null) return false;
        foreach(var prop in c.Props)
        {
            if(!PropPlacement.IsWater(prop.Kind)) continue;
            var (w,d)=PropPlacement.Size(prop);
            V offset=p-new V(prop.X,prop.Y),f=PropPlacement.Forward(prop.Angle);
            V uv=new(2*V.Dot(offset,new(-f.Y,f.X))/w,2*V.Dot(offset,f)/d);
            if(WetAt(prop.Kind,uv)) return true;
        }
        return false;
    }

    public static bool Stamp(Circuit c,V p,LandTool tool,float radius,float strength)
    {
        if(c.Sculpt?.Count>=StrokeLimit || OnWater(c,p)) return false;
        float target=Ground(c,p);
        if(tool==LandTool.Smooth)
        {
            V dx=V.UnitX*(radius*.6f),dy=V.UnitY*(radius*.6f);
            target=(Ground(c,p+dx)+Ground(c,p-dx)+Ground(c,p+dy)+Ground(c,p-dy))*.25f;
        }
        var stamp=new LandStroke(tool,p.X,p.Y,radius,strength,target);
        if(!stamp.Valid) return false;
        (c.Sculpt??=[]).Add(stamp);
        return true;
    }
}
