using Godot;
using System;
using System.Threading.Tasks;

namespace TrackLab;

public partial class Studio
{
    // Gallery only. Measure the actual framebuffer, including the depth lookup,
    // at a point that is asymmetric about both axes to expose flipped UVs.
    async Task VerifyLensOcclusion()
    {
        var eye=new Vector3(0,1000,0);
        var source=eye+new Vector3(3,1.8f,-10);
        var towardsCamera=(eye-source).Normalized();
        var matte=new StandardMaterial3D
        {
            AlbedoColor=Colors.Black,
            ShadingMode=BaseMaterial3D.ShadingModeEnum.Unshaded,
            CullMode=BaseMaterial3D.CullModeEnum.Disabled
        };
        MeshInstance3D PanelAt(Vector3 position,Vector2 size)
        {
            var panel=new MeshInstance3D
            {
                Mesh=new QuadMesh { Size=size, Material=matte },
                Position=position,
                CastShadow=GeometryInstance3D.ShadowCastingSetting.Off
            };
            AddChild(panel);
            return panel;
        }

        var background=PanelAt(eye+Vector3.Forward*16,new Vector2(80,40));
        var blocker=PanelAt(eye.Lerp(source,.5f),new Vector2(1,1));
        var previous=showingLineup;
        showingLineup=true;
        try
        {
            camera.SetPerspective(50,.1f,100);
            camera.LookAtFromPosition(eye,eye+Vector3.Forward);
            QueueRedraw();

            async Task<float> Measure(bool blocked,bool facing)
            {
                blocker.Visible=blocked;
                BeginLensFrame();
                SubmitLight(source,facing?towardsCamera:-towardsCamera,Colors.White,1.5f,.14f);
                EndLensFrame();
                await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                RenderingServer.ForceDraw(false);

                var viewport=GetViewport();
                using var image=viewport.GetTexture().GetImage();
                var rect=viewport.GetVisibleRect();
                var uv=(camera.UnprojectPosition(source)-rect.Position)/rect.Size;
                int x=(int)MathF.Floor(uv.X*image.GetWidth()), y=(int)MathF.Floor(uv.Y*image.GetHeight());
                if(x<2 || y<2 || x+2>=image.GetWidth() || y+2>=image.GetHeight())
                    throw new InvalidOperationException("Lens probe outside the framebuffer");
                float sum=0;
                for(int j=y-2;j<=y+2;j++)
                    for(int i=x-2;i<=x+2;i++)
                    {
                        Color pixel=image.GetPixel(i,j);
                        sum+=(pixel.R+pixel.G+pixel.B)/3;
                    }
                return sum/25;
            }

            float visible=await Measure(false,true);
            float hidden=await Measure(true,true);
            float away=await Measure(false,false);
            float restored=await Measure(false,true);
            GD.Print(FormattableString.Invariant($"Lens probe · visible {visible:F3} · blocked {hidden:F3} · facing away {away:F3} · restored {restored:F3}"));
            float lit=Math.Min(visible,restored);
            if(!(lit>.1f && hidden<lit*.15f && away<lit*.15f))
                throw new InvalidOperationException("Lens probe failed visibility, depth occlusion or facing");
        }
        finally
        {
            background.Hide(); background.QueueFree();
            blocker.Hide(); blocker.QueueFree();
            BeginLensFrame();
            EndLensFrame();
            showingLineup=previous;
            UpdateCamera();
            QueueRedraw();
        }
    }
}
