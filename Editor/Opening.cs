using Godot;
using System;
using System.Linq;
using System.Collections.Generic;
using V = System.Numerics.Vector2;

namespace TrackLab;
public partial class Studio
{
    static readonly Color SignalRed=new("fa1e32"), FilmBlack=new("0b0c16");
    Circuit? film;
    Layout shot=null!;
    RaceCar[][] filmCars=Array.Empty<RaceCar[]>();
    readonly List<RaceCar> cast=new();
    int filmIndex, editIndex;
    Knot originalBend;
    ColorRect grade=null!;
    ShaderMaterial lensEffect=null!;
    float editTime, shotOrigin;
    int warmupFrames;
    ulong filmStart;
    int lastWarmupDraw;
    bool fixedFilmClock;
    bool introProbe;
    bool primingGraphics;

    // Warm the garage, Performance with and without shadows, then both
    // focus kernels without shadows. The splash covers these draws.
    void PrimeGraphics()
    {
        primingGraphics=true;
        var window=GetWindow();
        // Warming a native-resolution, multisampled framebuffer defeats a
        // user-selected render limit on a Retina display.
        if(renderLimit>0) return;
        var samples=warmupFrames is 6 or 5 ? Viewport.Msaa.Disabled : Viewport.Msaa.Msaa2X;
        if(window.Msaa3D!=samples) window.Msaa3D=samples;
        // A direct framebuffer uses a different resolve from scaled 3D.
        if(warmupFrames==3 && window.Scaling3DScale!=1) window.Scaling3DScale=1;
        world.Shadows(warmupFrames is 7 or 5);
    }

    void EndGraphicsWarmup()
    {
        EndCarrierWarmup();
        if(!primingGraphics) return;
        if(rainLevel>0) SetWeather(0);
        primingGraphics=false;
        var window=GetWindow();
        float scale=SceneScale(window.Size);
        var samples=SceneSamples(window.Size,scale);
        if(window.Msaa3D!=samples) window.Msaa3D=samples;
        if(!Mathf.IsEqualApprox(window.Scaling3DScale,scale)) window.Scaling3DScale=scale;
        world.Shadows(useShadows);
        SetCinematicFocus(0,0,0);
        details.UpdateEquipment(.36f,0,false,"");
    }

