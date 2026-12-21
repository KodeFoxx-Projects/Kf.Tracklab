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
        ZolderBridge(layout,straight-f*177,layout.PitSide,"ZOLDER",0x182d3e,low);
        ZolderBridge(layout,new(-391,0),0,"TERLAEMEN",0x994034,low);
        ZolderBridge(layout,new(377,0),0,"LIMBURG",0x175963,low);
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
    private void ZolderBridge(Layout layout,V target,int pitSide,string text,uint paint,bool low)
    {
        Sample road=default;
        float nearest=12*12;
        foreach (var s in layout.Road)
        {
            float d=V.DistanceSquared(s.Position,target);
            if (d>=nearest) continue;
            nearest=d;
            road=s;
        }
        if(nearest==12*12 || Math.Abs(road.Grade)>.07f) return;
        V p=road.Position,f=road.Tangent,r=Right(f);
        float a=pitSide<0?-50:-24,b=pitSide>0?50:24;
        V mid=p+r*((a+b)/2);
        if(!ClearOfProps(mid,f,8,b-a+8) || !_clearance.Fits(p+r*a,f,7,7) ||
            !_clearance.Fits(p+r*b,f,7,7)) return;
        _batch.Align(new Sample { Height=road.Height });
        Box(mid,r,b-a+3,4,6.7f,7.2f,0x474e51);
        Box(mid,r,b-a+3,3.7f,7.2f,9.45f,paint);
        Box(mid,r,b-a+3,3.9f,9.45f,9.68f,0xe2e1d7);
        Box(mid,r,b-a+3,4,6.46f,6.7f,0xe6a13d);
        for(int side=-1;side<=1;side+=2)
        {
            V post=p+r*(side<0?a:b);
            _zolderSites.Add((post,16));
            float h=_terrain.Ground(post,out _)-road.Height;
            Box(post,f,4.1f,2.8f,Math.Min(h-1,4),6.6f,0x949493);
            Box(post,f,4.3f,3.3f,5.7f,6.6f,0x616668);
            Box(post,f,4.1f,2.8f,9.68f,10.8f,paint);
            Stencil(p-f*(1.9f*side),f*side,7.39f,1.84f,text,0xfffcf4);
            if(low) continue;
            for(int k=-3;k<=3;k++)
            {
                var edge=mid-f*(1.8f*side)+r*(k*(b-a)/7);
                Box(edge,r,(b-a)/7-.22f,.13f,9.67f,10.65f,0x456071);
            }
            Box(mid-f*(1.8f*side),r,b-a,.16f,10.64f,10.79f,0x73787b);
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
