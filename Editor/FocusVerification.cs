using Godot;
using System;
using System.Threading.Tasks;

namespace TrackLab;

public partial class Studio
{
    async Task VerifyWeather(Func<string,Task> capture)
    {
        StartRecording();
        SetProcess(false);
        muted=hudHidden=true;
        sound.Silence(true);
        controlsTime=0;
        captionMode=0;
        SetBroadcast(0);
        CameraMode(Chase.Chase);
        UpdateLensFlares();
        SetWeather(0);
        await capture("Weather-Dry");
        SetWeather(.2f);
        UpdateWeather(1f/30);
        await capture("Weather-Drizzle");
        SetWeather(1);
        for(int i=0;i<24;i++)
        {
            TickSession(1f/30);
            UpdateWeather(1f/30);
        }
        model.SetCompound(TyreCompound.Wet);
        if(drops?.Visible!=true || !spray.Visible) throw new InvalidOperationException("No rain or tyre spray");
        await capture("Weather-Wet");
        CameraMode(Chase.Director);
        UpdateLensFlares();
        await capture("Weather-TV");
        SetWeather(0);
        if(drops.Visible || spray.Visible) throw new InvalidOperationException("Rain persisted on dry track");
        SetCinematicFocus(0,0,0);
        model.Hide();
        foreach(var type in Enum.GetValues<CarClass>())
        {
            var car=new RaceCar{Transform=model.Transform};
            AddChild(car);
            car.Setup(type);
            var wheel=car.GetNode<MeshInstance3D>("FrontRightWheel");
            var seat=wheel.GlobalPosition;
            var axis=car.GlobalBasis;
            camera.SetPerspective(34,.075f,3000);
            camera.LookAtFromPosition(seat+axis.X*(type==CarClass.Truck?2.45f:1.88f)+axis.Y*.12f,seat);
            foreach(var rubber in TyreOptions.For(type))
            {
                car.SetCompound(rubber);
                await capture($"Rubber-{type}-{rubber}");
            }
            car.Hide();
            car.QueueFree();
        }
        SetProcess(true);
    }

    void VerifySuspensionAndCones()
    {
        if(details.ConePositions.Count==0) throw new InvalidOperationException("No verge cones");
        var spot=details.ConePositions[0];
        var forward=System.Numerics.Vector2.UnitX;
        if(details.StrikeBoard(spot-forward,spot,forward,.6f,1,25)!=-1 || !details.ConeDown(0) ||
            details.StrikeBoard(spot-forward,spot,forward,.6f,1,25)==-1)
            throw new InvalidOperationException("Verge cone collision");
        details.UpdateEquipment(2,0,false,"");
        details.ResetEquipment();
        if(details.ConeDown(0)) throw new InvalidOperationException("Verge cone reset");
        foreach(var type in Enum.GetValues<CarClass>())
        {
            var car=new RaceCar {Visible=false};
            AddChild(car);
            car.Setup(type);
            var wheel=car.GetNode<MeshInstance3D>("RearLeftWheel");
            var links=car.GetNode<MeshInstance3D>("Suspension2");
            car.DamageSuspension(2,false,31);
            car.Animate(1,0,false);
            if(car.DetachedLinkCount!=0 || Math.Abs(wheel.Basis.X.Y)<.1f)
                throw new InvalidOperationException($"Bent arm on {type}");
            car.DamageSuspension(2,true,32);
            car.DamageSuspension(2,true,32);
            if(car.DetachedLinkCount!=1 || !links.TopLevel || !links.Transform.IsFinite())
                throw new InvalidOperationException($"Detached suspension on {type}");
            car.Repair();
            if(car.DetachedLinkCount!=0 || links.TopLevel || Math.Abs(wheel.Basis.X.Y)>.001f)
                throw new InvalidOperationException($"Suspension repair on {type}");
            car.QueueFree();
        }
    }