    void StartFilm()
    {
        fixedFilmClock = isolated && !introProbe || OS.GetCmdlineUserArgs().Contains("--frame-clock");
        ulong started=Time.GetTicksUsec();
        displayCar!.Visible=false;
        filmIndex=-1;
        // A camera cut can follow the same car. Share that car and its
        // wheel phase across cuts, but never share within a shot or with
        // the breakaway vehicle in the crash sequence.
        var pool=new Dictionary<(CarClass,int,int,bool,int),RaceCar>();
        RaceCar[] Prepare(FilmShot cue)
        {
            var cars=new RaceCar[cue.Cars.Length];
            for(int i=0;i<cars.Length;i++)
            {
                var spec=cue.Cars[i];
                int copy=0;
                for(int j=0;j<i;j++)
                {
                    var other=cue.Cars[j];
                    if(spec.Class==other.Class && spec.Variant==other.Variant && spec.Pattern==other.Pattern &&
                       (spec.Lane>0)==(other.Lane>0)) copy++;
                }
                var key=(spec.Class,spec.Variant,spec.Pattern,spec.Lane>0,copy);
                if(cue.Camera==FilmCamera.Contact) cars[i]=Painted(spec);
                else if(pool.TryGetValue(key,out var existing)) cars[i]=existing;
                else pool[key]=cars[i]=Painted(spec);
            }
            return cars;
        }
        RaceCar Painted(FilmCar spec)
        {
            var car=new RaceCar{ Visible=false };
            AddChild(car);
            cast.Add(car);
            Color Paint(int channel) => new(garage.Colour((int)spec.Class,spec.Variant,spec.Pattern,channel));
            car.SetDriver(spec.Lane>0?!femaleDriver:femaleDriver);
            car.Setup(spec.Class,spec.Variant);
            if(spec.Class==CarClass.Formula)
                car.SetCompound(spec.Lane<0 ? TyreCompound.Hard : spec.Variant==0?TyreCompound.Soft:TyreCompound.Medium);
            car.SetLivery(spec.Pattern,Paint(0),Paint(1),Paint(2));
            return car;
        }
        filmCars=OpeningShots.Select(Prepare).ToArray();
        lensEffect=new ShaderMaterial { Shader=new Shader { Code="""
            shader_type canvas_item;
            render_mode unshaded, blend_disabled;
            uniform sampler2D capture : hint_screen_texture, filter_linear, repeat_disable;
            uniform float clock;
            uniform float impact;
            uniform bool blueprint;
            void fragment() {
                vec2 uv=SCREEN_UV;
                vec2 v=uv-.5;
                // Brief lens compression at each cut. Keep the centre crisp.
                float rim=smoothstep(.04,.31,dot(v,v));
                uv-=v*impact*.052;
                vec2 motion=vec2(.00065,.0002)*sin(clock*2.)+impact*v*.016*rim;
                vec3 rgb=texture(capture,uv).rgb;
                rgb.r=texture(capture,uv+motion).r;
                rgb.b=texture(capture,uv-motion).b;
                if (impact>.001) {
                    vec2 smear=v*impact*.085*rim;
                    rgb=rgb*.6+texture(capture,uv-smear*.4).rgb*.25+texture(capture,uv-smear).rgb*.15;
                }
                float luma=dot(rgb,vec3(.21,.72,.07));
                float shadow=smoothstep(.04,.40,luma);
                vec3 blue=mix(vec3(.015,.028,.075),vec3(.23,.41,.53),smoothstep(.06,.68,luma));
                blue=mix(blue,vec3(.92,.97,.99),smoothstep(.65,.97,luma));
                vec3 colour=(rgb-.38)*1.24+.35;
                colour=mix(blue,colour,blueprint ? .14 : .88);
                colour+=vec3(.021,.036,.079)*(1.-shadow);
                colour+=vec3(.12,.043,.005)*smoothstep(.62,1.,luma);
                float vignette=1.-.64*smoothstep(.045,.5,dot(v,v));
                float flare=pow(max(0.,1.-abs(uv.x+.31*uv.y-fract(clock*.37)*1.6)*2.1),4.);
                float grain=fract(52.982*fract(dot(FRAGCOORD.xy,vec2(.06711,.005837))+clock*.56));
                // One diffuse flash through rain over the straight. Lift the
                // cloud and its reflection without cutting to a white frame.
                float flash=smoothstep(12.59,12.68,clock)*(1.-smoothstep(12.68,13.07,clock));
                float glow=max(0.,1.-abs(uv.x-.67)*1.75);
                colour+=vec3(.16,.22,.30)*flash*glow*(.36+luma)*(1.-.55*uv.y);
                colour+=vec3(.11,.055,.028)*impact;
                COLOR=vec4(colour*vignette+vec3(.08,.023,.02)*flare+(grain-.5)*.043,1.);
            }
            """ }};
        grade=new ColorRect{Material=lensEffect,MouseFilter=MouseFilterEnum.Ignore,ShowBehindParent=true};
        AddChild(grade);
        grade.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        RunFilm(0);
        warmupFrames = fixedFilmClock ? 0 : 7;
        filmStart = 0;
        lastWarmupDraw=Engine.GetFramesDrawn();
        // A first draw can compile pipelines long after the meshes were created.
        // Render every livery behind the opaque opening logo before the first beat.
        if (warmupFrames>0)
        {
            // A small window at Balanced uses a direct render target. Warm
            // the scaled resolve path too before a Retina maximize needs it.
            // The cover is fully opaque. Native always stays at 100%.
            var window=GetWindow();
            restoreIntroZoom=MacIntroZoom.Begin(window);
            if(quality==1 && window.Scaling3DScale==1) window.Scaling3DScale=.9f;
            PrimeGraphics();
            // Keep every car inside the frustum, including the last row
            // when the shot list grows or a player uses a narrow window.
            float aspect=Math.Max(.25f,Size.X/Math.Max(Size.Y,1));
            int columns=Math.Max(1,Mathf.CeilToInt(MathF.Sqrt(cast.Count*aspect)));
            int rows=(cast.Count+columns-1)/columns;
            float depth=Math.Max(20,Math.Max(rows*7,columns*4/aspect)*1.32f);
            camera.SetPerspective(45,.1f,4000);
            displayCar.GlobalPosition=camera.ToGlobal(new Vector3(0,0,-12));
            displayCar.Show();
            WarmCarrier(displayCar.Transform);
            // Include the flag material in the covered draw before its first
            // on-camera appearance at the impact.
            details.UpdateEquipment(.36f,0,false,"double yellow");
            for(int i=0;i<cast.Count;i++)
            {
                float x=(i%columns-(columns-1)*.5f)*4;
                float y=(i/columns-(rows-1)*.5f)*7;
                cast[i].GlobalPosition=camera.ToGlobal(new Vector3(x,y,-depth));
                cast[i].Show();
            }
        }
        if (!muted)
        {
            music.Stream=GD.Load<AudioStream>("res://Assets/Intro.wav");
            music.VolumeLinear=.5623f*MusicGain;
        }
        studioAge=0;
        if(fixedFilmClock) StartStudioIntro();
        else playtest?.Write("warmup",FormattableString.Invariant(
            $"Prepared {cast.Count} cars and first shot in {(Time.GetTicksUsec()-started)/1000f:F1} ms"));
    }

