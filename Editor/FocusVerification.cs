using Godot;
using System;
using System.Threading.Tasks;

namespace TrackLab;

public partial class Studio
{
    float minAperture, maxAperture, maxApertureStep, maxFocusStep;
    float lastAperture, lastFocus;

    // Sample the 600-frame TV smoke test at 30 Hz, including in headless mode.
    void SampleFocusMotion(int index)
    {
        if(!TryCinematicFocus(out float metres,out float band,out float aperture) ||
           !float.IsFinite(metres) || !float.IsFinite(band) || !float.IsFinite(aperture) ||
           metres<=camera.Near || metres>=camera.Far || band<=0 || aperture<=0)
            throw new InvalidOperationException($"Invalid TV focus at frame {index}");
        var lens=camera.GetCameraTransform();
        float carDepth=-lens.Basis.Z.Dot(model.GlobalPosition-lens.Origin);
        if(!(Math.Abs(carDepth-metres)<=band))
            throw new InvalidOperationException($"Car outside TV focus band at frame {index}");

        if(index==0)
        {
            minAperture=maxAperture=aperture;
            maxApertureStep=maxFocusStep=0;
        }
        else if(tvAge>0) // The director resets shot age to zero on every cut.
        {
            maxFocusStep=Math.Max(maxFocusStep,Math.Abs(metres-lastFocus));
            maxApertureStep=Math.Max(maxApertureStep,Math.Abs(aperture-lastAperture));
            // 6 m per frame allows for a rapid pass and tracking camera motion.
            if(maxFocusStep>6 || maxApertureStep>.25f)
                throw new InvalidOperationException($"TV focus jumped during {tvShot} at frame {index}");
        }
        lastFocus=metres;
        lastAperture=aperture;
        minAperture=Math.Min(minAperture,aperture);
        maxAperture=Math.Max(maxAperture,aperture);
        if(index!=599) return;
        GD.Print(FormattableString.Invariant($"TV focus · aperture {minAperture:F3}–{maxAperture:F3} · largest steps {maxApertureStep:F3} aperture, {maxFocusStep:F2} m"));
        if(maxAperture-minAperture<.05f || maxFocusStep<.1f)
            throw new InvalidOperationException("TV aperture or focus did not vary during the sweep");
    }

    // Two opaque targets at different view depths. A six-pixel period keeps
    // their detail identical at both distances, including on Retina displays.
    async Task VerifyFocus()
    {
        var eye=new Vector3(0,1000,0);
        var stripes=new ShaderMaterial { Shader=new Shader { Code="""
            shader_type spatial;
            render_mode unshaded, cull_disabled, fog_disabled;
            void fragment() {
                float band = step(0.5, fract((FRAGCOORD.x + FRAGCOORD.y * 0.31) / 6.0));
                ALBEDO = vec3(mix(0.08, 0.88, band));
            }
            """ } };
        MeshInstance3D Board(float side,float depth)
        {
            var panel=new MeshInstance3D
            {
                Mesh=new QuadMesh { Size=new Vector2(.36f,.42f)*depth, Material=stripes },
                Position=eye+new Vector3(side*.23f,0,-1)*depth,
                CastShadow=GeometryInstance3D.ShadowCastingSetting.Off
            };
            AddChild(panel);
            return panel;
        }
        var near=Board(-1,8);
        var far=Board(1,24);
        bool previous=showingLineup;
        showingLineup=true;
        try
        {
            camera.SetPerspective(50,.1f,100);
            camera.LookAtFromPosition(eye,eye+Vector3.Forward);
            QueueRedraw();

            async Task<(float Near,float Far)> Measure(float focus)
            {
                SetCinematicFocus(focus,1.5f,1);
                await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                RenderingServer.ForceDraw(false);
                var viewport=GetViewport();
                var rect=viewport.GetVisibleRect();
                using var image=viewport.GetTexture().GetImage();
                float Contrast(MeshInstance3D panel)
                {
                    var uv=(camera.UnprojectPosition(panel.GlobalPosition)-rect.Position)/rect.Size;
                    int x=(int)(uv.X*image.GetWidth()), y=(int)(uv.Y*image.GetHeight());
                    if(x<48 || x+48>image.GetWidth() || y<8 || y+8>image.GetHeight())
                        throw new InvalidOperationException("Focus probe outside the framebuffer");
                    // RMS contrast inside the panel, clear of its silhouette.
                    double sum=0,squares=0;
                    const int count=96*16;
                    for(int j=y-8;j<y+8;j++)
                        for(int i=x-48;i<x+48;i++)
                        {
                            float v=image.GetPixel(i,j).G;
                            sum+=v;
                            squares+=v*v;
                        }
                    double mean=sum/count;
                    return (float)Math.Sqrt(Math.Max(0,squares/count-mean*mean));
                }
                return (Contrast(near),Contrast(far));
            }

            var off=await Measure(0);
            var front=await Measure(8);
            var rear=await Measure(24);
            GD.Print(FormattableString.Invariant($"Focus probe · near/far contrast · off {off.Near:F3}/{off.Far:F3} · 8 m {front.Near:F3}/{front.Far:F3} · 24 m {rear.Near:F3}/{rear.Far:F3}"));
            if(!(off.Near>.15f && off.Far>.15f &&
                 front.Near>.9f*off.Near && rear.Far>.9f*off.Far &&
                 front.Far<.8f*off.Far && rear.Near<.8f*off.Near))
                throw new InvalidOperationException("Focus probe failed near/far depth separation");
        }
        finally
        {
            SetCinematicFocus(0,1.5f,1);
            near.Hide(); near.QueueFree();
            far.Hide(); far.QueueFree();
            showingLineup=previous;
            UpdateCamera();
            QueueRedraw();
        }
    }
}
