using Godot;
using System;

namespace TrackLab;

public partial class Studio
{
    const int LensBeads=154;
    MultiMeshInstance2D? lensRain;
    ShaderMaterial lensPaint=null!;
    readonly StringName lensSizeParam=new("canvas_size"),lensGlassParam=new("glass");
    float lensClock,lensWater;

    void UpdateLensRain(float dt,float rush,bool perspective)
    {
        // Glass drains more quickly in the slipstream. Keep the last beads
        // around after a shower instead of cutting them with the streaks.
        if(rainLevel>=lensWater) lensWater=rainLevel;
        else if(dt>0)
        {
            lensWater=rainLevel+(lensWater-rainLevel)*MathF.Exp(-dt*(.85f+.35f*rush));
            if(lensWater<.007f) lensWater=rainLevel;
        }
        if(!filmLook && (!useLensDrops || quality==0) || !perspective || lensWater<=0)
        {
            lensRain?.Hide();
            return;
        }
        var lens=lensRain??CreateRainLens();
        lens.Show();
        bool director=angle==Chase.Director;
        lensClock+=dt*(.8f+.85f*rush);
        int count=!filmLook && quality==1?104:LensBeads;
        lens.Multimesh.VisibleInstanceCount=director?count*2/3:count;
        lensPaint.SetShaderParameter(lensSizeParam,Size);
        lensPaint.SetShaderParameter(lensGlassParam,new Vector4(lensClock,lensWater,rush,director?tvSequence%83+1:0));
    }

    MultiMeshInstance2D CreateRainLens()
    {
        ulong started=Time.GetTicksUsec();
        // A single instanced pass over just the beads. Draw behind the
        // parent so the HUD and menus never enter the refraction sample.
        var mesh=new MultiMesh {
            TransformFormat=MultiMesh.TransformFormatEnum.Transform2D,
            Mesh=new QuadMesh(),InstanceCount=LensBeads,
            CustomAabb=new Aabb(new(-1,-1,-1),new(10000,10000,2))
        };
        // MultiMesh packs 2D transforms into two padded rows of four.
        var transforms=new float[LensBeads*8];
        for(int i=0;i<transforms.Length;i+=8) transforms[i]=transforms[i+5]=1;
        mesh.Buffer=transforms;
        lensPaint=new ShaderMaterial {Shader=new Shader {Code=LensBeadShader}};
        lensRain=new MultiMeshInstance2D {
            Name="RainOnLens",Visible=false,Multimesh=mesh,Material=lensPaint,ShowBehindParent=true
        };
        AddChild(lensRain);
        playtest?.Write("frame-time",FormattableString.Invariant(
            $"rain lensSetupMs={(Time.GetTicksUsec()-started)*.001:F2}"));
        return lensRain;
    }

    const string LensBeadShader="""
        shader_type canvas_item;
        render_mode unshaded;
        uniform sampler2D scene : hint_screen_texture, filter_linear, repeat_disable;
        uniform vec2 canvas_size;
        uniform vec4 glass;
        varying vec2 local;
        varying vec4 bead;

        vec3 noise3(vec2 key) {
            vec3 p=fract(key.xyx*vec3(.1031,.1030,.0973));
            p+=dot(p,p.yzx+33.33);
            return fract((p.xxy+p.yzz)*p.zyx);
        }
        void vertex() {
            float id=float(INSTANCE_ID)+1.;
            vec3 seed=noise3(vec2(id,glass.w+17.));
            float life=glass.x*(.12+.22*seed.x)+seed.y;
            float age=fract(life);
            vec3 spot=noise3(vec2(id+glass.w*23.,floor(life)+9.));
            vec3 shape=noise3(vec2(id+31.,floor(life)+3.));
            // Fine mist creeps down the glass. Large beads gather water
            // and accelerate, leaving a short, wavering trail.
            float size=spot.z*spot.z;
            float fade=smoothstep(.52,1.,age);
            float growth=.80+.25*smoothstep(0.,.48,age)-.35*fade;
            float radius=(1.05+7.5*size)*(.72+.28*glass.y)*growth;
            float run=smoothstep(.47,.92,size)*smoothstep(.18,1.,age);
            float slant=(shape.x-.5)*.20+(spot.x-.5)*glass.z*.35;
            float drift=age*(12.+22.*shape.y+26.*size)+run*(26.+58.*shape.z);
            vec2 centre=(spot.xy*1.04-vec2(.02,.07))*canvas_size+vec2(slant,1.)*drift;
            vec2 edge=(centre/canvas_size-vec2(.5,.53))*vec2(1.,.88);
            float visible=smoothstep(.20,.43,length(edge))*
                smoothstep(seed.z*.92,seed.z*.92+.08,glass.y);
            visible*=smoothstep(.0,.12,age)*(1.-fade);
            float trail=run*(2.5+3.8*shape.z);
            local=vec2((UV.x-.5)*2.65,mix(-1.5-trail,1.5,UV.y));
            VERTEX=centre+vec2(local.x+local.y*slant,local.y)*radius;
            bead=vec4(radius,visible,trail,shape.x);
        }
        void fragment() {
            vec2 p=local;
            float tail=max(0.,-p.y);
            p.x+=.080*sin(3.2*p.y+bead.w*6.28)*min(1.,tail);
            p.y*=.9+.08*bead.w;
            float r=length(p);
            float feather=clamp(fwidth(r),.10,.42);
            float dome=1.-smoothstep(1.-feather,1.+feather*.25,r);
            float film=(1.-smoothstep(.04,.40,abs(p.x)))*smoothstep(.4,.9,tail)
                *(1.-smoothstep(bead.z*.3,bead.z+1.,tail));
            // The curved rim bends more of the view than the centre.
            vec2 slope=mix(vec2(p.x*3.,.08),p,dome);
            vec2 bend=slope*bead.x*(1.1+min(r,1.)*.95)/canvas_size;
            vec3 colour=texture(scene,SCREEN_UV-bend).rgb;
            float rim=smoothstep(.52,.98,r);
            float glint=1.-smoothstep(.02,.29,length((p+vec2(.34,.52))*vec2(.78,1.35)));
            float lower=rim*max(0.,p.y*.84+p.x*.15);
            colour*=1.-.31*rim;
            colour+=vec3(.84,.93,1.)*(glint*.56+lower*.38+.04);
            COLOR=vec4(colour,bead.y*max(dome*.80,film*.45));
        }
        """;
}