    float FilmTime(float delta)
    {
        // A movie export and a gallery advance by rendered frames. On a player's
        // machine a capped simulation delta would leave cuts behind the audio.
        if (warmupFrames>0)
        {
            // On macOS the native full-screen transition can tick the game
            // while the window has yet to present any of the prepared cars.
            int drawn=Engine.GetFramesDrawn();
            if(DisplayServer.GetName()!="headless" && (drawn==lastWarmupDraw || !DisplayServer.WindowCanDraw())) return 0;
            lastWarmupDraw=drawn;
            if (--warmupFrames==6)
            {
                EndCarrierWarmup();
                details.UpdateEquipment(.36f,0,false,"");
                WarmLiveryFrame();
            }
            if (warmupFrames>=3) PrimeGraphics();
            else if (warmupFrames==2)
            {
                EndGraphicsWarmup();
                WarmLiveryFrame();
            }
            if (warmupFrames==1)
            {
                displayCar!.Hide();
                foreach(var car in cast) car.Hide();
                lensEffect.SetShaderParameter("blueprint",OpeningShots[filmIndex].Camera==FilmCamera.Blueprint);
                RunFilm(0);
            }
            if (warmupFrames>0) return 0;
            StartStudioIntro();
            return 0;
        }
        if(studioAge<StudioDuration) { TickStudio(delta); return 0; }
        if (fixedFilmClock) return Math.Min(Sting,opening+delta);
        return Math.Min(Sting,(Time.GetTicksUsec()-filmStart)/1000000f);
    }

    void FinishFilm()
    {
        EndIntroZoom();
        EndGraphicsWarmup();
        if(rainLevel>0) SetWeather(0);
        ClearFilmDust();
        // A stock circuit can be both the film location and the player's
        // circuit. Compare the actual design before reusing its terrain.
        bool reuse=film!=null && editTime==1 && film.Closed==track.Closed &&
            film.Forest==track.Forest && film.Width==track.Width && film.AutoKerbs==track.AutoKerbs &&
            film.PitEnabled==track.PitEnabled && film.PitSide==track.PitSide &&
            film.PitSegment==track.PitSegment && film.Points.SequenceEqual(track.Points);
        film=null;
        foreach (var car in cast) { car.Hide(); car.QueueFree(); }
        cast.Clear();
        filmCars=Array.Empty<RaceCar[]>();
        grade.Hide(); grade.QueueFree();
        if(reuse) { details.ResetEquipment(); return; }
        world.Rebuild(track,layout);
        details.Build(track,layout,world);
    }

