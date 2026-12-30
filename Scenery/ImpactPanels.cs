using Godot;
using System;

namespace TrackLab;

public partial class RaceCar
{
    // At most a second piece from each bumper/wing and two shell panels
    // per end. These use the existing bounded tumble and recovery system.
    private int _intactCount;
    private MeshInstance3D? _frontBay, _rearBay;
    public int Fragments => _parts.Count-_intactCount;

    private void RestoreShell()
    {
        while(_parts.Count>_intactCount)
        {
            var part=_parts[^1];
            _parts.RemoveAt(_parts.Count-1);
            RemoveChild(part.Mesh);
            part.Mesh.QueueFree();
        }
        _frontBay?.Hide();
        _rearBay?.Hide();
    }

    private void Shed(Coachwork fragment,int side,bool rear,float speed)
    {
        if(fragment.Empty || Fragments>=6) return;
        var shape=fragment.Mesh();
        var mesh=Install(this,"TornPanel"+Fragments,shape);
        mesh.Transform=_chassis.Transform;
        var piece=new Panel(mesh,shape,side,rear);
        _parts.Add(piece);
        Detach(piece,side,speed);
        // Splinters kick out faster than the remaining section.
        piece.Velocity*=1+.075f*Fragments;
        piece.Spin*=1+.21f*Fragments;
    }

    internal sealed partial class Coachwork
    {
        internal void ImpactVertex(Vector3 p,Vector3 n,Color c,Vector2 style)
        {
            _xyz.Add(p); _normal.Add(n); _color.Add(c); _style.Add(style);
        }
    }

    // Split even the largest single-piece wing blades at a raked cut. Keep
    // interpolated normals, UVs and paint selections on the two torn pieces.
    private void SplitAero(Panel panel,int hit,float speed)
    {
        if(panel.Extent.X<.36f) return;
        using var arrays=panel.Mesh.Mesh.SurfaceGetArrays(0);
        using var positions=arrays[(int)Mesh.ArrayType.Vertex];
        using var normals=arrays[(int)Mesh.ArrayType.Normal];
        using var colors=arrays[(int)Mesh.ArrayType.Color];
        using var styles=arrays[(int)Mesh.ArrayType.TexUV];
        var p=positions.AsVector3Array();
        var n=normals.AsVector3Array();
        var c=colors.AsColorArray();
        var uv=styles.AsVector2Array();
        int side=hit!=0?hit:panel.Rear?1:-1;
        float Distance(int i)
        {
            var q=p[i]-panel.Centre;
            return q.X*side+.26f*q.Y+.15f*q.Z-panel.Extent.X*.28f;
        }
        var tip=new Coachwork();
        var root=new Coachwork();
        for(int i=0;i<p.Length;i+=3)
        for(int j=0;j<3;j++)
        {
            int a=i+j,b=i+(j+1)%3,d=i+(j+2)%3;
            float da=Distance(a),db=Distance(b),dd=Distance(d);
            bool aTip=da>=0;
            var near=aTip ? tip : root;
            var far=aTip ? root : tip;
            void Emit(Coachwork m,int k) => m.ImpactVertex(p[k],n[k],c[k],uv[k]);
            void Cut(Coachwork m,int other,float distance)
            {
                float t=da/(da-distance);
                var colour=c[a].Lerp(c[other],t);
                colour.A*=.38f;
                m.ImpactVertex(p[a].Lerp(p[other],t),n[a].Lerp(n[other],t).Normalized(),colour,uv[a].Lerp(uv[other],t));
            }
            if(aTip==(db>=0) && aTip==(dd>=0))
            {
                Emit(near,a); Emit(near,b); Emit(near,d);
                break;
            }
            if(aTip==(db>=0) || aTip==(dd>=0)) continue;
            Emit(near,a); Cut(near,b,db); Cut(near,d,dd);
            Cut(far,b,db); Emit(far,b); Emit(far,d);
            Cut(far,b,db); Emit(far,d); Cut(far,d,dd);
            break;
        }
        if(root.Empty || tip.Empty) return;
        panel.Shape(root.Mesh());
        Shed(tip,side,panel.Rear,speed);
    }

