using System;
using System.Collections.Generic;
using Godot;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class CircuitWorld
{
    // One cloth draw for the whole venue. Positions are pole anchors. The
    // vertex shader uses the same wind as the cloud layer, so a change of
    // direction requires no CPU animation, uploads or scenery rebuild.
    private readonly List<Vector3> _clothPoints=new();
    private readonly List<Vector2> _clothUv=new();
    private readonly List<Color> _clothInfo=new();
    private readonly List<int> _clothIndices=new();
    private enum Emblem { None, AntwerpCity, Flanders, HeusdenZolder, AntwerpProvince, Europe, Snetterton }
    private readonly record struct FlagArt(CircuitFlag Flag,uint? Stripe=null,uint? Band=null,
        uint? Accent=null,Emblem Local=Emblem.None);
    private readonly List<FlagArt> _flagArt=new();
    private readonly List<FlagArt> _previousArt=new();
    private MeshInstance3D? _fabric;
    private Mesh? _fabricShape;
    private ShaderMaterial? _clothMaterial;
    private ImageTexture? _flagTexture;

    private void ClearFabric()
    {
        _clothPoints.Clear();
        _clothUv.Clear();
        _clothInfo.Clear();
        _clothIndices.Clear();
        _flagArt.Clear();
    }

    private void VenueFlag(V pole,float top,float width,CircuitFlag flag,
        uint? stripe=null,uint? band=null,uint? accent=null)
    {
        if (flag==CircuitFlag.None) return;
        AddFlag(pole,top,width,new FlagArt(flag,stripe,band,accent));
    }

    private void AddFlag(V pole,float top,float width,FlagArt art)
    {
        // National colours are fixed. A kerb palette from the pit tower
        // must not allocate a second copy of the same national design.
        if(art.Flag is CircuitFlag.Belgium or CircuitFlag.UK or CircuitFlag.England or CircuitFlag.SouthAfrica or CircuitFlag.Japan)
            art=new(art.Flag);
        int slot=_flagArt.IndexOf(art);
        if (slot<0)
        {
            slot=_flagArt.Count;
            _flagArt.Add(art);
        }
        ClothGrid(_batch.Aligned(pole,top),width,slot,_economy?5:12,_economy?1:4,false);
    }

    private static FlagArt RegionalFlag(int index,Emblem city) => ((index%3+3)%3) switch
    {
        0 => new(CircuitFlag.None,Local:city),
        1 => new(CircuitFlag.Belgium),
        _ => new(CircuitFlag.None,Local:Emblem.Flanders)
    };

    private void DrawVenueBanners(Circuit c,Layout layout)
    {
        bool london=c.VenueId==Heathrow.Id,antwerp=c.VenueId==Antwerp.Id;
        bool norfolk=c.VenueId==Snetterton.Id;
        bool suzuka=c.VenueId==Suzuka.Id;
        if (!(london || antwerp || norfolk || suzuka || _venue.Sign=="ZOLDER") || layout.Pit.Length<2 ||
            PitDisplay is not {} mount) return;
        var pit=layout.Pit;
        var centre=SampleAt(pit,pit[^1].Distance*.5f);
        var f=centre.Tangent;
        var r=Right(f)*layout.PitSide;
        // Use the actual clock position to stay inside the trimmed garage.
        // Leave the clock, the circuit name and the end badge unobstructed.
        float reach=V.Dot(centre.Position-new V(mount.Origin.X,mount.Origin.Z),f)-12;
        // The Norfolk gallery ends a bay early at the race control access.
        if(norfolk && RaceControl.HasValue) reach-=13;
        int perSide=Math.Min(4,(int)(reach/14));
        if (perSide<=0) return;
        _batch.Align(centre,pit);
        int index=0;
        for(int i=-perSide;i<=perSide;i++)
        {
            if (i==0) continue;
            V pole=centre.Position+r*14+f*(i*reach/perSide);
            Box(pole,f,.2f,.2f,norfolk && RaceControl.HasValue?7.37f:8.5f,18.75f,0xafbec6);
            Box(pole,f,.29f,.29f,18.75f,19,0xe5cc80);
            var design=suzuka ? new FlagArt(index%3==1?CircuitFlag.Chequer:CircuitFlag.Japan) :
                norfolk ? index%2==0?new FlagArt(CircuitFlag.None,Local:Emblem.Snetterton):new FlagArt(CircuitFlag.UK) :
                london ? new FlagArt(index%2==0?CircuitFlag.UK:CircuitFlag.England) :
                RegionalFlag(index,antwerp?Emblem.AntwerpCity:Emblem.HeusdenZolder);
            AddFlag(pole,18.65f,4.4f,design);
            index++;
        }
        _batch.Align(default);
    }

    private void ClothGrid(Vector3 anchor,float width,int slot,int columns,int rows,bool sock)
    {
        bool british=!sock && _flagArt[slot].Flag is CircuitFlag.UK or CircuitFlag.England;
        var info=new Color(width/16f,slot/255f,british?.60f:2f/3,1);
        for (int j=0;j<=rows;j++)
        for (int i=0;i<=columns;i++)
        {
            int n=_clothPoints.Count;
            float u=i/(float)columns;
            _clothPoints.Add(anchor);
            _clothInfo.Add(info);
            _clothUv.Add(new Vector2(sock ? -1-u : u,j/(float)rows));
            if (i==0 || j==0) continue;
            _clothIndices.Add(n-columns-2); _clothIndices.Add(n-columns-1); _clothIndices.Add(n);
            _clothIndices.Add(n-columns-2); _clothIndices.Add(n); _clothIndices.Add(n-1);
        }
    }

    private void UploadFabric()
    {
        if (_clothPoints.Count==0)
        {
            if (_fabric!=null) _fabric.Visible=false;
            return;
        }
        if (_fabric==null)
        {
            _clothMaterial=new ShaderMaterial { Shader=Imports.FlagShader??=new Shader { Code=FabricShader } };
            _fabric=new MeshInstance3D {
                Name="Venue fabric", MaterialOverride=_clothMaterial,
                ExtraCullMargin=14, CastShadow=GeometryInstance3D.ShadowCastingSetting.Off
            };
            AddChild(_fabric);
        }
        if (_flagTexture==null || !System.Linq.Enumerable.SequenceEqual(_flagArt,_previousArt))
            UpdateFlagArt();
        var old=_fabricShape;
        _fabric.Mesh=_fabricShape=UploadMesh(_clothPoints.ToArray(),_clothInfo.ToArray(),_clothUv.ToArray(),_clothIndices.ToArray());
        _fabric.Visible=true;
        old?.Dispose();
    }

    // Rasterise the same layered shapes as the gantry into a small atlas.
    // This prevents the front and back faces fighting when the fabric folds.
    // The atlas survives repeated road edits until the selected designs change.
    private void UpdateFlagArt()
    {
        const int w=FlagWidth,h=FlagHeight;
        int rows=Math.Max(1,_flagArt.Count);
        byte[] rgb=new byte[rows*w*h*3];
        static float Cross(V a,V b,V p) => (b.X-a.X)*(p.Y-a.Y)-(b.Y-a.Y)*(p.X-a.X);
        static bool Inside(V a,V b,V c,V p)
        {
            float area=Cross(a,b,c);
            if (Math.Abs(area)<.000001f) return false;
            float x=Cross(a,b,p),y=Cross(b,c,p),z=Cross(c,a,p);
            return area>0 ? x>=0 && y>=0 && z>=0 : x<=0 && y<=0 && z<=0;
        }
        for (int slot=0;slot<_flagArt.Count;slot++)
        {
            var design=_flagArt[slot];
            if (design.Local!=Emblem.None)
            {
                PaintEmblem(design.Local,rgb,slot*w*h*3);
                continue;
            }
            CircuitFlags.Paint(design.Flag,design.Stripe,design.Band,design.Accent,(a,b,c,d,ink)=>
            {
                V lo=V.Max(V.Zero,V.Min(V.Min(a,b),V.Min(c,d)));
                V hi=V.Min(V.One,V.Max(V.Max(a,b),V.Max(c,d)));
                for(int y=(int)(lo.Y*h);y<hi.Y*h;y++)
                for(int x=(int)(lo.X*w);x<hi.X*w;x++)
                {
                    var q=new V((x+.5f)/w,(y+.5f)/h);
                    if (!Inside(a,b,c,q) && !Inside(a,c,d,q)) continue;
                    int index=((slot*h+y)*w+x)*3;
                    rgb[index]=(byte)(ink>>16);
                    rgb[index+1]=(byte)(ink>>8);
                    rgb[index+2]=(byte)ink;
                }
            });
        }
        using var image=Image.CreateFromData(w,h*rows,false,Image.Format.Rgb8,rgb);
        image.GenerateMipmaps();
        if (_flagTexture==null) _flagTexture=ImageTexture.CreateFromImage(image);
        else _flagTexture.SetImage(image);
        _clothMaterial!.SetShaderParameter("designs",_flagTexture);
        _clothMaterial.SetShaderParameter("row_count",(float)rows);
        _previousArt.Clear();
        _previousArt.AddRange(_flagArt);
    }

    private const string FabricShader="""
        shader_type spatial;
        render_mode unshaded, cull_disabled;
        global uniform vec2 tracklab_wind;
        uniform sampler2D designs : source_color, filter_linear_mipmap, repeat_disable;
        uniform float row_count;
        varying float light_level;
        varying float slot;
        void vertex() {
            float power = clamp(length(tracklab_wind),0.,2.);
            vec2 dir = power>.001 ? tracklab_wind / power : vec2(.91,.4146);
            vec2 crosswind = vec2(-dir.y,dir.x);
            float breeze = min(1.,power);
            float span = COLOR.r*16.;
            slot = floor(COLOR.g*255.+.5);
            bool sock = UV.x<0.;
            float t = sock ? -UV.x-1. : UV.x;
            // A broad gust moves downwind. Quicker, smaller ripples only
            // reach the loose edge. The pole stays fixed and calm stays still.
            float seed = dot(VERTEX.xz,vec2(.091,.165));
            float travel = t*6.9 - TIME*(.85+1.23*power);
            float gust = sin(seed*.21-TIME*.71);
            float phase = seed+travel+.65*UV.y+.4*gust;
            float wave = .76*sin(phase)+.24*t*sin(phase*1.86+seed+.24*UV.y);
            float billow = wave*breeze;
            if (sock) {
                float tilt = mix(1.47,.56,breeze)-max(power-1.,0.)*.36;
                float angle = UV.y*6.2831853;
                float radius = 1.05-.625*t;
                float reach = span*t;
                VERTEX.xz += dir*(cos(tilt)*reach+sin(tilt)*radius*sin(angle))
                    +crosswind*(radius*cos(angle)+billow*t*.28);
                VERTEX.y += cos(tilt)*radius*sin(angle)-sin(tilt)*reach+billow*t*.17;
                light_level = .83+.16*sin(angle);
            } else {
                float reach = mix(.18,.89,breeze)+max(power-1.,0.)*.075;
                float sag = mix(.89,.225,breeze)-max(power-1.,0.)*.145;
                float fold = .043*sin(t*12.)*(1.-breeze)+(.059+.008*power)*billow;
                VERTEX.xz += span*(dir*reach*t+crosswind*fold*t);
                VERTEX.y -= span*(UV.y*COLOR.b+sag*t*t-t*(.022*billow+.012*breeze*gust));
                light_level = .91+.085*cos(phase)*t*breeze;
            }
        }
        void fragment() {
            vec2 q = vec2(UV.x,(slot+.00625+.9875*UV.y)/row_count);
            vec3 rgb = texture(designs,q).rgb;
            if (UV.x<0.) {
                vec3 stripe = mod(floor((-UV.x-1.)*5.),2.)<.5 ? vec3(.90,.32,.11) : vec3(.95);
                rgb = OUTPUT_IS_SRGB ? stripe : pow(stripe,vec3(2.2));
            }
            ALBEDO = rgb*light_level;
        }
        """;
}
