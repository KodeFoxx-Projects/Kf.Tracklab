using Godot;
using System;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class CircuitWorld
{
    // One static batch for the quay. The shape and scale of river traffic make
    // the Scheldt readable even from the far side of the pit buildings.
    private void DrawScheldt(V origin,V south,bool low)
    {
        V west=Right(south);
        V AtQuay(float along,float offshore)=>origin+south*along+west*offshore;
        for(int i=-12;i<=12;i++)
        {
            V p=AtQuay(i*90,-6);
            if(!CitySite(p,23,86)) continue;
            _batch.Flat(p,south,89.9f,12,-.11f,0xa07e60);
            for(int j=-4;j<=4;j++)
            {
                V bollard=p+south*(j*9.95f)+west*4;
                Box(bollard,south,.58f,.52f,-.2f,.74f,0x293740);
                Box(bollard,south,1,.54f,.7f,.92f,0xbd8b42);
            }
            if(low || i%3==0) continue;
            V rail=p+west*2;
            _batch.Quad(At(rail-south*18,.54f),At(rail-south*18,2.1f),At(rail+south*18,2.1f),At(rail+south*18,.54f),
                0xa86346,-2,from:i*61,to:i*61+38);
        }

        // The promenade has a red cycle path, granite edging, old crane tracks
        // and rows of pollarded plane trees. Leave views out over the water.
        for(int j=-34;j<=27;j++)
        {
            V verge=AtQuay(j*34,-32);
            if(!CitySite(verge,27,42) || Math.Abs(j)<2) continue;
            _batch.Flat(verge,south,34,8,-.25f,0x995d50);
            for(int s=-1;s<=1;s+=2)
            {
                _batch.Flat(verge+west*(s*3.82f),south,34,.16f,-.21f,0xe5ccab);
                _batch.Flat(verge+west*(s*1.7f+11),south,34,.21f,-.15f,0x676863);
            }
            if(j%3==0 || j%7==1) continue;
            V tree=verge-west*6;
            uint green=Leaves[Math.Abs(j)%Leaves.Length];
            Crown(tree,-.52f,6,.46f,.28f,0x655441,0,.7f,baseHeight:0);
            Crown(tree,3.8f,7,1.1f,4.2f,green,j,.91f,baseHeight:0);
            Crown(tree,7,10.7f,4.2f,2.4f,green,j,.94f,baseHeight:0);
            Crown(tree,10.7f,12,2.4f,0,green,j,1.02f,baseHeight:0);
        }

        // Steenplein pontoon, passenger boarding bridge and waterbus.
        V pier=AtQuay(82,34);
        if(CitySite(pier,84,150))
        {
            Box(pier,south,118,16,-.5f,.75f,0x756960);
            Box(pier,south,116,15,.74f,1,0xab8762);
            for(int i=-2;i<=2;i++)
            {
                var post=pier+south*(i*24)-west*7;
                Box(post,south,1.52f,1.5f,-.5f,7.2f,0x343e45);
                Box(post,south,1.56f,1.55f,7.2f,8,0xf5ebca);
            }
            Box(pier-west*18,west,30,6,-.13f,1,0xa3a5a2);
            for(int side=-1;side<=1;side+=2)
                Box(pier-west*18+south*(side*2.9f),west,31,.18f,1,2.2f,0x50545c);
            RiverBoat(pier+west*14,south,37,8,0x1f5866,true,low);
            Box(pier,south,32,5,1,6.6f,0x244654);
            Stencil(pier-west*2.56f,west,3,2.35f,"STEENPLEIN",0xf8f2d9);
        }
        // Long, low inland barges, a moored cruise ship and a working tug.
        RiverBoat(AtQuay(-270,126),-south,122,16,0x273c47,false,low);
        RiverBoat(AtQuay(392,188),south,100,14,0x92352a,false,low);
        RiverBoat(AtQuay(630,48),-south,134,18,0x2e4759,true,low);
        RiverBoat(AtQuay(-600,63),south,26,10,0x17615b,false,low);
        for(int i=-3;i<=4;i++)
        {
            V p=AtQuay(-125+i*165,300+(i%3)*21);
            Box(p,south,1.5f,1.5f,-.2f,1.8f,0xb3352b);
            Box(p,south,.64f,.64f,1.8f,3.8f,0xf8e5be);
        }
        // Linkeroever apartments across the river break up the tree line.
        for(int i=-5;i<=5;i++)
        {
            V p=AtQuay(i*165,534+32*(i%2));
            if(!CitySite(p,69,55)) continue;
            float h=39+Math.Abs(i*17)%40;
            Box(p,south,56,23,-.5f,h,0xbfbeb6);
            for(float floor=3;floor<h-1;floor+=3.4f)
                Box(p-west*11.52f,south,54,.24f,floor,floor+1.85f,0x566976);
            Box(p,south,14,12,h,h+4,0x949491);
        }
        if(low) return;
        // Stepped café terraces off the tram corridor at Groenplaats.
        for(int i=0;i<8;i++)
        {
            V p=new(175+i*14,305+4*(i%2));
            if(!CitySite(p,11,11)) continue;
            Box(p,V.UnitX,.14f,.14f,-.5f,3.6f,0x514839);
            Spire(p,2.7f,3.6f,4.7f,.24f,i%3==0?0xa73b2cu:0xefe3c1u);
            Box(p,V.UnitY,7,3,.65f,.83f,0x8e6342);
            _batch.Quad(At(p-new V(4,0),-.27f),At(p-new V(4,0),1.45f),
                At(p+new V(4,0),1.45f),At(p+new V(4,0),-.27f),0xba6752,-2,from:i*13,to:i*13+11);
        }
    }

    // Blender exports triangles. A stable corner coordinate in U restores
    // the original quads for our flat-shaded static city batch. V identifies
    // the paint band, letting each ship keep its own enamel.
    private readonly record struct HullPanel(Vector3 A,Vector3 B,Vector3 C,Vector3 D,int Paint);
    private static HullPanel[]? _scheldtHull;

    private static HullPanel[] ReadRiverHull()
    {
        const string asset="res://Assets/Antwerp/Scheldt.glb";
        if(!ResourceLoader.Exists(asset)) return [];
        var root=ResourceLoader.Load<PackedScene>(asset)?.Instantiate<Node3D>();
        if(root==null) return [];
        try
        {
            var part=root as MeshInstance3D ?? root.FindChild("*",true,false) as MeshInstance3D;
            if(part?.Mesh?.GetSurfaceCount()!=1) return [];
            using var arrays=part.Mesh.SurfaceGetArrays(0);
            using var vertices=arrays[(int)Mesh.ArrayType.Vertex];
            using var uv=arrays[(int)Mesh.ArrayType.TexUV];
            var points=vertices.AsVector3Array();
            if(points.Length==0 || points.Length>1024 || points.Length%4!=0 ||
                uv.VariantType!=Variant.Type.PackedVector2Array) return [];
            var codes=uv.AsVector2Array();
            if(codes.Length!=points.Length) return [];
            var corners=new Vector3[points.Length];
            var bands=new int[points.Length/4];
            var seen=new bool[points.Length];
            for(int i=0;i<points.Length;i++)
            {
                var code=codes[i];
                int index=Mathf.RoundToInt(code.X*1024);
                int paint=Mathf.RoundToInt(Math.Min(code.Y,1-code.Y)*8);
                if((uint)index>=points.Length || seen[index] || (uint)paint>4) return [];
                seen[index]=true;
                corners[index]=part.Transform*points[i];
                bands[index/4]=paint;
            }
            var panels=new HullPanel[bands.Length];
            for(int i=0;i<panels.Length;i++)
                panels[i]=new(corners[i*4],corners[i*4+1],corners[i*4+2],corners[i*4+3],bands[i]);
            return panels;
        }
        finally { root.Free(); }
    }

    private void RiverHull(V p,V f,float length,float width,uint ink,bool low)
    {
        V r=Right(f);
        if(!low && (_scheldtHull??=ReadRiverHull()).Length!=0)
        {
            // 100 × 16 metre reference vessel with the bow on local -Z.
            var halfBeam=r*(width/16);
            var axis=f*(length/100);
            Vector3 Corner(Vector3 point)=>At(p+halfBeam*point.X-axis*point.Z,point.Y);
            ReadOnlySpan<uint> paints=[0x9d422c,ink,0xead8b8,0x202c34,0xaa8d6f];
            foreach(var face in _scheldtHull)
            {
                var a=Corner(face.A);
                var b=Corner(face.B);
                var c=Corner(face.C);
                var normal=(b-a).Cross(c-a).Normalized();
                float shade=.86f+normal.Y*.14f+normal.X*.09f+normal.Z*.11f;
                _batch.Quad(a,b,c,Corner(face.D),paints[face.Paint],shade:shade);
            }
            return;
        }

        // Lighter scenery and the asset fallback retain the curved outline.
        ReadOnlySpan<V> outline=[new(-.5f,.39f),new(-.48f,.5f),new(.32f,.5f),
            new(.415f,.437f),new(.47f,.24f),new(.5f,.012f)];
        V previous=default,lower=default;
        for(int i=0;i<outline.Length;i++)
        {
            V next=p+f*(length*outline[i].X);
            V edge=r*(outline[i].Y*width);
            if(i>0)
            {
                _batch.Quad(At(previous-lower,2.45f),At(previous+lower,2.45f),
                    At(next+edge,2.45f),At(next-edge,2.45f),0xaa8d6f);
                for(int s=-1;s<=1;s+=2)
                    _batch.Quad(At(previous+lower*s*.89f,-.5f),At(previous+lower*s,2.45f),
                        At(next+edge*s,2.45f),At(next+edge*s*.89f,-.5f),ink,shade:.86f+.09f*s);
            }
            if(i==0 || i==outline.Length-1)
                _batch.Quad(At(next-edge*.89f,-.5f),At(next-edge,2.45f),
                    At(next+edge,2.45f),At(next+edge*.89f,-.5f),ink);
            previous=next;
            lower=edge;
        }
    }

    // Pull the upper decks aft and wrap the front glazing around the bow.
    private void ObservationDeck(V front,V f,float beam,float depth,float floor,bool low)
    {
        V r=Right(f);
        int pieces=low?4:10;
        V a=front-r*beam*.45f;
        for(int i=1;i<=pieces;i++)
        {
            float angle=Mathf.Pi*i/pieces;
            V b=front-r*(MathF.Cos(angle)*beam*.45f)+f*(MathF.Sin(angle)*depth);
            void Strip(float bottom,float top,uint paint)
                =>_batch.Quad(At(a,floor+bottom),At(a,floor+top),At(b,floor+top),At(b,floor+bottom),
                    paint,shade:.84f+.15f*MathF.Sin(angle));
            Strip(0,.94f,0xe7e6db);
            Strip(.94f,2.55f,0x234758);
            Strip(2.55f,3,0xf1eddd);
            _batch.Quad(At(front,floor+3),At(a,floor+3),At(b,floor+3),At(front,floor+3),0xf1eddd);
            if(!low) Box(b,f,.17f,.17f,floor+.92f,floor+2.56f,0xf7f5ea);
            a=b;
        }
    }

    private void CruiseDeck(V p,V f,float length,float width,float y,bool low)
    {
        V r=Right(f);
        // Bridge wings, a recessed sun terrace, two covered lifeboats and
        // a pair of radar domes give the moored cruiser its low river profile.
        V helm=p+f*(length*.224f);
        Box(helm,f,6,width*.79f,y,y+2.54f,0xedece0);
        Box(helm,f,6.34f,width*.81f,y+.82f,y+2.17f,0x223d4c);
        Box(helm,f,7.15f,width*.84f,y+2.19f,y+2.61f,0xf1eddd);
        Box(p-f*5,f,35,width*.53f,y,y+.12f,0xb99265);
        for(int s=-1;s<=1;s+=2)
        {
            V pod=p-f*16+r*(s*width*.346f);
            Box(pod,f,7.1f,2.14f,y,y+.83f,0xe96627);
            Box(pod,f,5.6f,1.88f,y+.83f,y+1.6f,0xf98b32);
            Box(pod,f,4.78f,1.64f,y+1.6f,y+1.89f,0xf5ebca);
            if(low) continue;
            V dome=helm+r*s*4;
            Band(dome,y+2.61f,y+3.44f,.98f,.92f,0xeee9d9,8);
            Band(dome,y+3.44f,y+4.05f,.92f,0,0xfef5df,8);
            for(int j=0;j<7;j++)
                Box(p+f*(j*2.7f-9)+r*s*3,f,1.52f,1.98f,y+.12f,y+.52f,0xd7d8c6);
        }
    }

    private void RiverBoat(V p,V f,float length,float width,uint ink,bool passenger,bool low)
    {
        if(!CitySite(p,length*.52f+width,length+10)) return;
        V r=Right(f);
        V stern=p-f*(length*.5f);
        RiverHull(p,f,length,width,ink,low);
        V bridge=passenger?p:stern+f*7;
        int decks=passenger && length>65?4:1;
        bool cruise=decks>1;
        float nose=passenger?width*.38f:0;
        float span=passenger?length*.70f-nose:10;
        for(int i=0;i<decks;i++)
        {
            float y=2.45f+i*3;
            if(i>0) span-=i==3?9:4;
            V cabin=bridge-f*(nose*.5f+.45f*i);
            Box(cabin,f,span,width*.89f,y,y+3,0xe7e6db);
            Box(cabin,f,span+.11f,width*.9f,y+.94f,y+2.55f,0x234758);
            if(passenger)
            {
                ObservationDeck(cabin+f*(span*.5f),f,width,nose,y,low);
                for(int sign=-1;sign<=1;sign+=2)
                {
                    V row=cabin+r*(sign*width*.451f);
                    for(float x=-span*.5f+.9f;x<span*.5f;x+=2.2f)
                        Box(row+f*x,f,.16f,.12f,y+.92f,y+2.58f,0xf7f5ea);
                    V railing=cabin+r*(sign*width*.465f);
                    Box(railing,f,span,.1f,y+3.46f,y+3.57f,0xdfd5bd);
                    int gaps=(int)MathF.Ceiling(span/(low?10:4));
                    for(int j=0;j<=gaps;j++)
                    {
                        V post=railing+f*(span*((float)j/gaps-.5f));
                        _batch.Quad(At(post-f*.06f,y+3),At(post-f*.06f,y+3.46f),
                            At(post+f*.06f,y+3.46f),At(post+f*.06f,y+3),0xdfd5bd);
                    }
                    if(i==0 && length>65)
                        Stencil(p+r*(sign*width*.504f),-r*sign,.58f,1.1f,"ANTWERPEN",0xf7e9bc);
                }
            }
            Box(cabin,f,span+.43f,width*.93f,y+2.8f,y+3,0xf1eddd);
        }
        float top=2.45f+decks*3;
        if(cruise) CruiseDeck(p,f,length,width,top,low);
        else
        {
            Box(bridge,f,7,6,top,top+2.7f,0xe5e5db);
            Box(bridge,f,7.2f,6.12f,top+1,top+2.34f,0x253d4b);
        }
        Box(bridge+f*3,f,.32f,.32f,top+(cruise?0:2.7f),top+9,0xedece0);
        Box(bridge+f*3,r,4,.32f,top+6.6f,top+7,0xf5f2e7);
        if(passenger)
        {
            Box(bridge-f*(span*.34f),f,3.6f,4,top,top+4,0x9a3e34);
            Box(bridge-f*(span*.34f),f,3.7f,4.1f,top+4,top+5.1f,0x242f3b);
        }
        else if(length>50)
        {
            ReadOnlySpan<uint> containers=[0x476974,0x9e4736,0xb19a63,0x586e51,0x89332c,0x244d75];
            for(int j=0;j<3;j++)
            for(int i=0;i<(int)((length-25)/12);i++)
            for(int k=0;k<2+(j+i)%2;k++)
            {
                V slot=stern+f*(21+12*i)+r*((j-1)*3.95f);
                Box(slot,f,11.8f,3.78f,2.45f+3*k,5.34f+3*k,containers[(i*3+j+k*2)%6]);
            }
        }
    }

    // Awning, ridge cornice, chimney and brick shopfront. Use no extra materials.
    private void ShopFront(V p,V along,V across,float w,float depth,float height,int variant,bool dock)
    {
        if((variant&1)==0)
            Box(p+along*(w*.23f),along,1.12f,1.54f,height,height+(dock?2:5.2f),0x834c3f);
        for(int s=-1;s<=1;s+=2)
        {
            V face=p+across*(s*depth),outer=face+across*(s*1.92f);
            Box(face,along,w+.19f,.44f,height-.26f,height+.16f,0xe2d2b7);
            uint cloth=variant switch {0 or 4=>0x913626u,1 or 5=>0x22483cu,2 or 6=>0xd6ac60u,_=>0x2a4359u};
            if(dock)
            {
                Box(face,along,w,.47f,3.39f,3.68f,0x72594d);
                continue;
            }
            var half=along*(w*.458f);
            _batch.Quad(At(face-half,3.48f),At(face+half,3.48f),At(outer+half,2.67f),At(outer-half,2.67f),cloth);
            Box(outer,along,w*.92f,.1f,2.33f,2.69f,cloth);
            if(variant%3!=0) continue;
            for(int i=-3;i<=3;i++)
            {
                V band=along*(w*i*.125f);
                V a=face+band,b=outer+band;
                _batch.Quad(At(a-along*.18f,3.51f),At(a+along*.18f,3.51f),At(b+along*.18f,2.7f),At(b-along*.18f,2.7f),0xf3eace);
            }
        }
    }
}