    // Each bay is one mesh, fitted only on demand. Leave the survival
    // cell and cockpit intact. Touring cars have a transverse/longitudinal
    // front engine, while mid-engined cars carry a nose crash structure.
    private MeshInstance3D FitBay(bool rear)
    {
        var m=new Coachwork();
        bool formula=_model==CarClass.Formula, truck=_model==CarClass.Truck;
        bool frontEngine=_model is CarClass.ClioCup or CarClass.M2CS or CarClass.Truck or CarClass.StadiumTruck ||
            _model==CarClass.GT && _variant==1;
        bool engine=rear!=frontEngine;
        float dir=rear?1:-1;
        float width=truck?.83f:formula?.34f:.65f;
        float end=_model switch
        {
            CarClass.ClioCup=>1.83f, CarClass.M2CS=>2.00f, CarClass.Truck=>2.48f,
            CarClass.MonsterTruck=>2.39f,CarClass.StadiumTruck=>1.97f,
            CarClass.FunCup=>rear?1.52f:1.66f,
            CarClass.Formula=>rear?1.99f:2.08f, _=>2.04f
        };
        float level=_model switch {CarClass.MonsterTruck=>1.34f, CarClass.StadiumTruck=>.65f,
            _=>truck?.57f:formula?.26f:.29f};
        Vector3 P(float x,float y,float inset)=>new(width*x,level+y,dir*(end-inset));
        m.Box(0,level-.045f,dir*(end-.61f),width*1.72f,.08f,1.22f,Ink);
        // Bulkhead and diagonal stays remain connected to the passenger cell.
        m.Box(0,level+.109f,dir*(end-1.08f),width*1.87f,.323f,.124f,Carbon);
        for(int s=-1;s<=1;s+=2)
        {
            m.Beam(P(s*.86f,0,1.21f),P(s*.77f,.04f,.04f),.074f,.09f,Carbon);
            m.Beam(P(s*.77f,.04f,.04f),P(s*.7f,.09f,-.08f),.063f,.071f,Alloy);
            m.Beam(P(s*.88f,.24f,1.1f),P(s*.77f,.045f,.24f),.028f,Alloy);
            m.Beam(P(s*.63f,.19f,1.1f),P(s*.61f,.22f,.3f),.021f,Black);
        }
        if(engine)
        {
            bool transverse=_model==CarClass.ClioCup;
            float block=transverse?.69f:.46f;
            m.Box(0,level+.13f,dir*(end-.54f),width*block*2,.29f,transverse?.36f:.64f,Carbon);
            m.Box(0,level+.285f,dir*(end-.54f),width*block*1.9f,.06f,transverse?.32f:.58f,0x596573);
            for(int j=0;j<4;j++)
            {
                float x=(j-1.5f)*.24f;
                m.Beam(P(x,.328f,.36f),P(x,.328f,.7f),.014f,Alloy,5);
            }
            for(int s=-1;s<=1;s+=2)
            {
                for(int j=0;j<3;j++)
                {
                    float d=.4f+j*.14f;
                    m.Beam(P(s*block,.205f,d),P(s*.82f,.163f,d-.02f),.036f,0xb3a38e);
                    m.Beam(P(s*.82f,.163f,d-.02f),P(s*.67f,0,d-.13f),.033f,0x756453);
                }
                m.Beam(P(s*.71f,.24f,.13f),P(s*.62f,.35f,.48f),.026f,s==1?0xb53f29:Ink);
            }
        }
        else
        {
            m.Beam(P(0,.084f,.89f),P(0,.054f,0),width*.71f,.156f,Carbon);
            for(int s=-1;s<=1;s+=2)
            {
                m.Beam(P(s*.8f,.14f,.59f),P(0,.04f,.22f),.023f,Alloy);
                m.Beam(P(s*.48f,.029f,.67f),P(s*.44f,.14f,.88f),.044f,0xc35329);
            }
        }
        if(!formula || rear)
        {
            // Angled radiator/intercooler and torn shroud.
            float h=truck?.58f:.28f;
            m.Beam(P(0,0,.03f),P(0,h,.14f),width*1.22f,.083f,Black);
            for(int j=0;j<8;j++)
            {
                float f=(j+.5f)/8;
                var kink=P(.21f,f*h-.03f,-.055f+.14f*f);
                m.Beam(P(-.58f,f*h,-.021f+.11f*f),kink,.009f,0x8b9b9f,4);
                m.Beam(kink,P(.55f,f*h-.013f,-.02f+.11f*f),.009f,0x737d80,4);
            }
        }
        return Install(_chassis,rear?"RearBay":"NoseBay",m);
    }
}
