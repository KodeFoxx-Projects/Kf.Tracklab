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
    // Shape: 0 = Varied, 1 = Round, 2 = Crescent, 3 = Bay, 4 = Long, 5 = Twin, 6 = Elbow
    // Lakes: 0 = None, 1..3 = exact count, 4 = 4-5 lakes, 5 = 6-8 lakes, 6 = Varied (1-7)
    // Size:  0 = Pond, 1 = Medium, 2 = Large, 3 = Mixed (kept at 3 for TL1 compatibility), 4 = Vast
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public int Shape { get; init; }
    internal bool Valid=>Version==1 && Enum.IsDefined(Preset) && Hills is >=0 and <=3 &&
        Trees is >=0 and <=3 && Lakes is >=0 and <=6 && Size is >=0 and <=4 && Shape is >=0 and <=6;
    public const int StrokeLimit=512;

    public static LandRecipe Create(LandPreset preset,int seed)=>preset switch {
        LandPreset.Flat=>new(preset,seed,0,0,0,0),
        LandPreset.Rolling=>new(preset,seed,1,1,0,1),
        LandPreset.Lakeside=>new(preset,seed,1,2,6,3),
        LandPreset.Ridge=>new(preset,seed,3,1,0,1),
        LandPreset.Forest=>new(preset,seed,2,3,2,3),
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

    public int LakeCount() => Lakes switch {
        0 => 0,
        1 or 2 or 3 => Lakes,
        4 => 4 + (int)(Hash(7,41)%2),
        5 => 6 + (int)(Hash(9,43)%3),
        _ => 2 + (int)(Hash(13,47)%6), // Varied: 2 to 7 lakes per seed
    };

    WaterShape LakeShapeFor(int index)
    {
        if(Shape is >=1 and <=6) return (WaterShape)Shape;
        // Varied: cycle with seed-driven permutation across all 6 distinct silhouettes,
        // biasing lake 0 toward dramatic non-round forms so seeds feel immediately rich.
        uint h=Hash(index+29,17);
        if(index==0) return (WaterShape)(2+(int)(h%5)); // Crescent, Bay, Long, Twin, Elbow
        return (WaterShape)(1+(int)((h+(uint)index*5)%6));
    }

    (float Width,float Length) LakeFootprint(int index,int tier,WaterShape shape)
    {
        float scale=.84f+(Hash(index+23,11)%33)*.01f; // 0.84..1.16
        var (baseW,baseL)=tier switch {
            0 => (78f,56f),    // Pond
            1 => (182f,128f),  // Medium
            2 => (312f,214f),  // Large
            _ => (438f,296f),  // Vast (tier 4)
        };
        float width=baseW*scale, length=baseL*scale;
        switch(shape)
        {
            case WaterShape.Long:
                width*=1.34f; length*=.52f;
                break;
            case WaterShape.Twin:
                width*=1.24f; length*=.78f;
                break;
            case WaterShape.Round:
                float avg=(width+length)*.5f;
                width=avg*1.06f; length=avg*.94f;
                break;
            case WaterShape.Crescent:
                width*=1.14f; length*=1.06f;
                break;
            case WaterShape.Bay:
                width*=1.12f; length*=1.10f;
                break;
            case WaterShape.Elbow:
                width*=1.18f; length*=1.14f;
                break;
        }
        return (MathF.Round(Math.Clamp(width,42,496)),MathF.Round(Math.Clamp(length,34,420)));
    }

    public Circuit NewCircuit()
    {
        if(!Valid) throw new InvalidOperationException("Unsupported landscape settings.");
        var c=new Circuit {Land=this};
        int count=LakeCount();
        if(count==0) return c;
        var props=c.Props??=[];
        c.Props=props;

        // Pre-planned anchor sectors spread lakes cleanly across the 1.2 km valley
        // while keeping a wide dry strip along the south edge for starting straights.
        ReadOnlySpan<(int X,int Y)> anchors=[
            (0,30), (-340,-240), (340,-240), (-360,210), (360,210), (0,-370), (-170,-160), (210,-120)
        ];

        for(int i=0;i<count;i++)
        {
            int tier;
            if(Size==3) // Mixed: rich spread from Pond through Vast
            {
                if(i==0) tier=Hash(i+19,7)%3==0?4:2; // Hero lake is Large or Vast
                else tier=(int)((Hash(i+19,7)+(uint)i*3)%4) switch { 0=>0, 1=>1, 2=>2, _=>i<3?4:0 };
            }
            else tier=Size;

            var shape=LakeShapeFor(i);
            var (width,length)=LakeFootprint(i,tier,shape);
            int angle=(int)(Hash(i+31,5)%360);

            bool Placed(int cx,int cy,float w,float l,int ang)
            {
                // Keep hero lake 0 clear of ±520 bridge-end test banks when Lakeside is used.
                if(i==0 && Math.Abs(cx)+Math.Max(w,l)*.5f>455) return false;
                if(Math.Abs(cx)+w*.42f>585 || cy-l*.42f<-575 || cy+l*.42f>540) return false;
                float myR=.46f*MathF.Sqrt(w*w+l*l);
                foreach(var other in props)
                {
                    var (ow,ol)=PropPlacement.Size(other);
                    float otherR=.46f*MathF.Sqrt(ow*ow+ol*ol);
                    float gap=count>=6?24f:36f;
                    if(V.Distance(new(cx,cy),new(other.X,other.Y))<myR+otherR+gap) return false;
                }
                props.Add(new TrackProp(Math.Max(w,l)<115?PropKind.Pond:PropKind.Lake,cx,cy,ang)
                    { Width=w, Length=l, Shape=shape });
                return true;
            }

            bool added=false;
            // Try anchor jitter first, then wider valley search; shrink satellite tier if crowded.
            for(int shrink=0;shrink<3 && !added;shrink++)
            {
                float factor=shrink==0?1f:shrink==1?.74f:.52f;
                float w=MathF.Round(Math.Clamp(width*factor,42,496));
                float l=MathF.Round(Math.Clamp(length*factor,34,420));
                int attempts=i==0?12:26;
                for(int attempt=0;attempt<attempts;attempt++)
                {
                    int cx,cy;
                    if(attempt<4 && i<anchors.Length)
                    {
                        var anchor=anchors[(i+(int)(Hash(5,19)%anchors.Length))%anchors.Length];
                        if(i==0) anchor=anchors[0];
                        int jx=(int)(Hash(i*37+attempt,2)%141)-70;
                        int jy=(int)(Hash(i*37+attempt,3)%141)-70;
                        cx=anchor.X+jx; cy=anchor.Y+jy;
                    }
                    else
                    {
                        cx=(int)(Hash(i*53+attempt,61)%921)-460;
                        cy=(int)(Hash(i*53+attempt,67)%861)-460;
                    }
                    int ang=(angle+attempt*47)%360;
                    if(Placed(cx,cy,w,l,ang)) { added=true; break; }
                }
            }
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
        h+=.20*Field(p.X/155d,p.Y/155d,97);
        h+=.08*Field(p.X/84d,p.Y/84d,211);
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
            maxDepth=Math.Clamp(MathF.Min(extent.X,extent.Y)*.085f,2.4f,6.8f);
            float centreH=Soil(c,centre);
            float minRim=centreH, sumRim=0;
            const int samples=24;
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