    void BeginShot(int index)
    {
        if (filmIndex>=0)
        {
            bool contact=OpeningShots[filmIndex].Camera==FilmCamera.Contact;
            if(contact) ClearFilmDust();
            foreach(var car in filmCars[filmIndex])
            {
                if(contact) car.ClearDebris();
                car.Hide();
            }
        }
        filmIndex=index;
        var cue=OpeningShots[index];
        if (index>0 && !fixedFilmClock)
            playtest?.Write("event",FormattableString.Invariant($"Intro {cue.Camera} at {opening:F3}s · cue {cue.At:F3}s"));
        if(cue.Rain!=rainLevel) SetWeather(cue.Rain);
        foreach(var car in filmCars[index])
        {
            if(cue.Rain>0 && car.Compound!=TyreCompound.Wet) car.SetCompound(TyreCompound.Wet);
            car.Show();
        }
        bool edit=cue.Camera is FilmCamera.Blueprint or FilmCamera.CornerEdit;
        lensEffect.SetShaderParameter("blueprint",edit);

        // Work only on private copies of the examples, never on a session or named save.
        var source=examples.FirstOrDefault(c=>c.Name==cue.Circuit) ?? examples[0];
        bool rebuild=film?.Name!=source.Name || editTime<1;
        film=source.Copy();
        editTime=edit ? -1 : 1;
        if(cue.Camera==FilmCamera.CornerEdit)
        {
            BeginCornerEdit();
            return;
        }
        if (edit)
        {
            editIndex=Math.Clamp(cue.Section??0,0,film.Points.Count-1);
            originalBend=film.Points[editIndex];
            return;
        }
        if (rebuild)
        {
            // A slow frame can skip the last step of the animated bend.
            shot=miniatures[source.Name];
            world.Rebuild(film,shot);
            details.Build(film,shot,world);
        }
        if(cue.Camera==FilmCamera.TitleBoom) details.ResetEquipment();
        shotOrigin=cue.Camera is FilmCamera.Approach or FilmCamera.TracksidePass
            ? TrackEquipment.Gantry(shot).Distance : shot.StartDistance;
        if (cue.Section is int section)
            foreach (var sample in shot.Road)
                if (sample.Segment==section) { shotOrigin=sample.Distance; break; }
        shotOrigin+=cue.Offset;
        if(cue.Camera==FilmCamera.Kerb) StageKerb();
        if(cue.Camera==FilmCamera.Contact) StageContact();
    }

    // Two changes on the syncopated keys in the five-beat garage phrase.
    static int PaintBeat(float age) => age < .675f ? 0 : age < 1.35f ? 1 : 2;

    // Prime the first ground-level camera and its unscaled scene resolve
    // before music playback. Never seek the film or advance a vehicle.
    void WarmLiveryFrame()
    {
        int i=Array.FindIndex(OpeningShots,s=>s.Camera==FilmCamera.Livery);
        if(i<0) return;
        var cue=OpeningShots[i];
        var car=filmCars[i][0];
        float d=shot.StartDistance+cue.Offset+cue.Cars[0].Lead;
        V f=V.Normalize(OnTrack(shot,d+2)-OnTrack(shot,d-2));
        displayCar!.Hide();
        foreach(var other in cast) other.Hide();
        PlaceCar(car,OnTrack(shot,d)+SurfaceMap.Right(f)*cue.Cars[0].Lane,f);
        car.Show();
        lensEffect.SetShaderParameter("blueprint",false);
        LiveryCamera(car.Position,f,0);
        // Compile the actual rain passes while the splash covers the frame.
        if(primingGraphics)
        {
            SetWeather(.82f);
            FilmRain(filmCars[i],0);
        }
    }

    void LiveryCamera(Vector3 centre,V f,float u)
    {
        float azimuth=-.98f+u*2.05f;
        var arm=f*MathF.Sin(azimuth)+SurfaceMap.Right(f)*MathF.Cos(azimuth);
        var lens=centre+World(arm*(6.55f-1.1f*u),3.7f-2.7f*u);
        camera.SetPerspective(35+u*6,.08f,3000);
        camera.LookAtFromPosition(lens,centre+World(f*.24f,.38f));
        camera.RotateObjectLocal(Vector3.Back,-.065f+.11f*u);
    }

