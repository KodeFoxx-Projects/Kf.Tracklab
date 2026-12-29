using Godot;
using System;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class CircuitWorld
{
    static readonly V BentleySpan=Snetterton.Point(690,467);
    static readonly V BentleyAxis=V.Normalize(Snetterton.Point(691,467.035f)-BentleySpan);
    const float BentleyWidth=10, BentleyLength=56, BentleyUnderside=5.89f;
    float? _bentleyCeiling;

    // This access bridge is scenery, not a second drivable deck. Only
    // return reflections inside the actual span when the piers fit.
    internal bool BeneathSceneryBridge(Circuit c,V position,float height)
    {
        if(c.VenueId!=Snetterton.Id || _bentleyCeiling is not float ceiling || height>=ceiling) return false;
        var delta=position-BentleySpan;
        return Math.Abs(V.Dot(delta,BentleyAxis))<=BentleyWidth*.5f &&
               Math.Abs(V.Dot(delta,Right(BentleyAxis)))<=BentleyLength*.5f;
    }

    // Fixed sites in the venue's map coordinates. Respect both the active
    // layout (including edits) and the tarmac of the other two circuits.
    bool SnettertonSite(V p,V f,float length,float width)
    {
        if (!_clearance.Fits(p,f,length,width) || !ClearOfProps(p,f,length,width)) return false;
        int n=(int)MathF.Ceiling(length/8);
        for(int i=0;i<n;++i)
            if (Snetterton.NearRoad(p+f*(((i+.5f)/n-.5f)*length),.5f*width+2)) return false;
        return true;
    }

    void DrawSnetterton(Circuit c,bool low)
    {
        V Map(float x,float y)=>Snetterton.Point(x,y);
        void Stand(V p,V f)
        {
            f=V.Normalize(f);
            if(!SnettertonSite(p,f,52,24)) return;
            _batch.Align(new Sample { Height=HeightAt(p) });
            StandBlock(p,f,Right(f),MainStands.Count);
            V front=Right(f);
            // Green safety panels and white rail below the open red seats.
            Box(p+front*10.35f,f,50,.4f,-.5f,1.35f,0x235345);
            Box(p+front*10.36f,f,50,.48f,1.32f,1.49f,0xefefe5);
            if(!low)
                for(int i=-12;i<=12;++i)
                    Box(p+front*10.61f+f*2*i,f,.095f,.12f,-.25f,1.49f,0xe5e4d7);
            MainStands.Add(p);
        }
        Stand(Map(868,446),new(1,.51f)); // Oliver Sear
        Stand(Map(753,640),new(.56f,1)); // Jim Russell
        SnetBank(Map(154,397),Map(354,425),32,4.6f,low); // Wilson
        SnetBank(Map(402,421),Map(652,432),19,2.4f,low,walk:true); // Wyatt's Walk
        SnetBank(Map(533,486),Map(609,513),38,4,low); // Agostini
        SnetBank(Map(725,414),Map(778,395),28,3.8f,low); // Nelson
        SnetBank(Map(646,657),Map(698,665),32,4,low); // Murrays
        SnetBank(Map(219,697),Map(353,688),17,3.2f,low); // Senna
        SnetBank(Map(236,649),Map(316,627),23,3.2f,low); // Palmer

        V span=BentleySpan, along=BentleyAxis;
        _bentleyCeiling=null;
        if(SnettertonSite(span+Right(along)*26,along,14,9) &&
           SnettertonSite(span-Right(along)*26,along,14,9) &&
           ClearOfProps(span,along,14,BentleyLength))
        {
            float baseHeight=HeightAt(span);
            _bentleyCeiling=baseHeight+BentleyUnderside;
            _batch.Align(new Sample { Height=baseHeight });
            BentleyBridge(span,along,low);
            SetFlyoverSite("Bentley Bridge",span,9);
        }
        // Leave the short-course pit apron and its entrance clear.
        V hall=Map(438,584);
        V axis=V.Normalize(new V(1,-.38f));
        if(SnettertonSite(hall,axis,32,28))
        {
            _batch.Align(new Sample { Height=HeightAt(hall) });
            Tyrrells(hall,axis,low);
            if(Snetterton.IsInfield(c) || FlyoverSite==null)
                SetFlyoverSite("Tyrrell's paddock",hall,8);
        }
        V yard=Map(524,575);
        V lane=V.Normalize(new V(1,-.12f));
        if(SnettertonSite(yard,lane,142,68))
        {
            _batch.Align(new Sample { Height=HeightAt(yard) });
            PaddockYard(yard,lane,low);
        }
        _batch.Align(default);
    }

    void BentleyBridge(V p,V f,bool low)
    {
        V r=Right(f);
        Box(p,r,BentleyLength,BentleyWidth,5.9f,6.7f,0x737473);
        _batch.Flat(p,r,BentleyLength,8,6.73f,0x434847);
        _batch.Flat(p,r,BentleyLength,BentleyWidth,BentleyUnderside,0x444942);
        BentleyWalkway(p,f,r,low);
        for(int side=-1;side<=1;side+=2)
        {
            V pier=p+r*(26*side);
            Box(pier,f,11,4,-4,6,0xa39e92);
            Box(pier,f,11.4f,5,5,6,0x777975);
            Box(pier,f,11.16f,4.14f,-2,.92f,0x605e55);
            if(!low)
                for(int face=-1;face<=1;face+=2)
                {
                    var pipe=pier+f*(5.6f*face)+r*(1.55f*side);
                    Box(pipe,f,.26f,.26f,-.5f,5.25f,0x434b47);
                    Box(pipe,f,.34f,.34f,1.16f,1.34f,0x959995);
                }
            // The former airfield's access road climbs on long grassy
            // embankments. Keep the pavement tucked inside the parapets.
            V outwards=r*side;
            V start=p+outwards*28;
            V end=p+outwards*100;
            if(SnettertonSite((start+end)*.5f,outwards,72,30))
            {
                Vector3 Approach(int i,float offset)
                {
                    V q=V.Lerp(start,end,i/8f)+f*offset;
                    if(Math.Abs(offset)>6) return At(q,HeightAt(q)-.9f);
                    float ground=HeightAt(q)-HeightAt(p)-.42f;
                    return _batch.Aligned(q,Mathf.Lerp(6.72f,ground,Mathf.SmoothStep(0,8,i)));
                }
                for(int i=0;i<8;i++)
                {
                    // The sides of the raised access road are mown grass.
                    // Use the terrain material so rain and season match the field.
                    void Strip(float a,float b,uint paint,float texture=0)
                        =>_batch.Quad(Approach(i,a),Approach(i,b),Approach(i+1,b),Approach(i+1,a),paint,texture);
                    Strip(-15,-5,0x768646,2);
                    Strip(-5,-4,0xaaa999);
                    Strip(-4,4,0x434847);
                    Strip(4,5,0xaaa999);
                    Strip(5,15,0x889151,2);
                }
                BentleyRamp(Approach,side,low);
                if(side<0)
                {
                    BentleyLanding(end,f,r,low);
                    _batch.Align(new Sample{Height=HeightAt(p)});
                }
                for(int s=-1;s<=1;s+=2)
                {
                    var top=Approach(0,s*5);
                    _batch.Quad(top,Approach(0,s*15),top-Vector3.Up*10,top-Vector3.Up*10,0x838449,2);
                }
            }
            V fascia=p-f*(5*side);
            Box(fascia,r,56,.41f,5.85f,8.66f,0xb51b28);
            Box(fascia,r,56,.46f,8.66f,8.8f,0xe9e9d8);
            SnettertonSign(fascia-f*(.24f*side),f*side,6.21f,2.15f);
            if(!low)
            {
                for(int i=-12;i<=12;++i)
                    Box(fascia+f*(.37f*side)+r*i*2.2f,f,.2f,.15f,6.7f,8.65f,0xb4bab7);
            }
        }
    }

    void SnetBank(V a,V b,float width,float height,bool low,bool walk=false)
    {
        V f=V.Normalize(b-a),r=Right(f);
        if(!SnettertonSite((a+b)*.5f,f,V.Distance(a,b),width)) return;
        int n=(int)MathF.Ceiling(V.Distance(a,b)/12);
        Vector3 Crest(int i,float side)
        {
            V p=V.Lerp(a,b,(float)i/n)+r*side*width;
            float lift=Math.Min(Math.Min(i,n-i)*.54f,1)*height;
            return At(p,HeightAt(p)+(Math.Abs(side)>.2f || i==0 || i==n ? -1 : lift));
        }
        for(int i=0;i<n;++i)
        {
            for(int j=-1;j<=1;++j)
            {
                float l=j<0?-.5f:j==0?-.13f:.13f,h=j<0?-.13f:j==0?.13f:.5f;
                _batch.Quad(Crest(i,l),Crest(i,h),Crest(i+1,h),Crest(i+1,l),
                    j==0?0x95a455u:0x84934du);
            }
            if(walk) WyattPath(Crest,i,n,f,low);
            if(low || i<2 || i>=n-2 || i%3==0) continue;
            var u=Crest(i,0); var v=Crest(i+1,0);
            _batch.Quad(u,u+Vector3.Up*1.7f,v+Vector3.Up*1.7f,v,0xdedbc8,-2,from:i*7,to:i*7+12);
        }
    }

    void PaddockYard(V p,V f,bool low)
    {
        V r=Right(f);
        _batch.Flat(p,f,142,68,-.22f,0x818682,1);
        for(int side=-1;side<=1;side+=2)
        {
            V row=p+r*(19*side);
            _batch.Flat(row-r*(10*side),f,133,.18f,-.16f,0xd7d4be);
            for(int i=-5;i<=5;i++)
            {
                if((i+side)%5==0) continue;
                V q=row+f*(12*i);
                uint paint=(i+side)%3==0?0xb9312du:(i+side)%2==0?0x29465bu:0xe9e9dfu;
                Box(q,r,14,3,-.24f,3.8f,paint);
                Box(q+r*(8*side),r,2.4f,2.9f,-.24f,3.36f,0xe2e1dd);
                if(low) continue;
                Box(q+r*(8.1f*side),r,2.4f,2.92f,2,2.96f,0x36474c);
                V tent=q+f*5;
                for(int s=-1;s<=1;s+=2)
                {
                    _batch.Quad(_batch.Aligned(tent+r*5,4.2f),_batch.Aligned(tent-r*5,4.2f),
                        _batch.Aligned(tent-r*5+f*(s*3),2.52f),_batch.Aligned(tent+r*5+f*(s*3),2.52f),
                        0xf2eee6,shade:s>0?.88f:1);
                    Box(tent+f*(s*3),r,10,.12f,2.19f,2.56f,paint);
                    for(int t=-1;t<=1;t+=2)
                        Box(tent+f*(s*3)+r*(t*5),r,.12f,.12f,-.35f,2.5f,0xd7dcdb);
                }
            }
        }
    }

    // The Blender meshes carry unique quad/corner addresses in UV0.
    // Read the immutable panels once. Fold them into the same wet-weather
    // batch and pit profile as the apron, including the director sight test.
    readonly record struct VenuePanel(Vector3 A,Vector3 B,Vector3 C,Vector3 D,uint Paint);
    static System.Collections.Generic.Dictionary<string,VenuePanel[]>? _norfolk;
    internal int PaddockTriangles { get; private set; }
    internal V? RaceControl { get; private set; }
    internal V? Restaurant { get; private set; }

    static System.Collections.Generic.Dictionary<string,VenuePanel[]> ReadPanels(string path)
    {
        System.Collections.Generic.Dictionary<string,VenuePanel[]> parts=new();
        if(!ResourceLoader.Exists(path)) return parts;
        var scene=GD.Load<PackedScene>(path).Instantiate<Node3D>();
        try
        {
            foreach(var node in scene.GetChildren())
            {
                if(node is not MeshInstance3D part || part.Mesh?.GetSurfaceCount()!=1) continue;
                using var arrays=part.Mesh.SurfaceGetArrays(0);
                using var vertices=arrays[(int)Mesh.ArrayType.Vertex];
                using var uv=arrays[(int)Mesh.ArrayType.TexUV];
                using var paint=arrays[(int)Mesh.ArrayType.Color];
                var points=vertices.AsVector3Array();
                var codes=uv.AsVector2Array();
                var colours=paint.AsColorArray();
                if(points.Length==0 || points.Length>4096 || points.Length%4!=0 ||
                    points.Length!=codes.Length || points.Length!=colours.Length) continue;
                var corners=new Vector3[points.Length];
                var tints=new uint[points.Length/4];
                var seen=new bool[points.Length];
                for(int i=0;i<points.Length;i++)
                {
                    int panel=Mathf.RoundToInt(codes[i].X*1024);
                    int index=panel*4+Mathf.RoundToInt(codes[i].Y*4);
                    if((uint)index>=points.Length || seen[index]) return new();
                    seen[index]=true;
                    corners[index]=part.Transform*points[i];
                    if((index&3)==0) tints[panel]=colours[i].LinearToSrgb().ToRgba32()>>8;
                }
                var panels=new VenuePanel[tints.Length];
                for(int i=0;i<tints.Length;i++)
                    panels[i]=new(corners[i*4],corners[i*4+1],corners[i*4+2],corners[i*4+3],tints[i]);
                parts[part.Name.ToString()]=panels;
            }
        }
        finally {scene.Free();}
        return parts;
    }

    bool Norfolk(string name,V p,V along,V front)
        => AddPanels(_norfolk??=ReadPanels("res://Assets/Snetterton/Paddock.glb"),name,p,along,front);

    bool AddPanels(System.Collections.Generic.Dictionary<string,VenuePanel[]> kit,string name,V p,V along,V front)
    {
        if(!kit.TryGetValue(name,out var panels)) return false;
        Vector3 Point(Vector3 q)=>_batch.Aligned(p+along*q.X+front*q.Z,q.Y);
        foreach(var face in panels)
        {
            var a=Point(face.A);
            var b=Point(face.B);
            var c=Point(face.C);
            var normal=(b-a).Cross(c-a).Normalized().Abs();
            _batch.Quad(a,b,c,Point(face.D),face.Paint,shade:.8f+.2f*normal.Y+.092f*normal.Z);
        }
        PaddockTriangles+=panels.Length*2;
        return true;
    }

    // The infield has a separate service area. On the main straight reserve
    // the last two protected modules for the exit-side gap and race control.
    // Neither extends outside the garage envelope checked by ClearanceMap.
    bool SnettertonPits(V garage,V f,V r,int bays)
    {
        if(bays<7) return false;
        V Centre(int i)=>garage+f*((i-(bays-1)*.5f)*12);
        var tower=Centre(bays-1);
        bool detail=!_economy && !_coarse;
        if(!Norfolk("Control",tower,f,-r)) return false;
        RaceControl=tower;
        // The live three-sided lap board remains at the entry end, clear
        // of both the observation room and roof-mounted event flags.
        var clock=Centre(0);
        Box(clock,f,6,6,7.53f,8.6f,Glass);
        TimingTower(clock,f,r);
        if(detail) Norfolk("Radio",tower,f,-r);
        SnettertonSign(tower-r*9.05f,r,11.18f,1.14f);
        Box(tower,f,.12f,.12f,12.6f,19,0x909893);
        SnettertonFlag(tower,18.93f,3.8f);
        for(int i=0;i<bays-2;++i)
        {
            var p=Centre(i);
            bool service=i==bays/2;
            Norfolk("Gallery",p,f,-r);
            if(detail) Norfolk("Rails",p,f,-r);
            if(!service) Norfolk("Doors",p,f,-r);
            else
            {
                // Leave the central 10 m service bay open to the apron.
                Box(p-r*1.9f,f,10.8f,.28f,-.2f,3.8f,0x101a24);
                _batch.Flat(p-r*5.25f,f,10.8f,6.5f,-.04f,0x424f56);
                for(int s=-1;s<=1;s+=2)
                {
                    Box(p-r*8.46f+f*s*5.23f,f,.24f,.32f,-.16f,3.8f,Teal);
                    if(!detail) continue;
                    var bench=p+f*s*3.48f-r*3;
                    Box(bench,f,2.7f,1.6f,-.04f,1.12f,_venue.Accent);
                    Box(bench,f,2.83f,1.72f,1.12f,1.24f,Alloy);
                }
            }
            Box(p-r*8.5f,f,12,.18f,3.83f,4.35f,service?Teal:0x282e31);
            if(detail)
                Stencil(p-r*8.63f,r,3.87f,.42f,(i+1).ToString("00",System.Globalization.CultureInfo.InvariantCulture),Edge);
        }
        return true;
    }

    void Tyrrells(V p,V f,bool low)
    {
        V r=Right(f);
        if(Norfolk("Tyrrells",p,f,r))
        {
            Restaurant=p;
            if(!low)
            {
                Norfolk("Ribs",p,f,r);
                Norfolk("Garden",p,f,r);
            }
        }
        else
        {
            Box(p,f,26,12,-2,3.4f,0xa05438);
            Box(p,f,26.6f,12.6f,3.4f,4.76f,0x839259);
            Box(p+r*6.2f,f,5.4f,.3f,2.82f,3.55f,0xaa2732);
        }
        Stencil(p+r*6.39f,-r,2.94f,.48f,"TYRRELLS",0xffffff);
        _batch.Flat(p+r*10,r,7.36f,1.65f,.04f,0xb7ae97);
        for(int i=-1;i<=1;++i)
        {
            V pole=p+r*11+f*(i*5+2);
            Box(pole,f,.12f,.12f,-1,9,0xeeeae2);
            SnettertonFlag(pole,8.9f,2.8f);
        }
    }
}