    // Lock just the tape clock at the first tracking sweep. The material and
    // camera are identical between captures. HUD text remains outside the pass.
    async Task VerifyBroadcast(Func<string,Task> capture)
    {
        StartRecording();
        CameraMode(Chase.Director);
        SetProcess(false);
        muted=hudHidden=true;
        sound.Silence(true);
        controlsTime=0;
        UpdateLensFlares();
        var previous=broadcastMaterial.Shader;
        try
        {
            broadcastMaterial.Shader=new Shader { Code=BroadcastShader.Replace("TIME","probe_clock")
                .Replace("uniform int era;","uniform int era; uniform float probe_clock;") };
            broadcastMaterial.SetShaderParameter("probe_clock",1.87746f);
            SetBroadcast(1);
            SetTapeStrength(0);
            await capture("Probe-Tape-Subtle");
            using var subtle=GetViewport().GetTexture().GetImage();
            SetTapeStrength(2);
            await capture("Probe-Tape-Worn");
            using var worn=GetViewport().GetTexture().GetImage();
            double Difference(float row)
            {
                int height=worn.GetHeight(),width=worn.GetWidth(),n=0;
                double total=0;
                for(int y=(int)((row-.013f)*height);y<(int)((row+.013f)*height);y++)
                    for(int x=width/8;x<7*width/8;x+=3)
                    {
                        total+=Math.Abs(subtle.GetPixel(x,y).G-worn.GetPixel(x,y).G);
                        n++;
                    }
                return total/n;
            }
            double band=Difference(.15362f),centre=Difference(.5f);
            GD.Print(FormattableString.Invariant($"Tracking probe · band {band:F4} · centre {centre:F4}"));
            if(!(band>.03 && centre<.01)) throw new InvalidOperationException("80s tracking band missing or obscuring centre");
            SetBroadcast(0);
            if(broadcastScreen.Visible) throw new InvalidOperationException("Clean feed still runs tape");
            captionMode=captionSize=2;
            captionContrast=true;
            previewTime=3;
            sampleFlag=TrackFlag.DoubleYellow;
            ResetRadio();
            Radio("1:18.568","lapbest",reading:SpokenTime(78.568f,true));
            await capture("Probe-Captions");

            // Check the dry and wet feeds without advancing the camera clock
            // between captures. These are rendering checks, not tyre decisions.
            captionMode=0;
            previewTime=0;
            SetWeather(1);
            for(int i=0;i<24;i++)
            {
                TickSession(1f/30);
                UpdateWeather(1f/30);
            }
            UpdateLensFlares();
            if(angle!=Chase.Director || drops?.Visible!=true || !spray.Visible ||
                !camera.IsPositionInFrustum(model.Position+Vector3.Up*.75f))
                throw new InvalidOperationException("Wet TV feed lost subject or rain");
            var lens=camera.Transform;
            await capture("Probe-TV-Wet");
            SetWeather(0);
            if(drops.Visible || spray.Visible || camera.Transform!=lens)
                throw new InvalidOperationException("Dry TV feed changed view or retained rain");
            await capture("Probe-TV-Dry");
        }
        finally { broadcastMaterial.Shader=previous; SetProcess(true); }
    }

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
        bool previous=showingLineup, previousReference=focusReference;
        int previousQuality=quality;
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
            // Hold the window scale, camera pose and targets fixed while
            // switching the two kernels used in live director shots.
            quality=1;
            foreach(bool reference in new[]{false,true})
            {
                focusReference=reference;
                var front=await Measure(8);
                var rear=await Measure(24);
                GD.Print(FormattableString.Invariant($"Focus probe · {FocusTaps} taps · near/far contrast · off {off.Near:F3}/{off.Far:F3} · 8 m {front.Near:F3}/{front.Far:F3} · 24 m {rear.Near:F3}/{rear.Far:F3}"));
                if(currentFocusTaps!=(reference?18:8) || !(off.Near>.15f && off.Far>.15f &&
                     front.Near>.9f*off.Near && rear.Far>.9f*off.Far &&
                     front.Far<.8f*off.Far && rear.Near<.8f*off.Near))
                    throw new InvalidOperationException("Focus probe failed near/far depth separation");
            }
        }
        finally
        {
            SetCinematicFocus(0,1.5f,1);
            quality=previousQuality;
            focusReference=previousReference;
            near.Hide(); near.QueueFree();
            far.Hide(); far.QueueFree();
            showingLineup=previous;
            UpdateCamera();
            QueueRedraw();
        }
    }
}
