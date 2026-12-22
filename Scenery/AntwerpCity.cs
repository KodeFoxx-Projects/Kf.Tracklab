using Godot;
using System;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class CircuitWorld
{
    // Same datum as Core/Antwerp.cs. Fixed buildings stay in place across layouts.
    // The street collision geometry uses the same rail samples and pit openings.
    private void StreetWall(Sample a,Sample b,float offset)
    {
        var p=a.Position+Right(a.Tangent)*offset;
        var q=b.Position+Right(b.Tangent)*offset;
        float h=EdgeHeight(a,offset), k=EdgeHeight(b,offset);
        uint colour=((int)(a.Distance/24)%5) switch { 0=>0x862335u,1=>0x21435du,_=>0xe3dbc5u };
        _batch.Quad(At(p,h-.55f),At(p,h+1.12f),At(q,k+1.12f),At(q,k-.55f),colour,WallPaint,.86f);
        Strip(a,b,offset,offset,offset*1.04f,offset*1.04f,1.12f,0xe9e5db,WallPaint);
        if(!_coarse)
        {
            CatchNet(At(p,h+1.12f),At(p,h+3.33f),At(q,k+3.33f),At(q,k+1.12f),a.Distance,b.Distance);
            _batch.Quad(At(p,h+3.33f),At(p,h+3.41f),At(q,k+3.41f),At(q,k+3.33f),0x445159);
        }
    }

    private bool CitySite(V p,float w,float d) =>
        _clearance.Fits(p,V.UnitX,w+10,d+10) && ClearOfProps(p,V.UnitX,w,d);

    private readonly System.Collections.Generic.List<V> _cityStands=new(5);
    internal int CityStandCount=>_clearance.Street?_cityStands.Count:0;

    // Temporary bleachers face the road, clear of the pit merge, waterfront
    // promenade and museum basins. Edited layouts can bypass any of these sites.
    private void DrawCityStands(Layout layout)
    {
        _cityStands.Clear();
        void Site(V landmark,int side)
        {
            int best=-1;
            float range=44*44;
            for(int i=0;i<layout.Road.Length;i++)
            {
                var sample=layout.Road[i];
                float d=V.DistanceSquared(sample.Position,landmark);
                if(sample.Segment==layout.PitSegment || d>=range) continue;
                best=i;
                range=d;
            }
            if(best<0) return;
            var a=layout.Road[best];
            V f=a.Tangent, outward=Right(f)*side, p=a.Position+outward*29;
            if(!_clearance.Fits(p,f,56,28) || !ClearOfProps(p,f,56,28)) return;
            foreach(var other in MainStands)
                if(V.DistanceSquared(p,other)<85*85) return;
            _batch.Align(a);
            StandBlock(p,f,-outward,_cityStands.Count,StandType.Quayside);
            _cityStands.Add(p);
            MainStands.Add(p);
        }
        Site(new(103,-79),-1);
        Site(new(150,-238),1);
        Site(new(197,-420),1);
        Site(new(443,-970),-1);
        Site(new(868,560),-1);
        _batch.Align(default);
    }

    private void DrawAntwerp(Layout layout,bool low,bool docks)
    {
        _batch.Align(default);
        var quay=V.Normalize(new V(-.31f,1));
        var edge=new V(-80,0);
        // Long quay and historic harbour basins. The river runs south-west.
        _batch.Flat(edge+Right(quay)*215,quay,4200,430,-.14f,0x31535a,-5,1);
        for(int i=-5;i<=5;i++) RegisterWater(edge+Right(quay)*215+quay*(i*380),-.14f,290);
        _batch.Flat(edge,quay,4200,4,-.08f,0xbdafa0);
        void Basin(V p,float length,float width)
        {
            if(!CitySite(p,length,width)) return;
            _batch.Flat(p,V.UnitX,length+8,width+8,-.23f,0x806e5d);
            _batch.Flat(p,V.UnitX,length,width,-.14f,0x244551,-5,.43f);
            RegisterWater(p,-.14f,.5f*MathF.Sqrt(length*length+width*width));
            // Parallel pontoons and moored boats with thin, visually distinct masts.
            for(int i=-1;i<=1;i++)
            {
                V jetty=p+new V(i*length*.28f,-width*.12f);
                _batch.Flat(jetty,V.UnitY,width*.76f,3,-.05f,0xc0ad99);
                for(int s=-1;s<=1;s+=2)
                for(int j=0;j<(low?3:6);j++)
                {
                    var boat=jetty+new V(s*(8+j%3),j*17-38);
                    float hull=10+j%3*1.5f;
                    Box(boat,V.UnitX,hull,3.8f,-.41f,1.1f,j%4==0?0x25445cu:0xe9e3d6u);
                    Box(boat,V.UnitX,5,3,1.1f,2.1f,0x9caeb3);
                    Box(boat,V.UnitX,.16f,.16f,1.8f,13+j%3*3,0xe1e0cf);
                }
            }
        }
        Basin(new(375,-712),180,204);
        Basin(new(738,-744),303,199);
        PlaceDockCranes(edge,quay,low);
        DrawScheldt(edge,quay,low);
        DrawMuseum(low,docks);
        DrawCityStands(layout);
        DrawBlocks(low);
        DrawStreetFurniture(layout,low);
        _batch.Align(default);
        DrawAntwerpLandmarks(low);
    }

    private MultiMesh? _cranes;
    private Transform3D _craneLocal;

    private void PlaceDockCranes(V edge,V quay,bool low)
    {
        const string model="res://Assets/Antwerp/Rijnkaai.glb";
        if(_cranes==null && !low && ResourceLoader.Exists(model))
        {
            Imports.Crane??=GD.Load<PackedScene>(model);
            var root=Imports.Crane.Instantiate<Node3D>();
            try
            {
                var part=root as MeshInstance3D ?? root.FindChild("*",true,false) as MeshInstance3D;
                if(part!=null)
                {
                    _craneLocal=part.Transform;
                    for(Node? n=part.GetParent();n is Node3D up;n=up.GetParent()) _craneLocal=up.Transform*_craneLocal;
                    _cranes=new MultiMesh { TransformFormat=MultiMesh.TransformFormatEnum.Transform3D, Mesh=part.Mesh, InstanceCount=6 };
                    AddChild(new MultiMeshInstance3D { Name="Rijnkaai",Multimesh=_cranes });
                    MaterialWarmup.Submit(this,_cranes);
                }
            }
            finally { root.Free(); }
        }
        int count=0;
        for(int i=0;i<6;i++)
        {
            var p=edge-quay*(320+124*i)-Right(quay)*19;
            if(!CitySite(p,32,28)) continue;
            if(low || _cranes==null) { DockCrane(p,i); continue; }
            var basis=new Basis(Vector3.Up,-.31f+.17f*(i%3-1)).Scaled(Vector3.One*(.95f+i%3*.06f));
            _cranes.SetInstanceTransform(count++,new Transform3D(basis,At(p,-.42f))*_craneLocal);
        }
        if(_cranes!=null) _cranes.VisibleInstanceCount=count;
    }

    private void DockCrane(V p,int index)
    {
        if(!CitySite(p,22,22)) return;
        uint paint=index%3==0?0xb75837u:0x355457u;
        Box(p,V.UnitX,13,13,-.5f,1,paint);
        for(int s=-1;s<=1;s+=2)
        {
            Box(p+new V(0,s*5),V.UnitX,3,2,1,12,paint);
            V pivot=p+new V(0,s*1.2f);
            V tip=pivot+new V(-24-index%2*5,-8);
            _batch.Quad(At(pivot,15),At(pivot,18),At(tip,34),At(tip,33),paint);
            _batch.Quad(At(pivot+V.UnitX*5,22),At(pivot+V.UnitX*5,22.26f),At(tip,34.2f),At(tip,34),0x2a3640);
            Box(tip,V.UnitX,.13f,.13f,10+index*2,34,0x303838);
        }
        Box(p,V.UnitX,11,12,12,14,paint);
        Box(p,V.UnitX,6,6,14,20,0xedcb89);
        Box(p,V.UnitX,6.1f,6.1f,16,19,0x344c56);
        Box(p+new V(5,0),V.UnitY,7,3,14,23,paint);
    }

    private void DrawMuseum(bool low,bool docks)
    {
        // MAS, an offset red sandstone stack with a glazed promenade winding
        // around all four sides. The outside quarter turns by one face per level.
        var p=new V(517,-701);
        if(!CitySite(p,44,44)) return;
        if(docks) SetFlyoverSite("MAS  /  Eilandje",p,62);
        Box(p,V.UnitX,44,44,-.5f,1,0x8c4a3e);
        for(int i=0;i<10;i++)
        {
            float h=1+5.9f*i;
            V f=(i%4) switch {0=>V.UnitX,1=>V.UnitY,2=>-V.UnitX,_=>-V.UnitY};
            V r=Right(f);
            Box(p-f*4,f,32,40,h,h+5.9f,i%3==1?0xad4632u:0x983722u);
            Box(p+f*16,f,7.88f,40,h,h+5.85f,0x67929d);
            if(!low) for(int j=-19;j<=19;j++)
                Box(p+f*19.98f+r*j,f,.18f,.18f,h,h+5.85f,j%2==0?0xa9c6c6u:0x496975u);
            Box(p,f,40,40,h+5.85f,h+5.95f,0x682f26);
        }
        Box(p,V.UnitX,35,35,60,61,0xb85b43);
        Box(p,V.UnitX,23,18,61,62,0x404550);
    }

    private void DrawStreetFurniture(Layout layout,bool low)
    {
        float next=35;
        int n=0;
        var road=layout.Road;
        for(int i=1;i<road.Length-1;i++)
        {
            var a=road[i];
            if(a.Distance<next || a.Segment==layout.PitSegment) continue;
            next=a.Distance+(low?83:42);
            n++;
            int side=n%3==0?-1:1;
            if(!_clearance.Guardrail(i,side)) continue;
            var f=a.Tangent;
            var r=Right(f)*side;
            V p=a.Position+r*14;
            if(!_clearance.Fits(p,f,4,3) || !ClearOfProps(p,f,4,3)) continue;
            _batch.Align(a);
            Box(p,f,.29f,.29f,-.5f,7.8f,0x354752);
            Box(p-r*1.3f,f,.24f,2.7f,7.52f,7.79f,0x435361);
            Box(p-r*2.7f,f,.82f,1.14f,7.43f,7.65f,0xffe6af);
            if(n%3!=0)
            {
                V q=p+r*.6f;
                _batch.Quad(At(p,a.Height+3.6f),At(p,a.Height+7.15f),At(q,a.Height+7.15f),At(q,a.Height+3.6f),n%2==0?0xb02135u:0xf4bf49u);
                DrawCircuitBadgeAt(q,f,a.Height);
            }
            if(low || n%4==0) continue;
            V fans=p+r*1.4f;
            if(!_clearance.Fits(fans,f,14,4) || !ClearOfProps(fans,f,14,4)) continue;
            // The roadside spectators look toward approaching traffic.
            // Keep each person in the same slot and turnout group. Fanning
            // the poses avoids a single thin ribbon along the director lens.
            for(int person=0;person<18;person++)
            {
                float seed=n*24+person;
                var pivot=fans+f*((person-8.5f)*(2f/3))+r*(.16f*MathF.Sin(seed*1.72f));
                var span=V.Normalize(f-r*(.83f+.24f*MathF.Cos(seed*2.35f)))/3;
                _batch.Quad(_batch.Aligned(pivot-span,-.38f),_batch.Aligned(pivot-span,1.78f),
                    _batch.Aligned(pivot+span,1.78f),_batch.Aligned(pivot+span,-.38f),
                    0x82333a,-2,from:seed,to:seed+1);
            }
            if(n%5==1) MainStands.Add(fans);
        }
        _batch.Align(default);
        void DrawCircuitBadgeAt(V q,V f,float h)
        {
            for(int j=0;j<3;j++)
            {
                V p=q+f*(j*.51f);
                _batch.Quad(At(p,h+6.1f),At(p,h+7.14f),At(p+f*.52f,h+7.14f),At(p+f*.52f,h+6.1f),
                    j==0?0x1d2123u:j==1?0xffd139u:0xd92637u);
            }
        }
    }

    private static readonly uint[] Brick=[0xb86a50,0xdbc0a0,0x905044,0xdfd5c5,0xb1937b,0x9a6d55,0xd5ad79];
    private bool NearStand(V p)
    {
        foreach(var stand in _cityStands) if(V.DistanceSquared(stand,p)<54*54) return true;
        return false;
    }

    private void DrawBlocks(bool low)
    {
        // Reserve the quays, market, cathedral, financial tower, castle and basins.
        // Generate a stable set of blocks without advancing the simulation RNG.
        for(int j=-32;j<=24;j++)
        for(int i=-5;i<=30;i++)
        {
            // Tighter historic streets follow the bend in the old quay.
            float bend=10*MathF.Sin(i*.64f+j*.14f), skew=12*MathF.Sin(j*.52f-i*.12f);
            V p=new(i*44+skew,j*44+bend);
            bool Near(float x,float y,float a,float b)=>Math.Abs(p.X-x)<a && Math.Abs(p.Y-y)<b;
            if(p.X<(p.Y<0?95:5)-p.Y*.31f || Near(62,191,41,62) || Near(0,0,72,72) || Near(220,238,93,76) || Near(162,177,47,45) || Near(234,143,76,34) ||
               Near(473,455,70,65) || Near(586,-726,340,154) || Near(0,520,170,290)) continue;
            uint seed=unchecked((uint)(i*75319^j*37397)*2654435761u);
            if(!CitySite(p,36,36) || NearStand(p)) continue;
            bool quayFront=p.X+.31f*p.Y<205;
            if(quayFront && p.Y>300 && p.Y<710 && p.X+.31f*p.Y<65) continue;
            if(seed%13==0)
            {
                _batch.Flat(p,V.UnitX,32,31,-.15f,0x66865a);
                if(!low) for(int t=-1;t<=1;t++)
                {
                    var q=p+new V(9*t,5*(t*t-1));
                    Crown(q,-.6f,6,.45f,.3f,0x624b3c,0,.7f,baseHeight:0);
                    Crown(q,2,5,1.2f,4.2f,Leaves[(int)(seed%3)],t,.7f,baseHeight:0);
                }
                continue;
            }
            bool centre=p.Y>-310 && p.Y<590 && p.X<780;
            bool dock=p.Y<=-310 && p.Y>-1024 && p.X<1050;
            float height=centre ? 13+seed%9 : dock ? 10+seed%13 : 14+seed%17;
            bool fine=!low && centre;
            int units=fine?3:1;
            float width=26+seed%8;
            float w=width/units;
            float depth=11+(seed>>4)%6;
            float angle=(float)((seed>>12)%9-4f)*.021f;
            V along=new(MathF.Cos(angle),MathF.Sin(angle)),across=Right(along);
            for(int n=0;n<units;n++)
            {
                V pt=p+along*((n+.5f)*w-width*.5f);
                float h=height+(seed+n*5)%4;
                uint paint=Brick[(seed+n)%Brick.Length];
                var arm=along*(w*.5f); var endWall=across*depth;
                Span<V> corners=[pt-arm-endWall,pt+arm-endWall,pt+arm+endWall,pt-arm+endWall];
                for(int face=0;face<4;face++)
                {
                    var a=corners[face]; var b=corners[(face+1)%4];
                    _batch.Quad(At(a,-.52f),At(a,h),At(b,h),At(b,-.52f),paint,-4,face<2?.92f:.72f,0,V.Distance(a,b));
                }
                if(!low && (centre || dock) && (seed+n)%4!=0)
                    ShopFront(pt,along,across,w,depth,h,(int)((seed+n)%8),dock);
                if(centre)
                {
                    uint tile=(n+seed)%3==0?0xa54e3du:0x494850u;
                    var peak=pt+endWall; var end=pt-endWall;
                    for(int s=-1;s<=1;s+=2)
                    {
                        var side=arm*s;
                        _batch.Quad(At(peak+side,h),At(peak,h+6),At(end,h+6),At(end+side,h),tile,0,s<0?.84f:1);
                        var gable=pt+endWall*s;
                        _batch.Quad(At(gable-side,h),At(gable,h+6),At(gable,h+6),At(gable+side,h),paint);
                    }
                }
                else
                {
                    _batch.Flat(pt,along,w,depth*2,h,(seed%3) switch { 0=>0x706f6bu,1=>0x9c9488u,_=>0x56595cu });
                    if(!low && seed%2==0) Box(pt,along,8,11,h,h+2,0xb7b9b1);
                }
            }
        }
    }
}
