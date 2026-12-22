using Godot;
using System;
using V=System.Numerics.Vector2;

namespace TrackLab;

public partial class CircuitWorld
{
    // Reserve two surface tags for the solid barrier and folded steel.
    // The fence, terrain, cars and unrelated scenery keep their own UVs.
    const float WallPaint=-16, WallRail=-22;

    // Store just the latest scuff. Compression from the solver is the
    // available travel during impact. Only a small crease remains afterwards.
    internal void ShowBarrierHit(BarrierImpact hit=default)
    {
        if(hit.Material==BarrierMaterial.Open || hit.ClosingSpeed<=0)
        {
            _finish.SetShaderParameter("wall_strike",Vector4.Zero);
            return;
        }
        float slide=V.Dot(hit.Incoming,SurfaceMap.Right(hit.Normal));
        float strength=Math.Clamp(.24f+hit.ClosingSpeed*.022f,.24f,1);
        float trail=Math.Clamp(slide*.06f,-3.6f,3.6f);
        _finish.SetShaderParameter("wall_point",new Vector4(hit.Point.X,hit.Point.Y,
            HeightAt(hit.Point)+.48f,Math.Min(.18f,.24f*hit.Compression)));
        _finish.SetShaderParameter("wall_strike",new Vector4(hit.Normal.X,hit.Normal.Y,trail,strength));
    }

    const string BarrierShader="""
        uniform vec4 wall_point;
        uniform vec4 wall_strike;

        vec2 wall_crease(vec2 pos) {
            vec2 d=pos-wall_point.xy;
            float dent=wall_point.w*(1.-smoothstep(.2,3.2,length(d)));
            return -wall_strike.xy*dent;
        }

        vec3 wall_scuff(vec3 paint,vec2 pos,float y) {
            vec2 d=pos-wall_point.xy;
            float lateral=dot(d,wall_strike.xy);
            float along=dot(d,vec2(-wall_strike.y,wall_strike.x));
            float trail=wall_strike.z;
            float strength=wall_strike.w;
            float edge=abs(along-.5*trail)-.5*abs(trail);
            float stripe=y-wall_point.z-.018*along;
            float flecks=noise(vec2(along*4.,stripe*38.));
            float rubber=1.-smoothstep(.035,.09+strength*.185,abs(stripe+.036*flecks));
            rubber*=1.-smoothstep(.08,.27+strength*.47,edge+.17*flecks);
            rubber*=1.-smoothstep(.16,.42,abs(lateral));
            return mix(paint,vec3(.065,.057,.052),rubber*strength*(.76+.41*flecks));
        }
        """;
}
