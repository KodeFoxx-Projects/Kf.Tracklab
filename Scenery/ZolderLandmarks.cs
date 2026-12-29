using System;
using System.Collections.Generic;
using Godot;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class CircuitWorld
{
    private readonly List<(V position,float radius)> _zolderSites=[];
    private CanalRotors? _canalRotors;
    internal bool HasZolderControl { get; private set; }
    private void ClearZolderTrees()
    {
        foreach (var (position,radius) in _zolderSites) Reserve(_cleared,position,radius);
    }

    private void DrawZolderLandmarks(Circuit c,Layout layout,bool low)
    {
        _zolderSites.Clear();
        HasZolderControl=false;
        if (_canalRotors!=null)
        {
            _canalRotors.Visible=false;
            _canalRotors.SetProcess(false);
        }
        if (_venue.Sign!="ZOLDER" || layout.Pit.Length<2 || layout.Intersects) return;
        var pit=layout.Pit;
        var center=SampleAt(pit,pit[^1].Distance*.5f);
        V f=center.Tangent,r=Right(f)*layout.PitSide;
        V straight=center.Position-r*V.Dot(center.Position-pit[0].Position,r);
        // The hospitality tower is outside the straight, opposite the
        // control building. Leave both the live lane and garage doors free.
        V tower=straight-f*134-r*(c.Width*.5f+24);
        V control=center.Position-f*134+r*20;
        if (_clearance.Fits(tower,f,28,24) && ClearOfProps(tower,f,28,24))
        {
            _zolderSites.Add((tower,30));
            _batch.Align(new Sample { Height=_terrain.Ground(tower,out _) });
            ZolderLodges(tower,f,r,low);
            SetFlyoverSite("Zolder VIP tower",tower,20);
        }
        if (_clearance.Fits(control,f,34,19) && ClearOfProps(control,f,34,19))
        {
            HasZolderControl=true;
            _zolderSites.Add((control,34));
            _batch.Align(new Sample { Height=_terrain.Ground(control,out _) });
            ZolderRaceControl(control,f,r,low);
        }
        var bridges=Geometry.ZolderBridges(layout);
        ZolderBridge(bridges.Main,layout.PitSide,"ZOLDER",0x182d3e,low);
        ZolderBridge(bridges.Terlaemen,0,"TERLAEMEN",0x994034,low,true);
        ZolderBridge(bridges.Limburg,0,"LIMBURG",0x175963,low);
        ZolderEntrance(layout,low);
        CanalTurbines();
        _batch.Align(default);
    }

    private void ZolderLodges(V p,V f,V r,bool low)
    {
        const uint ink=0x20343e,stone=0xe0ded4;
        Box(p,f,18,15,-3,.5f,0x858983);
        Box(p,f,12,10,.5f,3.8f,ink);
        Box(p-r*6,f,6,5,.3f,21,0x596068);
        Box(p-r*6,f,6.6f,5.6f,21,21.5f,stone);
        for(int level=0;level<4;level++)
        {
            float y=3.6f+level*3.65f;
            Box(p,f,14.4f,11.8f,y,y+.65f,ink);
            Box(p,f,14.6f,12,y+.65f,y+.82f,stone);
            Box(p,f,14,11.4f,y+.82f,y+3.65f,level%2==0?0x375d72u:0x406879u);
            if(low) continue;
            for(int i=-4;i<=4;i++)
                Box(p+f*(1.73f*i)+r*5.73f,f,.13f,.19f,y+.82f,y+3.65f,ink);
            for(int side=-1;side<=1;side+=2)
            for(int i=-3;i<=3;i++)
                Box(p+f*(7*side)+r*(1.85f*i),f,.16f,.12f,y+.82f,y+3.65f,ink);
        }
        Box(p,f,15.2f,12.6f,18.2f,18.65f,stone);
        Box(p,f,15,12.4f,18.65f,19.65f,0x77919a);
        Box(p,f,15.1f,12.5f,19.65f,19.81f,ink);
        V panel=p+r*6.2f;
        Box(panel,f,14,1,1.05f,3.72f,0x15426a);
        Stencil(panel+r*.55f,-r,1.42f,1.94f,"ZOLDER",0xf4f5ea);
        V pole=p-r*6;
        Box(pole,f,.17f,.17f,21.5f,29.3f,0xc0c1bb);
        VenueFlag(pole,29,4.2f,CircuitFlag.Belgium);
    }

    private void ZolderRaceControl(V p,V f,V r,bool low)
    {
        const uint pale=0xf2f1e9,dark=0x202c33;
        Box(p,f,30,15,-3,3.6f,0xb5352e);
        Box(p,f,29.6f,14.6f,3.6f,8.4f,0x345368);
        Box(p-r*1.6f,f,30,15.2f,3.6f,4.1f,pale);
        Box(p,f,30,15,8.4f,9.1f,dark);
        Box(p-r*8.74f,f,30,.18f,4.1f,5.3f,dark);
        if(!low)
        {
            for(int i=-6;i<=6;i++)
                Box(p-r*7.37f+f*(i*2.35f),f,.18f,.18f,4.1f,8.4f,pale);
            for(int i=-3;i<=3;i++)
                Box(p-r*7.53f+f*(i*4.1f),f,3.6f,.2f,.05f,2.7f,0x492c2e);
        }
        // The high-contrast block is legible from the final chicane.
        V wall=p-f*15.05f;
        Box(wall,f,.25f,15,3.6f,9.6f,dark);
        for(int i=0;i<10;i++)
        for(int j=i%2;j<4;j+=2)
            Box(wall-f*.17f+r*((i-4.5f)*1.5f),f,.11f,1.5f,3.6f+j*1.5f,5.1f+j*1.5f,pale);
        Box(p-r*6.5f,f,30,2,8.6f,11.4f,dark);
        Stencil(p-r*7.55f,r,9.03f,1.94f,"RACE CONTROL",pale);
    }

    // Keep spans aligned to the actual road. A moved straight, a prop in
    // the way or another layout leg at a footing suppresses the crossing.
    private void ZolderBridge(Sample? anchor,int pitSide,string text,uint paint,bool low,bool gate=false)
    {
        if(anchor is not { } road) return;
        V p=road.Position,f=road.Tangent,r=Right(f);
        var (a,b)=Geometry.ZolderFootings(pitSide);
        V mid=p+r*((a+b)/2);
        if(!_clearance.Fits(p+r*a,f,7,7) || !_clearance.Fits(p+r*b,f,7,7)) return;
        _batch.Align(new Sample { Height=road.Height });
        const uint ink=0x20343e,pale=0xf5f2e7,gold=0xf2ba27;
        float span=b-a+3;
        Box(mid,r,span,4.2f,6.46f,7.2f,ink);
        _batch.Flat(mid,r,span,4.2f,6.46f,0x343b40);
        Box(mid,r,span,4.2f,10.26f,10.48f,pale);
        for(int side=-1;side<=1;side+=2)
        {
            V post=p+r*(side<0?a:b);
            _zolderSites.Add((post,16));
            float h=_terrain.Ground(post,out _)-road.Height;
            Box(post,f,4.1f,2.8f,Math.Min(h-1,4),6.5f,0xbcb8a9);
            // Protected plinth and drain on the existing pier, away from the lane.
            Box(post,f,4.18f,2.88f,Math.Min(h-1,1),1.4f,ink);
            Box(post,f,4.18f,2.88f,1.4f,1.62f,gold);
            if(!low)
            {
                var pipe=post-f*2.15f+r*side*1.04f;
                Box(pipe,f,.23f,.23f,Math.Min(h-1,1),5.98f,0x47535d);
                for(int j=0;j<3;j++)
                    Box(pipe,f,.31f,.31f,1.7f+j*1.7f,1.88f+j*1.7f,pale);
            }
            Box(post,f,4.3f,3.3f,5.7f,6.46f,ink);
            ZolderSteps(post,r*side,road.Height,low);
            V view=f*side, edge=mid-view*1.98f;
            Box(edge,r,span,.19f,6.74f,8.94f,paint);
            Box(edge,r,span,.23f,6.64f,6.83f,gold);
            Box(edge,r,span,.23f,8.94f,9.08f,pale);
            Stencil(p-view*2.12f,view,7.15f,1.55f,text,pale);
            if(gate)
            {
                V sign=post-view*2.1f;
                Box(sign,r,6,.16f,6.76f,8.94f,gold);
                Stencil(sign-view*.1f,view,7.34f,1.08f,"GATE 4",ink);
            }
            int bays=pitSide==0?12:18;
            for(int i=0;i<=bays;i++)
            {
                V mullion=edge+r*((i/(float)bays-.5f)*(span-.3f));
                Box(mullion,r,.18f,.18f,9.08f,10.26f,ink);
                if(low || i==bays) continue;
                V next=mullion+r*((span-.3f)/bays);
                Brace(mullion,i%2==0?9.08f:10.26f,next,i%2==0?10.26f:9.08f,.22f,pale);
            }
            if(!low) Brace(post,3.2f,post-r*side*4,6.5f,.88f,0x929184);
        }
    }

    // Two flights, with the bottom landing tied to local ground.
    private void ZolderSteps(V pier,V outwards,float datum,bool low)
    {
        V mid=pier+outwards*9, foot=pier+outwards*16.5f;
        if(!_clearance.Fits(mid,outwards,20,6) || !ClearOfProps(mid,outwards,20,6)) return;
        _zolderSites.Add((mid,16));
        float end=_terrain.Ground(foot,out _)-datum-.31f;
        float landing=(7.2f+end)*.5f;
        Box(mid,outwards,1.4f,3,-2,landing,0xb7b5a7);
        Box(foot+outwards,outwards,2,3.6f,end-1,end,0xb7b5a7);
        V cross=Right(outwards);
        for(int flight=0;flight<2;flight++)
        {
            V start=pier+outwards*(1.5f+8.2f*flight);
            float high=flight==0?7.2f:landing, drop=7.2f-landing;
            int steps=low?8:22;
            for(int i=0;i<steps;i++)
            {
                float y=high-drop*(i+1)/steps;
                Box(start+outwards*(6.8f*(i+.5f)/steps),outwards,6.8f/steps,3,
                    y-drop/steps-.18f,y,0xd1d0c0);
            }
            for(int side=-1;side<=1;side+=2)
            {
                V rail=start+cross*(side*1.5f);
                Brace(rail,high-.16f,rail+outwards*6.8f,high-drop-.16f,.45f,0x33474b);
                Brace(rail,high+1,rail+outwards*6.8f,high-drop+1,.16f,0xe7b42a);
                if(flight==0) Box(rail+outwards*7.5f,outwards,1.4f,.1f,landing+.91f,landing+1,0xe7b42a);
                for(int i=0;i<=4;i++)
                {
                    float y=high-drop*i/4;
                    Box(rail+outwards*(1.7f*i),outwards,.11f,.11f,y-.4f,y+1,0x33474b);
                }
            }
        }
    }

    // Gate 1 is the vehicle entrance, separate from spectator bridge 4.
    // Show its outer portal in the bank at the crest before Bolderberg.
    private void ZolderEntrance(Layout layout,bool low)
    {
        V target=new(626,-248.5f);
        foreach(var road in layout.Road)
        {
            if(V.DistanceSquared(road.Position,target)>4 || Math.Abs(road.Grade)>.04f) continue;
            V f=road.Tangent, outwards=-Right(f), site=road.Position+outwards*37;
            if(!_clearance.Fits(site,f,44,46) || !ClearOfProps(site,f,44,46)) return;
            _zolderSites.Add((site,32));
            _batch.Align(new Sample {Height=road.Height});
            V mouth=site-outwards*10, tunnel=mouth-outwards*4;
            const uint concrete=0xc6c2b5, green=0x1d5644, gold=0xf5bd29, pale=0xfffaeb;
            Box(tunnel,f,12,8,4.2f,5.1f,concrete);
            _batch.Flat(tunnel,f,12,8,5.13f,0x6a9556,2);
            _batch.Flat(tunnel,f,10,8,4.2f,0x444642);
            Box(mouth-outwards*7.9f,f,10,.3f,-1,4.2f,0x0d1518);
            Box(mouth+outwards*11,outwards,37,10,-1.7f,-.2f,0x555753);
            Box(mouth+outwards*.1f,f,12.4f,.3f,4.17f,5.65f,green);
            Stencil(mouth+outwards*.29f,-outwards,4.4f,.98f,"GATE 1",pale);
            for(int i=0;i<5;i++)
                _batch.Flat(mouth+outwards*(2+6*i),outwards,3,.14f,-.17f,pale);
            // Taper the sod to the terrain beyond the road fence, leaving
            // the deep recess and the service lane open on the outside.
            Vector3 Verge(V p)=>At(p,_terrain.Ground(p,out _)-.65f);
            V back=mouth-outwards*8, bank=back-outwards*4;
            _batch.Quad(_batch.Aligned(back-f*6,5.1f),_batch.Aligned(back+f*6,5.1f),
                Verge(bank+f*19),Verge(bank-f*19),0x6a9556,2);
            for(int side=-1;side<=1;side+=2)
            {
                V flank=f*side;
                V edge=mouth+flank*6, foot=mouth+flank*19;
                _batch.Quad(_batch.Aligned(edge,5.1f),_batch.Aligned(back+flank*6,5.1f),
                    Verge(bank+flank*19),Verge(foot),0x6a9556,2);
                _batch.Quad(_batch.Aligned(edge,-1),_batch.Aligned(edge,5.1f),
                    Verge(foot),_batch.Aligned(foot,-1),concrete,shade:.79f);
                Box(mouth+flank*5.45f,f,1.18f,.18f,-1,4.2f,gold);
                Box(mouth+flank*5.18f+outwards*5,outwards,10,.4f,-1,.6f,concrete);
                Box(tunnel+flank*6.05f,f,.3f,7,5.1f,6.35f,green);
                Stencil(tunnel+flank*6.23f,-flank,5.29f,.83f,"ZOLDER",pale);
                _batch.Flat(mouth+flank*4.4f+outwards*14,outwards,28,.14f,-.17f,pale);
                Stencil(mouth+flank*2.35f+outwards*10,flank,-.17f,1.7f,">",pale,true);
                for(int i=0;i<4;i++)
                {
                    V bay=mouth-outwards*(1+2*i);
                    uint tint=i switch { 0=>0x777974,1=>0x4a5050,2=>0x31383c,_=>0x1d2123 };
                    Box(bay+flank*5.45f,f,1.1f,2,-1,4.2f,tint);
                    _batch.Flat(bay+flank*2.5f,outwards,2,5,-.15f,tint);
                    Box(mouth+flank*5.45f,f,1.2f,.21f,.1f+i,.46f+i,0x233440);
                    if(!low) Box(bay+flank*4.86f,outwards,.68f,.12f,2.7f,2.91f,0xffd686);
                }
                V pole=tunnel+flank*5.45f;
                Box(pole,f,.12f,.12f,5.1f,10.3f,concrete);
                VenueFlag(pole,10.25f,3,CircuitFlag.Belgium);
            }
            V hut=mouth-f*7.4f+outwards*7;
            Box(hut,f,3.4f,4,-1,1,green);
            Box(hut,f,3.4f,4,1,2.5f,0x365568);
            Box(hut,f,4.6f,5.3f,2.5f,2.84f,gold);
            Stencil(hut+outwards*2.04f,-outwards,.12f,.63f,"INFO",pale);
            return;
        }
    }

    private static readonly V[] CanalSites=[new(-604,171),new(-825,359),new(-847,51)];
    private void CanalTurbines()
    {
        if (_canalRotors==null)
        {
            _canalRotors=new CanalRotors { Name="AlbertCanal", CastShadow=GeometryInstance3D.ShadowCastingSetting.Off };
            AddChild(_canalRotors);
        }
        int count=0;
        foreach (var p in CanalSites)
        {
            if (!_clearance.Fits(p,V.UnitX,67,67) || !ClearOfProps(p,V.UnitX,39,39)) continue;
            _zolderSites.Add((p,24));
            float ground=_terrain.Ground(p,out _);
            _batch.Align(new Sample { Height=ground });
            Band(p,-2,1.4f,5,5,0xa5aaa7);
            Band(p,1.4f,80,2.77f,1.66f,0xe6e9e9);
            Band(p,80,83.5f,2.35f,2.28f,0xf5f3ed);
            Band(p,83.5f,84,2.28f,0,0xe7e5df);
            _canalRotors.Axes[count++]=At(p,ground+81.7f);
        }
        _canalRotors.ShowRotors(count);
    }

    // One cached mesh across all three towers. Running the angle forward
    // preserves the pose when a player pauses or changes the wind setting.
    private partial class CanalRotors : MultiMeshInstance3D
    {
        internal readonly Vector3[] Axes=new Vector3[CanalSites.Length];
        private int _count;
        private float _rotation,_yaw=MathF.Atan2(-DefaultCloudWind.X,-DefaultCloudWind.Y);

        internal void ShowRotors(int count)
        {
            Multimesh??=new MultiMesh {
                TransformFormat=MultiMesh.TransformFormatEnum.Transform3D,
                Mesh=Blades(), InstanceCount=Axes.Length
            };
            Multimesh.VisibleInstanceCount=_count=count;
            Visible=count>0;
            SetProcess(count>0);
            Pose();
        }

        public override void _Process(double delta)
        {
            if(!IsVisibleInTree() || WindStrength==0) return;
            float dt=(float)delta;
            _rotation=(_rotation+dt*.82f*WindStrength)%MathF.Tau;
            _yaw=Mathf.RotateToward(_yaw,MathF.Atan2(-CloudWind.X,-CloudWind.Y),dt*.31f);
            Pose();
        }

        private void Pose()
        {
            var yaw=new Basis(Vector3.Up,_yaw);
            for(int i=0;i<_count;i++)
            {
                var axis=yaw*new Basis(Vector3.Back,_rotation+i*.86f);
                Multimesh.SetInstanceTransform(i,new Transform3D(axis,Axes[i]));
            }
        }

        private static ImmediateMesh Blades()
        {
            var mesh=new ImmediateMesh();
            mesh.SurfaceBegin(Mesh.PrimitiveType.Triangles,new StandardMaterial3D {
                ShadingMode=BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo=true,
                CullMode=BaseMaterial3D.CullModeEnum.Disabled
            });
            void Panel(Vector3 a,Vector3 b,Vector3 c,Vector3 d,uint colour)
            {
                mesh.SurfaceSetColor(new Color((colour<<8)|255));
                mesh.SurfaceAddVertex(a); mesh.SurfaceAddVertex(b); mesh.SurfaceAddVertex(c);
                mesh.SurfaceAddVertex(a); mesh.SurfaceAddVertex(c); mesh.SurfaceAddVertex(d);
            }
            for(int i=0;i<8;i++)
            {
                var a=new Vector3(MathF.Cos(MathF.Tau*i/8),MathF.Sin(MathF.Tau*i/8),0)*1.8f;
                var b=a.Rotated(Vector3.Back,MathF.Tau/8);
                Panel(a,b,b+Vector3.Back*5,a+Vector3.Back*5,0xc0caca);
                Panel(a+Vector3.Back*5,b+Vector3.Back*5,Vector3.Back*7,Vector3.Back*7,0xf9fafa);
            }
            for(int i=0;i<3;i++)
            {
                var blade=new Basis(Vector3.Back,MathF.Tau*i/3);
                Vector3 Edge(float x,float y,float z)=>blade*new Vector3(x,y,z);
                Panel(Edge(-.8f,.3f,4),Edge(.8f,.3f,5),Edge(1.3f,8,5.1f),Edge(-2.2f,8,4.4f),0xdae2e4);
                Panel(Edge(-2.2f,8,4.4f),Edge(1.3f,8,5.1f),Edge(.36f,40,5.5f),Edge(-.44f,40,5.4f),0xf5f6ef);
            }
            mesh.SurfaceEnd();
            return mesh;
        }
    }
}
