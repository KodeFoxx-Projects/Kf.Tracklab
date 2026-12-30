using Godot;
using System;
using V=System.Numerics.Vector2;

namespace TrackLab;

public partial class RaceCar
{
    // At separation the rubber still surrounds the barrel. Enable contact
    // only once it has cleared, so a later rebound cannot re-seat the rim.
    void SeparateRim(int index,WheelState rim,LoosePiece rubber)
    {
        var wheel=_wheels[index];
        var delta=wheel.Position-rubber.Mesh.Position;
        float distance=delta.Length(),gap=_radius*1.713f;
        if(distance>=gap) { rim.CasingClear=true; return; }
        if(!rim.CasingClear || distance<.0001f) return;
        var normal=delta/distance;
        float approach=(rim.Velocity-rubber.Velocity).Dot(normal);
        if(approach<0)
        {
            var impulse=normal*(-1.32f*approach);
            rim.Velocity+=impulse*.4f;
            rubber.Velocity-=impulse*.6f;
            rim.Resting=rubber.Resting=false;
        }
        // Correct horizontal overlap only. The bank or kerb still sets the
        // vertical floor of each part independently.
        var flat=new Vector3(normal.X,0,normal.Z);
        if(flat.LengthSquared()<.01f) return;
        var correction=flat.Normalized()*(MathF.Sqrt(gap*gap-delta.Y*delta.Y)-flat.Length()*distance);
        wheel.Position+=correction*.4f;
        rubber.Mesh.Position-=correction*.6f;
    }

    // Loose parts are visual. A swept contact redirects the part only, never
    // the car, the crew, the racing line or the recorded incident.
    internal static bool StopLoosePart(Vector3 from,ref Vector3 point,ref Vector3 velocity,
        float radius,Vector3 centre,float width,float height)
    {
        if(Math.Min(from.Y,point.Y)>centre.Y+height+radius || Math.Max(from.Y,point.Y)<centre.Y-radius)
            return false;
        var offset=new V(from.X-centre.X,from.Z-centre.Z);
        var travel=new V(point.X-from.X,point.Z-from.Z);
        float approach=V.Dot(offset,travel),length2=travel.LengthSquared(),gap=radius+width;
        if(approach>=0 || length2<1e-10f) return false;
        float clearance=offset.LengthSquared()-gap*gap;
        float discriminant=approach*approach-length2*clearance;
        if(discriminant<0) return false;
        float time=Math.Max(0,(-approach-MathF.Sqrt(discriminant))/length2);
        if(time>1) return false;
        var normal=V.Normalize(offset+travel*time);
        point.X=centre.X+normal.X*(gap+.002f);
        point.Z=centre.Z+normal.Y*(gap+.002f);
        var outward=new Vector3(normal.X,0,normal.Y);
        velocity-=outward*(1.21f*Math.Min(0,velocity.Dot(outward)));
        return true;
    }

    void ClearOccupants(Vector3 from,ref Vector3 point,ref Vector3 velocity,float radius,Transform3D car)
    {
        // The only physical racing vehicle in a time trial is the owner's.
        // A ghost and the slow-motion double must never deflect live debris.
        float width=Math.Abs(_wheelStates[0].Seat.X);
        float height=_model switch {CarClass.Formula=>.81f,CarClass.Truck=>2.45f,
            CarClass.MonsterTruck=>3.36f,CarClass.StadiumTruck=>2.12f,_=>1.35f};
        float front=_wheelStates[0].Seat.Z,rear=_wheelStates[2].Seat.Z;
        for(int i=0;i<5;i++)
        {
            var centre=car.Origin+car.Basis.Z*Mathf.Lerp(front,rear,i*.25f);
            StopLoosePart(from,ref point,ref velocity,radius,centre,width*.91f,height);
        }
        DeflectCrew(from,ref point,ref velocity,radius);
    }

    // Only the most recent metal contact at each corner needs to be stored
    // in the fixed-size replay ring. All streaks use the same clock and mesh.
    internal readonly record struct RimStrike(Vector3 Origin,Vector3 Velocity,float Age);
    MultiMeshInstance3D? _sparks;
    const int SparksPerCorner=7;
    const float SparkLifetime=.17f;
    internal int SparkCount=>_sparks?.Multimesh.VisibleInstanceCount??0;

    static void Strike(WheelState state,Vector3 origin,Vector3 velocity)
    {
        if(state.Spark.Velocity!=Vector3.Zero && state.Spark.Age<.095f) return;
        var slide=new Vector3(velocity.X,0,velocity.Z);
        if(slide.LengthSquared()<16) return;
        state.Spark=new(origin,slide.LimitLength(32)*.32f,0);
    }

    void DrawRimSparks()
    {
        int count=0;
        for(int i=0;i<_wheelStates.Count;i++)
        {
            var spark=_wheelStates[i].Spark;
            if(spark.Velocity==Vector3.Zero || spark.Age>=SparkLifetime) continue;
            if(_sparks==null)
            {
                var glow=new StandardMaterial3D {
                    ShadingMode=BaseMaterial3D.ShadingModeEnum.Unshaded,
                    AlbedoColor=new(1,.67f,.18f),EmissionEnabled=true,Emission=new(1,.29f,.04f)
                };
                _sparks=new MultiMeshInstance3D {
                    Name="RimSparks",TopLevel=true,CastShadow=GeometryInstance3D.ShadowCastingSetting.Off,
                    Multimesh=new MultiMesh {
                        TransformFormat=MultiMesh.TransformFormatEnum.Transform3D,
                        InstanceCount=4*SparksPerCorner,VisibleInstanceCount=0,
                        Mesh=new BoxMesh { Material=glow }
                    }
                };
                AddChild(_sparks);
                _sparks.GlobalTransform=Transform3D.Identity;
            }
            for(int j=0;j<SparksPerCorner;j++)
            {
                float t=spark.Age+.006f;
                float fade=1-t/(SparkLifetime-.01f*(j%4));
                if(fade<=0) continue;
                var v=spark.Velocity.Rotated(Vector3.Up,(j-3)*.125f)*(.45f+.09f*j);
                v.Y=.72f+.24f*((j*5+i)%7);
                var p=spark.Origin+t*v-Vector3.Up*(4.905f*t*t);
                if(p.Y<spark.Origin.Y) continue;
                v.Y-=9.81f*t;
                var basis=Basis.LookingAt(v,Vector3.Up).ScaledLocal(new(.009f*fade,.009f*fade,.025f*v.Length()*fade));
                _sparks.Multimesh.SetInstanceTransform(count++,new(basis,p));
            }
        }
        if(_sparks!=null)
        {
            _sparks.Multimesh.VisibleInstanceCount=count;
            _sparks.Visible=count>0;
        }
    }
}
