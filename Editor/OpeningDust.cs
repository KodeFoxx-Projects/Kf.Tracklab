using Godot;
using System;

namespace TrackLab;

public partial class Studio
{
    // Sample both rear contact patches at a fixed rate. Once kicked up,
    // dust stays in world space even as the car rotates away from the wall.
    const int DustRate=54, DustTicks=36;
    readonly Transform3D[] dustPoses=new Transform3D[DustTicks];
    readonly float[] dustBuffer=new float[DustTicks*2*2*16];
    MultiMeshInstance3D? filmDust;
    Transform3D lastDustPose;
    int lastDustTick=-1, firstDustTick;

    void ClearFilmDust()
    {
        lastDustTick=-1;
        if(filmDust==null) return;
        filmDust.Hide();
        filmDust.Multimesh.VisibleInstanceCount=0;
    }

    MultiMeshInstance3D PrepareFilmDust()
    {
        var node=new MultiMeshInstance3D
        {
            Name="FilmDust", CastShadow=GeometryInstance3D.ShadowCastingSetting.Off,
            Multimesh=new MultiMesh
            {
                TransformFormat=MultiMesh.TransformFormatEnum.Transform3D,
                UseCustomData=true, Mesh=new QuadMesh(), InstanceCount=dustBuffer.Length/16,
                VisibleInstanceCount=0, CustomAabb=new Aabb(Vector3.One*-10000,Vector3.One*20000)
            },
            MaterialOverride=new ShaderMaterial { Shader=new Shader { Code="""
                shader_type spatial;
                render_mode unshaded, cull_disabled, depth_draw_never, skip_vertex_transform;
                varying vec4 tint;
                void vertex() {
                    vec2 size=vec2(length(MODEL_MATRIX[0].xyz),length(MODEL_MATRIX[1].xyz));
                    VERTEX=MODELVIEW_MATRIX[3].xyz+vec3(VERTEX.xy*size,0.);
                    tint=INSTANCE_CUSTOM;
                }
                void fragment() {
                    vec2 p=UV*2.-1.;
                    float edge=dot(p,p);
                    float cloud=max(0.,1.-edge);
                    ALBEDO=tint.rgb;
                    ALPHA=tint.a*(tint.a>.5 ? 1.-smoothstep(.55,1.,edge) : cloud*cloud);
                }
                """ } }
        };
        AddChild(node);
        return node;
    }

    void FilmDust(RaceCar car,float age,float dt)
    {
        filmDust??=PrepareFilmDust();
        float Slow(float t)=>t<=FilmHit ? t : FilmHit+(t-FilmHit)*.57f;
        float clock=Slow(age), previous=Slow(age-dt);
        var pose=car.GlobalTransform;
        int tick=(int)(clock*DustRate);
        if(lastDustTick<0 || tick<lastDustTick)
        {
            lastDustPose=pose;
            firstDustTick=tick;
            lastDustTick=tick-1;
        }
        for(int i=Math.Max(lastDustTick+1,tick-DustTicks+1);i<=tick;i++)
        {
            float blend=Math.Clamp((i/(float)DustRate-previous)/Math.Max(.0001f,clock-previous),0,1);
            dustPoses[i%DustTicks]=lastDustPose.InterpolateWith(pose,blend);
        }
        lastDustPose=pose;
        lastDustTick=tick;

        int n=0;
        void Puff(Vector3 p,float width,float height,Color tint,float alpha)
        {
            dustBuffer[n]=width; dustBuffer[n+3]=p.X;
            dustBuffer[n+5]=height; dustBuffer[n+7]=p.Y;
            dustBuffer[n+10]=1; dustBuffer[n+11]=p.Z;
            dustBuffer[n+12]=tint.R; dustBuffer[n+13]=tint.G;
            dustBuffer[n+14]=tint.B; dustBuffer[n+15]=alpha;
            n+=16;
        }
        for(int i=Math.Max(firstDustTick,tick-DustTicks+1);i<=tick;i++)
        {
            float born=i/(float)DustRate;
            if(born<.36f || born>FilmHit+.09f) continue;
            var launch=dustPoses[i%DustTicks];
            float t=Math.Max(0,clock-born);
            float gravel=Mathf.SmoothStep(.87f,1.08f,born);
            float fade=Mathf.SmoothStep(.36f,.69f,born)*(1-Mathf.SmoothStep(FilmHit,FilmHit+.09f,born))
                *(1-Mathf.SmoothStep(.055f,DustTicks/(float)DustRate,t));
            for(int side=-1;side<=1;side+=2)
            {
                float scatter=Mathf.PosMod(i*.618034f+side*.17f,1);
                var p=launch*new Vector3(side*(.8f+t*(.4f+scatter)),.11f+t*(1.6f+scatter),1.96f+t*3);
                float size=.64f+MathF.Sqrt(t)*(3.1f+scatter*1.6f);
                var tint=new Color(.73f,.76f,.79f).Lerp(new Color(.69f,.46f,.23f),gravel);
                Puff(p,size,size*.71f,tint,fade*(.22f+.18f*gravel));

                // Small stones fall back to the gravel before the dust clears.
                float lift=t*(1.6f+scatter*2.7f-4.9f*t);
                if(gravel>.5f && lift>0 && scatter>.22f)
                {
                    var rock=launch*new Vector3(side*(.69f+.23f*scatter+t*2*scatter),lift,1.8f+.38f*scatter+t*(5+scatter*4));
                    Puff(rock,.042f,.025f,new Color(.22f,.13f,.06f),.88f);
                }
            }
        }
        filmDust.Multimesh.Buffer=dustBuffer;
        filmDust.Multimesh.VisibleInstanceCount=n/16;
        filmDust.Visible=n>0;
    }
}