    void RunFilm(float dt)
    {
        int index=0;
        while (index+1<OpeningShots.Length && opening>=OpeningShots[index+1].At) index++;
        if (filmIndex!=index) BeginShot(index);
        var cue=OpeningShots[index];
        float age=opening-cue.At;
        lensEffect.SetShaderParameter("clock",opening);
        float next = index+1<OpeningShots.Length ? OpeningShots[index+1].At : Reveal;
        float hit = 1-Mathf.SmoothStep(0,.19f,age) + Mathf.SmoothStep(next-.1f,next,opening);
        // The wet pass is a continuous pan. Do not trigger lens compression
        // or a colour pulse as the camera moves from approach to follow.
        if(cue.Camera==FilmCamera.Approach) hit=1-Mathf.SmoothStep(0,.19f,age);
        if(cue.Camera==FilmCamera.TracksidePass) hit=Mathf.SmoothStep(next-.1f,next,opening);
        if (cue.Camera==FilmCamera.Livery)
            hit+=.55f*(1-Mathf.SmoothStep(0,.105f,Math.Min(Math.Abs(age-.675f),Math.Abs(age-1.35f))));
        if(cue.Camera==FilmCamera.Braking)
        {
            lensEffect.SetShaderParameter("impact",hit*.72f);
            FilmBraking(cue,age,next-cue.At,Math.Min(age,dt));
            return;
        }
        if(cue.Camera==FilmCamera.Contact)
        {
            float since=age-FilmHit;
            hit+=.75f*(1-Mathf.SmoothStep(0,.14f,Math.Abs(since)));
            lensEffect.SetShaderParameter("impact",hit);
            FilmContact(age,dt);
            return;
        }
        lensEffect.SetShaderParameter("impact",hit);
        if(cue.Camera==FilmCamera.CornerEdit)
        {
            FilmCornerEdit(age);
            return;
        }
        if(cue.Camera==FilmCamera.Kerb)
        {
            FilmKerb(cue,age,next-cue.At,Math.Min(age,dt));
            return;
        }
        if (cue.Camera==FilmCamera.Blueprint)
        {
            // Drag a real bend and rebuild its fillet, kerbs, run-off and elevation.
            float a=Mathf.SmoothStep(.35f,1.76f,age);
            if (editTime!=a && (a==0 || a==1 || a-editTime>.015f))
            {
                var point=originalBend;
                film!.Points[editIndex]=point with { X=point.X-101*(1-a),Y=point.Y+57*(1-a),
                    Radius=Mathf.Lerp(24,point.Radius,a) };
                shot=a==1?miniatures[film.Name]:Geometry.Build(film);
                world.Rebuild(film,shot,editTime>=0 && a<1);
                if (editTime<0 || a==1) details.Build(film,shot,world);
                editTime=a;
            }
            float z=Mathf.SmoothStep(.04f,2.4f,age);
            camera.SetOrthogonal(Mathf.Lerp(745,335,z),1,4000);
            camera.Position=World(V.Lerp(new(5,2),originalBend.Position-new V(133,9),z),1250);
            camera.Rotation=new Vector3(-Mathf.Pi/2,.055f-age*.04f,0);
            return;
        }
        float d=shotOrigin+age*cue.Speed;
        var cars=filmCars[index];
        for (int i=0;i<cars.Length;i++)
        {
            var spec=cue.Cars[i];
            var car=cars[i];
            if (cue.Camera==FilmCamera.Livery) car.Visible=i==PaintBeat(age);
            float distance=d+spec.Lead+age*spec.ExtraSpeed;
            V forward=V.Normalize(OnTrack(shot,distance+1.6f)-OnTrack(shot,distance-1.6f));
            var position=OnTrack(shot,distance)+SurfaceMap.Right(forward)*spec.Lane;
            PlaceCar(car,position,forward);
            float steer=V.Dot(OnTrack(shot,distance+6)-OnTrack(shot,distance),SurfaceMap.Right(forward))/6;
            car.Animate(dt*(cue.Speed+spec.ExtraSpeed),steer,false);
            car.PoseDriver(steer*6,Math.Clamp(steer*23,-2,2),.24f,dt);
        }
        d+=cue.Cars[0].Lead+age*cue.Cars[0].ExtraSpeed;
        V f=V.Normalize(OnTrack(shot,d+2)-OnTrack(shot,d-2)), side=SurfaceMap.Right(f);
        var carCenter=cars[0].Position;
        if(cue.Camera is FilmCamera.Overhead or FilmCamera.Approach or FilmCamera.TracksidePass)
        {
            RaceMontage(cue,age,next-cue.At,carCenter,f);
            if(cue.Rain>0) FilmRain(cars,dt);
            return;
        }
        if (cue.Camera==FilmCamera.Livery)
        {
            details.UpdateEquipment(dt,Math.Min(5,1+(int)(age/.39f)),false,"");
            // Track one rolling car from rear quarter to nose. Animate all the
            // wheels together so the paint changes without jumping the wheels.
            LiveryCamera(carCenter,f,age/(next-cue.At));
            return;
        }
        if (cue.Camera==FilmCamera.LowFront)
        {
            details.UpdateEquipment(dt,0,true,"green");
            float u=Mathf.SmoothStep(0,1.66f,age);
            var viewPoint=carCenter+World(f*(6.6f+1.5f*u)-side*(4.4f-u*3.1f),.86f+u*.37f);
            camera.SetPerspective(39+3*u-1.25f*Mathf.SmoothStep(.25f,1.22f,age),.08f,3000);
            camera.LookAtFromPosition(viewPoint,carCenter+World(side*(.4f+u),.52f));
            camera.RotateObjectLocal(Vector3.Back,-.045f);
        }
        else
        {
            if (cue.Camera==FilmCamera.FlyBy)
            {
                float u=Mathf.SmoothStep(0,.77f,age);
                // Sweep past the near tyre as the second car draws level.
                var lens=carCenter+World(f*(3.25f-4.9f*u)+side*(3.1f+.7f*u),.58f+.54f*u);
                camera.SetPerspective(48+6*u,.06f,3000);
                camera.LookAtFromPosition(lens,carCenter+World(f*(.65f-.7f*u),.56f));
                camera.RotateObjectLocal(Vector3.Back,.068f-.13f*u);
                return;
            }
            if (cue.Camera==FilmCamera.Truck)
            {
                float u=Mathf.SmoothStep(0,.78f,age);
                var lens=carCenter+World(f*(10.3f-2.6f*u)+side*(6.4f-4.2f*u),1.68f-u*.83f);
                camera.SetPerspective(37+u*7,.1f,3600);
                camera.LookAtFromPosition(lens,carCenter+World(f*.55f,1.45f));
                camera.RotateObjectLocal(Vector3.Back,-.068f+.07f*u);
                return;
            }
            float boom=Mathf.SmoothStep(.07f,3.8f,age+cue.BoomLeadIn);
            var eye=carCenter+World(-f*(6.4f+boom*12)+side*(2.7f+boom*3),2.3f+boom*21);
            camera.SetPerspective(49,.1f,3600);
            camera.LookAtFromPosition(eye,carCenter+World(f*(1.9f+boom*7)+side*.95f,.6f));
            camera.RotateObjectLocal(Vector3.Back,.05f-boom*.13f);
        }
    }

