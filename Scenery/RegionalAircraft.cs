using System;
using System.Collections.Generic;
using Godot;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class CircuitWorld
{
    private MultiMesh? _regionals;
    private readonly List<Transform3D> _regionalSpots = new(8);

    private void RegionalStand(V p,V f)
    {
        var basis=new Basis(At(Right(f),0),Vector3.Up,At(-f,0));
        _regionalSpots.Add(new Transform3D(basis,_batch.Aligned(p,-.39f)));
        _batch.Flat(p+new V(1,1),f,30,4,-.23f,0x646e6d,-1);
    }

    private void ParkRegionals()
    {
        if (_regionalSpots.Count==0)
        {
            if (_regionals is { InstanceCount: >0 })
            {
                _regionals.VisibleInstanceCount=-1;
                _regionals.InstanceCount=0;
            }
            return;
        }
        if (_regionals==null)
        {
            _regionals=new MultiMesh {
                TransformFormat=MultiMesh.TransformFormatEnum.Transform3D, Mesh=BuildCommuter()
            };
            AddChild(new MultiMeshInstance3D {
                Name="Commuter", Multimesh=_regionals,
                // Baked facet shading keeps the thin wings free of shadow
                // banding while the aircraft still casts onto the apron.
                MaterialOverride=new StandardMaterial3D {
                    VertexColorUseAsAlbedo=true, VertexColorIsSrgb=true,
                    AlbedoColor=new Color(.86f,.88f,.91f),
                    ShadingMode=BaseMaterial3D.ShadingModeEnum.Unshaded,
                    CullMode=BaseMaterial3D.CullModeEnum.Disabled
                }
            });
        }
        if (_regionals.InstanceCount<_regionalSpots.Count)
            _regionals.InstanceCount=_regionalSpots.Count;
        _regionals.VisibleInstanceCount=_regionalSpots.Count;
        for (int i=0;i<_regionalSpots.Count;i++)
            _regionals.SetInstanceTransform(i,_regionalSpots[i]);
    }

    // Original 35 m high-wing commuter with a T-tail. Model coordinates are
    // metres, nose along -Z. Parked props stay fixed on their individual hubs.
    private static ArrayMesh BuildCommuter()
    {
        const uint ink=0x172b3b, blue=0x05769b, ivory=0xf5ebd6, orange=0xf87431;
        var body=new Batch();
        body.Reserve(450);
        void Tube(Vector3 from,Vector3 to,float start,float end,uint colour,int count=10,bool windscreen=false)
        {
            var axis=(to-from).Normalized();
            var x=axis.Cross(Math.Abs(axis.Y)>.9f ? Vector3.Back : Vector3.Up).Normalized();
            var y=axis.Cross(x);
            Vector3 Dir(float a) => MathF.Cos(a)*x+MathF.Sin(a)*y;
            for (int i=0;i<count;++i)
            {
                var a=Dir(MathF.Tau*i/count);
                var b=Dir(MathF.Tau*(i+1)/count);
                float shade=.83f+.085f*(a.Y+b.Y);
                uint paint=windscreen && a.Y+b.Y>.45f ? ink : colour;
                body.Quad(from+a*start,from+b*start,to+b*end,to+a*end,paint,shade:shade);
            }
        }
        void Hull(float z,float end,float left,float right,uint colour)
            => Tube(new(0,3.38f,z),new(0,3.38f,end),left,right,colour,16);
        Hull(-17,-16.63f,0,.59f,ivory);
        Hull(-16.63f,-15.4f,.59f,1.08f,ivory);
        Tube(new(0,3.38f,-15.4f),new(0,3.38f,-13.6f),1.08f,1.67f,ivory,16,true);
        Hull(-13.6f,9.2f,1.67f,1.67f,ivory);
        Hull(9.2f,12,1.67f,1.23f,orange);
        Hull(12,17,1.23f,0,blue);
        void Wheels(float x,float z)
        {
            Tube(new(x,.5f,z),new(x,2.4f,z),.14f,.14f,Alloy,6);
            Tube(new(x-.49f,.5f,z),new(x+.49f,.5f,z),.51f,.51f,0x202428);
            for (int side=-1;side<=1;side+=2)
            {
                Tube(new(x+side*.49f,.5f,z),new(x+side*.5f,.5f,z),.51f,0,0x202428);
                Tube(new(x+side*.51f,.5f,z),new(x+side*.52f,.5f,z),.25f,0,Alloy);
            }
        }
        Wheels(0,-12.1f);
        for (int side=-1;side<=1;side+=2)
        {
            float s=side;
            Wheels(s*1.36f,2.9f);
            Vector3 HullSide(float y,float z,float x=1.69f) => new(s*x,y,z);
            body.Quad(HullSide(2.85f,-13.5f), HullSide(3.21f,-13.5f),
                HullSide(3.21f,9.3f),HullSide(2.85f,9.3f),blue);
            body.Quad(HullSide(3.73f,-13.55f),HullSide(4.36f,-13.55f),
                HullSide(4.36f,-12.47f),HullSide(3.73f,-12.67f),ink);
            for (int i=0;i<24;i++)
            {
                float z=-11.2f+i*.79f;
                body.Quad(HullSide(3.44f,z),HullSide(3.98f,z),HullSide(3.98f,z+.35f),
                    HullSide(3.44f,z+.35f),ink);
            }
            // Tapered wing and orange tips, plus the high tailplane.
            void Wing(float y,float z,float width,float depth,uint colour)
            {
                Vector3 root=new(0,y,z),tip=new(s*width,y+.3f,z+1.6f);
                var chord=Vector3.Back*depth;
                var thick=Vector3.Up*.37f;
                body.Quad(root,tip,tip+chord*.43f,root+chord,Alloy,shade:.71f);
                body.Quad(root+thick,tip+thick,tip+chord*.43f+thick,root+chord+thick,colour);
                body.Quad(root,tip,tip+thick,root+thick,0x798c97);
                body.Quad(root+chord,tip+chord*.43f,tip+chord*.43f+thick,root+chord+thick,0x86939b);
                body.Quad(tip,tip+chord*.43f,tip+chord*.43f+thick*3,tip+thick*4,orange);
            }
            Wing(4.68f,-3.85f,17.4f,6.35f,ivory);
            Wing(10.2f,13.4f,6.1f,2.96f,blue);
            body.Quad(new(s*.28f,4.35f,8.4f),new(s*.19f,10.45f,14.4f),
                new(s*.19f,10.45f,16.3f),new(s*.28f,3.5f,15.7f),blue);
            body.Quad(new(s*.3f,7.85f,11.8f),new(s*.3f,8.64f,12.6f),
                new(s*.3f,8.64f,16.1f),new(s*.3f,7.85f,16.08f),orange);
            // Gearbox cowlings, feathered propellers and painted tips.
            Vector3 hub=new(s*5.15f,3.98f,-6.1f);
            var zAxis=Vector3.Back;
            Tube(hub,hub+zAxis*.55f,.52f,1,orange);
            Tube(hub+zAxis*.55f,hub+zAxis*6.5f,1,.82f,blue);
            Tube(hub+zAxis*6.5f,hub+zAxis*9,.82f,0,Alloy);
            Tube(hub-zAxis*.85f,hub,0,.53f,Alloy);
            for (int i=0;i<6;++i)
            {
                float a=(i+.17f*side)*MathF.Tau/6;
                Vector3 axis=new(MathF.Cos(a),MathF.Sin(a),0),edge=axis.Cross(zAxis);
                Vector3 Blade(float radius,float offset) => hub+axis*radius+edge*offset;
                body.Quad(Blade(.2f,-.08f),Blade(.2f,.08f),Blade(2.46f,.37f),Blade(2.46f,.08f),ink);
                body.Quad(Blade(2.46f,.08f),Blade(2.46f,.37f),Blade(2.72f,.41f),Blade(2.72f,.12f),TaxiYellow);
            }
        }
        return body.Flush()!;
    }
}
