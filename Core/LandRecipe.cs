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
    // 0 = Varied, 1 = Round, 2 = Crescent, 3 = Bay, 4 = Long
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public int Shape { get; init; }
    internal bool Valid=>Version==1 && Enum.IsDefined(Preset) && Hills is >=0 and <=3 &&
        Trees is >=0 and <=3 && Lakes is >=0 and <=3 && Size is >=0 and <=3 && Shape is >=0 and <=4;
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
    public string Code=>Shape==0
        ? FormattableString.Invariant($"TL{Version}-1200-{Seed:X8}-{(int)Preset}{Hills}{Trees}{Lakes}{Size}")
        : FormattableString.Invariant($"TL{Version}-1200-{Seed:X8}-{(int)Preset}{Hills}{Trees}{Lakes}{Size}{Shape}");

    public static bool TryParse(string? code,out LandRecipe recipe)
    {
        recipe=Create(LandPreset.Flat,0);
        if(code==null || code.Length>64) return false;
        string value=code.Trim();
        if((value.Length is not (23 or 24)) || !value.StartsWith("TL1-1200-",StringComparison.OrdinalIgnoreCase) || value[17]!='-' ||
            !int.TryParse(value.AsSpan(9,8),NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out int seed)) return false;
        int shape=value.Length==24?value[23]-'0':0;
        var parsed=new LandRecipe((LandPreset)(value[18]-'0'),seed,value[19]-'0',value[20]-'0',value[21]-'0',value[22]-'0'){Shape=shape};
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

    WaterShape LakeShapeFor(int index)
    {
        if(Shape is >=1 and <=4) return (WaterShape)Shape;
        // Varied: pick distinct organic shorelines per lake and seed.
        int pick=(int)((Hash(index+29,17)+(uint)index)%4)+1;
        return (WaterShape)pick;
    }

    public Circuit NewCircuit()
    {
        if(!Valid) throw new InvalidOperationException("Unsupported landscape settings.");
        var c=new Circuit {Land=this};
        for(int i=0;i<Lakes;i++)
        {
            // Independent, separated sites, leaving a broad dry strip along the southern edge.
            int Offset(int key)=>(int)(Hash(i+11,key)%121)-60;
            int tier=Size==3 ? (int)((Hash(i+19,7)+(uint)i*2)%3) : Size;
            float scale=.88f+(Hash(i+23,11)%25)*.01f;
            var (baseW,baseL)=tier switch { 0=>(72f,52f), 1=>(166f,114f), _=>(298f,204f) };
            var shape=LakeShapeFor(i);
            float width=baseW*scale, length=baseL*scale;
            if(shape==WaterShape.Long) { width*=1.38f; length*=.58f; }
            else if(shape==WaterShape.Round) { float avg=(width+length)*.5f; width=avg*1.05f; length=avg*.95f; }
            else if(shape==WaterShape.Crescent) { width*=1.16f; length*=1.04f; }
            else if(shape==WaterShape.Bay) { width*=1.12f; length*=1.08f; }
            width=MathF.Round(Math.Clamp(width,36,410));
            length=MathF.Round(Math.Clamp(length,30,310));
            int x=(i==0 ? 0 : i==1 ? -360 : 360)+Offset(2);
            int y=(i==0 ? 35 : -255)+Offset(3);
            int angle=(int)(Hash(i+31,5)%360);
            (c.Props??=[]).Add(new TrackProp(Math.Max(width,length)<110?PropKind.Pond:PropKind.Lake,x,y,angle)
                { Width=width, Length=length, Shape=shape });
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

    // A lake carves a real recessed basin below a strictly horizontal water plane.
    // Anchor the water level near the lower rim so hills wrap naturally around it
    // instead of creating a perched mesa or letting water spill downhill.
    internal readonly struct Basin
    {
        readonly V centre,forward,right,extent;
        readonly PropKind kind;
        readonly WaterShape shape;
        readonly float avgRadius,maxDepth;
        internal readonly float Level;
        internal Basin(Circuit c,TrackProp prop)
        {
            kind=prop.Kind;
            shape=prop.Shape;
            centre=new(prop.X,prop.Y);
            forward=PropPlacement.Forward(prop.Angle);
            right=new(-forward.Y,forward.X);
            var (w,d)=PropPlacement.Size(prop);
            extent=new(w*.5f,d*.5f);
            avgRadius=MathF.Sqrt(extent.X*extent.Y);
            maxDepth=Math.Clamp(MathF.Min(extent.X,extent.Y)*.085f,2.4f,6.2f);
            float centreH=Soil(c,centre);
            float minRim=centreH, sumRim=0;
            const int samples=16;
            for(int i=0;i<samples;i++)
            {
                V uv=PropPlacement.Shore(kind,shape,i*MathF.Tau/samples);
                V rim=centre+right*(uv.X*extent.X)+forward*(uv.Y*extent.Y);
                float rh=Soil(c,rim);
                minRim=Math.Min(minRim,rh);
                sumRim+=rh;
            }
            float avgRim=sumRim/samples;
            float anchor=Math.Min(centreH,minRim+.6f);
            Level=MathF.Round(Math.Clamp(anchor,minRim-1.5f,avgRim)*100f)/100f;
        }
        V Offset(V p)
        {
            V delta=p-centre;
            return new(V.Dot(delta,right),V.Dot(delta,forward));
        }
        internal float ShoreRatio(V p)
        {
            V uv=Offset(p)/extent;
            float len=uv.Length();
            if(len<1e-5f) return 0;
            float edge=PropPlacement.Shore(kind,shape,MathF.Atan2(uv.Y,uv.X)).Length();
            return len/Math.Max(edge,.25f);
        }
        internal bool Covers(V p,float margin)
        {
            V q=Offset(p);
            V expanded=extent+new V(margin);
            V uv=q/expanded;
            float len=uv.Length();
            if(len>=1) return false;
            if(len<1e-5f) return true;
            float edge=PropPlacement.Shore(kind,shape,MathF.Atan2(uv.Y,uv.X)).Length();
            // Account for the margin evenly around the organic shoreline.
            float shoreAt=edge+margin/Math.Max(avgRadius,1f)*(1-edge);
            return len<=Math.Min(1f,shoreAt);
        }
        internal bool Wet(V p)=>ShoreRatio(p)<.97f;
        internal bool CrossedBy(Sample sample)
        {
            if(!Covers(sample.Position,sample.Width)) return false;
            V edge=new V(-sample.Tangent.Y,sample.Tangent.X)*(sample.Width*.5f);
            return Wet(sample.Position) || Wet(sample.Position-edge) || Wet(sample.Position+edge);
        }
        static float Smooth(float a,float b,float x)
        {
            float t=Math.Clamp((x-a)/(b-a),0,1);
            return t*t*(3-2*t);
        }
        internal float Depth(V p)
        {
            float ratio=ShoreRatio(p);
            if(ratio>=1) return 0;
            float shallow=Smooth(1f,.80f,ratio)*.95f;
            float deep=Smooth(.86f,.14f,ratio)*(maxDepth-.95f);
            return shallow+deep;
        }
        internal float Shape(V p,float h)
        {
            float ratio=ShoreRatio(p);
            if(ratio<=1) return Level-Depth(p);
            float outMetres=(ratio-1f)*avgRadius;
            // Guarantee a natural rising bank collar around the waterline so the
            // horizontal 3D water surface meets solid earth without gaps or downhill cliffs.
            float bankRise=.95f*Smooth(0f,14f,outMetres);
            float rimTarget=Level+bankRise;
            float hillBlend=Smooth(0f,78f,outMetres);
            if(h>=rimTarget)
                return Math.Max(rimTarget,Level+(h-Level)*hillBlend);
            float collar=Smooth(14f,88f,outMetres);
            return rimTarget+(h-rimTarget)*collar;
        }
    }

    public static float Ground(Circuit c,V p)
    {
        float h=Soil(c,p);
        if(c.Props!=null)
        {
            float? waterBed=null;
            foreach(var prop in c.Props)
            {
                if(!PropPlacement.IsWater(prop.Kind)) continue;
                var basin=new Basin(c,prop);
                if(basin.ShoreRatio(p)<=1)
                {
                    float bed=basin.Shape(p,h);
                    waterBed=waterBed.HasValue?Math.Min(waterBed.Value,bed):bed;
                }
                else h=basin.Shape(p,h);
            }
            if(waterBed.HasValue) return waterBed.Value;
        }
        return h;
    }

    static bool WetAt(TrackProp prop,V uv)
    {
        float len=uv.Length();
        if(len>=1) return false;
        if(len<1e-5f) return true;
        return len<PropPlacement.Shore(prop,MathF.Atan2(uv.Y,uv.X)).Length()*.97f;
    }

    public static bool OnWater(Circuit c,V p)
    {
        if(c.Props==null) return false;
        foreach(var prop in c.Props)
        {
            if(!PropPlacement.IsWater(prop.Kind)) continue;
            var (w,d)=PropPlacement.Size(prop);
            V offset=p-new V(prop.X,prop.Y),f=PropPlacement.Forward(prop.Angle);
            V uv=new(2*V.Dot(offset,new(-f.Y,f.X))/w,2*V.Dot(offset,f)/d);
            if(WetAt(prop,uv)) return true;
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