    void Stripe(float center,float width,Color tint)
    {
        float d=Size.Y*.245f;
        DrawColoredPolygon(new Vector2[]{new(center+d,0),new(center+width+d,0),
            new(center+width-d,Size.Y),new(center-d,Size.Y)},tint);
    }
    void Wipe(float at,float span,float? clock=null)
    {
        float t=((clock??opening)-at)/span;
        if(Math.Abs(t)>.5f) return;
        float x=Size.X/2+t*(Size.X*1.72f+Size.Y*.5f);
        float w=Size.X*.22f;
        Stripe(x-w*1.43f,6,SignalRed);
        Stripe(x-w*1.36f,w*.33f,Colors.White);
        Stripe(x-w,w*1.8f,SignalRed);
        Stripe(x+w*.8f,w*.22f,FilmBlack);
        Stripe(x+w*1.02f,6,SignalRed);
    }

    // Trace the geometry from the current shot, including edits made during the film.
    void FilmTrace(bool plan,float progress)
    {
        const int steps=196;
        float scale=Math.Min(Size.X/1460f,Size.Y/830f);
        Vector2 ProjectTrace(float u)
        {
            V spot=OnTrack(shot,shot.StartDistance+shot.Length*u);
            return plan ? camera.UnprojectPosition(World(spot,0))
                : Size*.5f+Screen(spot).Rotated(-.24f)*scale*1.52f;
        }
        var previous=ProjectTrace(0);
        for (int i=1;i<=steps;i++)
        {
            float u=(float)i/steps;
            var point=ProjectTrace(u);
            float strength=Mathf.Clamp(1-(progress-u)*3,0,1);
            if (u>progress) strength=0;
            if (!plan || strength>0)
            {
                var shade=plan ? new Color(SignalRed,strength*.96f) :
                    new Color(SignalRed,.10f+strength*.38f);
                DrawLine(previous,point,shade,plan?3:2,true);
            }
            previous=point;
        }
        if (progress is >0 and <1)
        {
            var head=ProjectTrace(progress);
            Dot(head,10,new Color(SignalRed,.24f)); Dot(head,4,SignalRed); Dot(head,2,Colors.White);
        }
    }

