using System;
using Godot;

namespace TrackLab;

public partial class RaceCar
{
    readonly MeshInstance3D[] _discs = new MeshInstance3D[4];
    readonly ShaderMaterial[] _rotorPaint = [new(),new()];
    readonly float[] _heat = new float[2], _glow = new float[2];
    static readonly StringName HeatParameter = "heat";

    // FL, FR, RL, RR. A missing wheel carries no luminous disc.
    public float DiscGlow(int index) => (uint)index<_wheelStates.Count && !_wheelStates[index].Detached
        ? _glow[index/2] : 0;

    void ResetBrakes()
    {
        Array.Clear(_heat);
        Array.Clear(_glow);
        foreach(var material in _rotorPaint) material.SetShaderParameter(HeatParameter,0f);
        foreach(var disc in _discs) disc?.Show();
    }

    /// <summary>Integrate brake work and airflow cooling in simulation seconds and m/s.</summary>
    public void BrakeHeat(float dt,float brake,float speed)
    {
        if(dt<=0 || _wheelStates.Count!=4) return;
        speed=Math.Clamp(speed,0,100);
        // A light application can warm a disc, but even a long one should
        // stay below visible red heat. Low-speed stops also dissipate less work.
        // The chassis have different braking forces per unit of pedal.
        // Match their hardest AI stops, including the truck's lower top speed.
        float full=_model switch {CarClass.Formula=>.555f, CarClass.GT=>.63f,
            CarClass.ClioCup=>.616f, CarClass.M2CS=>.61f, _=>.605f};
        float fast=_model switch {CarClass.Truck=>37,CarClass.ClioCup=>43,_=>53};
        float work=Mathf.SmoothStep(.35f,full,brake)*Mathf.SmoothStep(12,fast,speed);
        if(work==0 && _heat[0]==0 && _heat[1]==0) return;
        // Rise toward the sustained load in about one second. On release the
        // disc holds heat longer, with airflow speeding up the fade. Following
        // the thermal state keeps trail braking and reapplication continuous.
        for(int axle=0;axle<2;axle++)
        {
            float target=work*(axle==0?1:.78f);
            float rate=target>_heat[axle]?2.3f:.65f+.009f*speed;
            _heat[axle]+=(target-_heat[axle])*(1-MathF.Exp(-rate*dt));
            if(work==0 && _heat[axle]<.001f) _heat[axle]=0;
            float glow=Mathf.SmoothStep(.135f,.905f,_heat[axle]);
            if(glow==_glow[axle]) continue;
            _glow[axle]=glow;
            _rotorPaint[axle].SetShaderParameter(HeatParameter,glow);
        }
    }

    static ArrayMesh RotorMesh(float radius)
    {
        var m=new Coachwork();
        Vector3 Edge(int i,float r)
        {
            float a=i*MathF.Tau/40;
            return new Vector3(0,r*radius*MathF.Sin(a),r*radius*MathF.Cos(a));
        }
        for(int i=0;i<40;i++)
            m.Quad(Edge(i,.245f),Edge(i,.596f),Edge(i+1,.596f),Edge(i+1,.245f),Carbon);
        return m.Mesh();
    }

    void FitDisc(MeshInstance3D wheel,ArrayMesh rotor,int index,int side,float width)
    {
        var material=_rotorPaint[index/2];
        if(index%2==0)
        {
            material.Shader ??= SharedShader("_tracklab_rotor","""
                shader_type spatial;
                render_mode unshaded, cull_disabled;
                uniform float heat = 0.;
                uniform float radius;
                varying vec2 face;
                void vertex() {
                    face = VERTEX.yz / radius;
                }
                void fragment() {
                    float r = length(face);
                    float closeup = 1.-smoothstep(.006,.034,fwidth(r));
                    float swept = smoothstep(.245,.36,r)*(1.-smoothstep(.55,.61,r));
                    float score = .5+.5*cos(r*184.);
                    float vent = fract(atan(face.y,face.x)*3.81972+.5);
                    float holes = 1.-smoothstep(.012,.024,length(vec2((vent-.5)*.136,r-.531)));
                    float mask = 1.-closeup*(holes*.88+score*.085);
                    vec3 iron = vec3(.14,.15,.17)+vec3(.09*swept);
                    // A narrow hot band on the swept face. Keep the hub,
                    // outer lip, cooling holes and machining visible in daylight.
                    float band = smoothstep(.305,.445,r)*(1.-smoothstep(.48,.575,r));
                    float h = heat * (.18*swept+.82*band);
                    vec3 red = vec3(.52+.20*heat,.115+.052*heat*heat,.078);
                    vec3 rgb = mask * mix(iron,red,h*(.45+.49*heat));
                    ALBEDO = OUTPUT_IS_SRGB ? rgb : pow(rgb,vec3(2.2));
                }
                """);
            material.SetShaderParameter("radius",_radius);
        }
        // The rim backing is recessed by 40–50 mm and the spoke centres
        // by 12 mm. Mount on the spinning wheel, inside that gap.
        _discs[index]=new MeshInstance3D {
            Name="BrakeDisc", Position=new Vector3(side*(width*.5f-.03f),0,0),
            Mesh=rotor, MaterialOverride=material,
            CastShadow=GeometryInstance3D.ShadowCastingSetting.Off
        };
        wheel.AddChild(_discs[index]);
    }
}