    void DrawOpening()
    {
        float t=opening, w=Size.X, h=Size.Y;
        var center=Size*.5f;
        float Ease(float a,float b)=>Mathf.SmoothStep(a,b,t);
        var cue=OpeningShots[filmIndex];
        bool edit=cue.Camera is FilmCamera.Blueprint or FilmCamera.CornerEdit;
        float title=OpeningShots[^1].At;
        float dark=Ease(title-.3f,title+.21f);
        Box(new Rect2(Vector2.Zero,Size),new Color(FilmBlack,edit?.22f:.04f+.81f*dark));
        float step=edit?64+(t-cue.At)*6:88;
        Color gridColor=new(new Color("e6f4ff"),edit?.128f:.036f+dark*.026f);
        for(float x=t*32%step;x<w;x+=step) Line(x,0,x,h,gridColor);
        for(float y=t*12%step;y<h;y+=step) Line(0,y,w,y,gridColor);
        if (cue.Camera==FilmCamera.Blueprint)
        {
            FilmTrace(true,(t-cue.At)*.74f);
            for(int i=0;i<film!.Points.Count;i++)
            {
                var point=shot.Road.FirstOrDefault(s=>s.Segment==i);
                var p=camera.UnprojectPosition(World(point.Position,point.Height));
                float a=Ease(cue.At+.02f+i*.023f,cue.At+.29f+i*.023f);
                if (i!=editIndex) {Dot(p,7*a,FilmBlack); Dot(p,4*a,Colors.White);continue;}
                DrawCircle(p,20+6*MathF.Sin(t*7),new Color(SignalRed,.8f),false,2,true);
                Dot(p,14,SignalRed); Dot(p,5,Colors.White);
                var tab=p+new Vector2(54,-60);
                DrawLine(p,tab,Colors.White,1.5f,true);
                Box(new Rect2(tab.X,tab.Y-34,126,35),FilmBlack);
                Box(new Rect2(tab.X,tab.Y-34,4,35),SignalRed);
                Label("R   "+Number(shot.Radii[editIndex],"0.0")+" m",tab.X+17,tab.Y-17,16,Colors.White,bold);
            }
        }
        if(cue.Camera==FilmCamera.CornerEdit) DrawCornerEdit(t-cue.At);
        else if(cue.Caption.Length==0)
        {
            // No lower third in the close-up. The tick marks pass like the pit wall.
            for(int i=0;i<44;i++)
            {
                float x=(i*41+t*920)%w;
                float y=h*.898f;
                Line(x,y,x-5,y+10,new Color(Colors.White,i%5==0?.58f:.21f),2);
            }
        }
        else if(cue.Camera!=FilmCamera.TitleBoom)
        {
            float slide=1-Ease(cue.At+.02f,cue.At+(cue.Camera==FilmCamera.Truck?.21f:.33f));
            float x=w*.072f-slide*390,y=h*.782f;
            DrawPolygon(new Vector2[]{new(0,h*.48f),new(w*.68f,h*.48f),new(w*.68f,h),new(0,h)},
                new Color[]{new(FilmBlack,0),new(FilmBlack,0),new(FilmBlack,0),new(FilmBlack,.9f)});
            Label(cue.Heading,x+5,y-48,15,Colors.White,bold);
            Box(new Rect2(x+5,y-30,44,4),SignalRed);
            Label(cue.Caption,x,y+14,68,Colors.White,display);
            if (cue.Camera==FilmCamera.Livery)
            {
                int beat=PaintBeat(t-cue.At);
                var spec=cue.Cars[beat];
                for(int i=0;i<3;i++)
                {
                    float u=Ease(cue.At+beat*.675f+i*.035f,cue.At+beat*.675f+.16f+i*.035f);
                    float a=x+5+65*i-20*(1-u),b=y+58;
                    var paint=new Color(garage.Colour((int)spec.Class,spec.Variant,spec.Pattern,i));
                    DrawColoredPolygon(new Vector2[]{new(a+5,b),new(a+66,b),new(a+61,b+11),new(a,b+11)},new Color(paint,u));
                }
            }
        }
        else
        {
            FilmTrace(false,(t-title)*.65f);
            for(int i=0;i<10;i++)
            {
                float phase=(t*.21f+i*.1f)%1;
                Stripe(phase*(w+h*.5f)-h*.25f,i%3==0?64:2,new Color(Colors.White,i%3==0?.023f:.1f));
            }
            float enter=Ease(title,title+.33f),open=Ease(title+.23f,title+.68f),glide=Ease(Reveal-.82f,Reveal);
            float width=Measure(cue.Heading,132,display);
            var p=center+new Vector2(0,-82);
            if (open>0 && open<1)
            {
                for (int i=1;i<=3;i++)
                    Label(cue.Heading,p.X+80+(1-open)*(190+i*37),p.Y-7,132,new Color(SignalRed,open*(1-open)*.55f),display,.5f);
            }
            if(open>0) Label(cue.Heading,p.X+80+(1-open)*190,p.Y-7,132,new Color(Colors.White,open),display,.5f);
            Icon("mark",p-new Vector2(open*(width/2+12)+(1-enter)*270,0),SignalRed,140+18*(1-enter)+8*glide);
            float line=Ease(title+.25f,title+.82f);
            float rush=Ease(title+.1f,title+.7f);
            if (rush<1)
                for(int i=0;i<6;i++)
                {
                    float tip=p.X-75-Math.Abs((i-3)*14)-Mathf.Lerp(0,450,rush);
                    Line(tip-230,p.Y+i*14-39,tip,p.Y+i*14-39,new Color(SignalRed,(1-rush)*enter*.66f),3);
                }
            Line(p.X-298*line,p.Y+92,p.X+298*line,p.Y+92,SignalRed,3);
            float text=Ease(title+.44f,title+.93f);
            DrawTextureRect(titleLogo,new Rect2(p.X-62,p.Y+102+12*(1-text),124,124),false,new Color(Colors.White,text));
            Label(cue.Caption,p.X,p.Y+251+18*(1-text),22,new Color(Colors.White,text),medium,.5f);
        }
        float letterbox=h*.054f;
        Box(new Rect2(0,0,w,letterbox),FilmBlack);
        Box(new Rect2(0,h-letterbox,w,letterbox),FilmBlack);
        Icon("mark",new(39,letterbox*.5f),SignalRed,26);
        Label("Skip   ›",w-32,h-letterbox*.5f,14,new Color("c9cbd8"),bold,1);
        Box(new Rect2(0,h-3,w*t/Sting,3),SignalRed);
        foreach (var cut in OpeningShots) if (cut.Wipe>0) Wipe(cut.At,cut.Wipe);
        Wipe(Reveal,.68f);
        float cover=1-Ease(0,.35f);
        Box(new Rect2(Vector2.Zero,Size),new Color(FilmBlack,cover));
        if(cover>0) Icon("mark",center,new Color(SignalRed,cover),82+92*(1-cover));
        Register(new Rect2(Vector2.Zero,Size),Skip);
    }
}
