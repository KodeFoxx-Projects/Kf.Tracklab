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
    Shader? filmShader;
    float editTime, shotOrigin;
    const int FilmWarmupFrames=12;
    int warmupFrames;
    ulong filmStart;
    int lastWarmupDraw;
    bool fixedFilmClock;
    bool introProbe;
    bool primingGraphics;
    bool filmLook;
    (Vector2I size,float scale,Viewport.Msaa samples) menuRender;

    // Supersample a small desktop window. Bound only the world render on a
    // dense Retina or 4K monitor. Titles and transitions stay native.
    static float FilmScale(float pixels)=>Math.Clamp(MathF.Sqrt(3_686_400f/pixels),.25f,1.25f);

    void SetFilmLook(bool enabled)
    {
        if(filmLook==enabled) return;
        var window=GetWindow();
        if(enabled) menuRender=(window.Size,window.Scaling3DScale,window.Msaa3D);
        filmLook=enabled;
        ApplySceneProfile(window);
    }

    // Keep the film target stable while the splash covers the warm-up.
    // Standalone graphics checks can still prime both menu render paths.
    void PrimeGraphics()
    {
        primingGraphics=true;
        var window=GetWindow();
        // Warming a native-resolution, multisampled framebuffer defeats a
        // user-selected render limit on a Retina display.
        if(filmLook || renderLimit>0) return;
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
        world.Shadows(filmLook || useShadows);
        SetCinematicFocus(0,0,0);
        details.UpdateEquipment(.36f,0,false,"");
    }

    RaceCar PitShotCar=>filmCars[Array.FindIndex(OpeningShots,s=>s.Camera==FilmCamera.PitService)][0];

    void StartFilm()
    {
        fixedFilmClock = isolated && !introProbe || OS.GetCmdlineUserArgs().Contains("--frame-clock");
        ulong started=Time.GetTicksUsec();
        SetFilmLook(true);
        displayCar!.Visible=false;
        filmIndex=-1;
        filmStruck=false;
        RaceCar[]? accident=null;
        // A camera cut can follow the same car. Share that car and its
        // wheel phase across cuts, but never share within a shot or with
        // the crash vehicle or the car carrying the pit crew.
        var pool=new Dictionary<(CarClass,int,int,bool,int),RaceCar>();
        RaceCar[] Prepare(FilmShot cue)
        {
            if(cue.Camera==FilmCamera.TitleBoom && accident!=null) return accident;
            var cars=new RaceCar[cue.Cars.Length];
            if(cue.Camera==FilmCamera.Contact) accident=cars;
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
                if(cue.Camera==FilmCamera.Kyalami && i==1)
                {
                    cars[i]=Painted(spec);
                    TintGhost(cars[i]);
                }
                else if(cue.Camera is FilmCamera.Contact or FilmCamera.PitService) cars[i]=Painted(spec);
                else if(pool.TryGetValue(key,out var existing)) cars[i]=existing;
                else pool[key]=cars[i]=Painted(spec);
                if(cue.Camera==FilmCamera.Kerb) cars[i].PrepareExhaust();
            }
            return cars;
        }
        RaceCar Painted(FilmCar spec)
        {
            var car=new RaceCar{ Visible=false };
            AddChild(car);
            cast.Add(car);
            Color Paint(int channel) => new(garage.Colour((int)spec.Class,spec.Variant,spec.Pattern,channel));
            car.SetDriver(spec.Lane>0?Garage.DefaultDriver((DriverSpeaker+2)%SharedVoices.Length):DriverIdentity);
            car.Setup(spec.Class,spec.Variant);
            if(spec.Class==CarClass.Formula)
                car.SetCompound(spec.Lane<0 ? TyreCompound.Hard : spec.Variant==0?TyreCompound.Soft:TyreCompound.Medium);
            car.SetLivery(spec.Pattern,Paint(0),Paint(1),Paint(2));
            var helmet=RaceDesigns.All[(spec.Pattern+4)%9];
            car.SetHelmetPaint(helmet.Scheme,new(helmet.Main),new(helmet.Second),new(helmet.Accent));
            int seed=(int)spec.Class*11+spec.Pattern;
            car.SetMarkings(17+seed,seed,seed+7,seed+13,seed+7,seed,seed+13);
            return car;
        }
        filmCars=OpeningShots.Select(Prepare).ToArray();
        lensEffect=new ShaderMaterial { Shader=filmShader??=new Shader { Code="""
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
                // Let the warm light drain as the cloud deck closes.
                float sunset=smoothstep(18.87,19.02,clock)*(1.-smoothstep(18.93,23.12,clock));
                colour+=sunset*vec3(.18,.044,-.035)*smoothstep(.085,.9,luma);
                colour+=vec3(.11,.055,.028)*impact;
                // A gentle shoulder keeps sunlit bodywork and foreground
                // headlight streaks coloured instead of clipping to white.
                vec3 peak=max(colour-.78,vec3(0.));
                colour=min(colour,vec3(.78))+.22*(1.-exp(-peak*4.54545));
                COLOR=vec4(colour*vignette+vec3(.08,.023,.02)*flare+(grain-.5)*.043,1.);
            }
            """ }};
        grade=new ColorRect{Material=lensEffect,MouseFilter=MouseFilterEnum.Ignore,ShowBehindParent=true};
        AddChild(grade);
        grade.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        // A skip queued on the boot slate still warms the car, rain and pits.
        // Skip() clears the request before a later replay prepares these sets.
        if(!skipAfterLoad) PrepareFilmVenues();
        PrepareFilmEffects();
        RunFilm(0);
        warmupFrames = fixedFilmClock ? 0 : FilmWarmupFrames;
        if(fixedFilmClock) PrepareFilmPit(PitShotCar);
        filmStart = 0;
        lastWarmupDraw=Engine.GetFramesDrawn();
        // A first draw can compile pipelines long after the meshes were created.
        // Render every livery behind the opaque opening logo before the first beat.
        if (warmupFrames>0)
        {
            var window=GetWindow();
            restoreIntroZoom=MacIntroZoom.Begin(window);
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
            FilmDust(displayCar,.78f,.02f);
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
            warmupFrames--;
            if(warmupFrames==FilmWarmupFrames-1)
            {
                if(carrierPreview!=null) firstCarrierDraw=Time.GetTicksUsec();
                ClearFilmDust();
                PlaceCar(displayCar!,anchor,front);
                WelcomeCamera();
                // Compile the menu resolve and its lighting variant behind the
                // slate. Both can otherwise stall on the final downbeat.
                world.SetLightingQuality(quality);
                world.Shadows(useShadows);
                var window=GetWindow();
                if(window.Size==menuRender.size)
                {
                    window.Msaa3D=menuRender.samples;
                    window.Scaling3DScale=menuRender.scale;
                }
            }
            if(warmupFrames==10) ApplySceneProfile(GetWindow());
            if(warmupFrames is 9 or 8) PrimeFilmVenue(warmupFrames==9?Monza.Id:FilmTruckVenue,true);
            if(warmupFrames==7) PrimeFilmVenue(Kyalami.Id);
            if(warmupFrames==6)
            {
                SelectFilmVenue(null);
                EndCarrierWarmup();
                details.UpdateEquipment(.36f,0,false,"");
                WarmLiveryFrame();
            }
            if(warmupFrames==5) PrepareFilmPit(PitShotCar);
            if(warmupFrames==4) filmPitCar?.Hide();
            if (warmupFrames>=3)
            {
                PrimeGraphics();
                if(warmupFrames is 4 or 3) PrimeFilmVenue(warmupFrames==4?BrandsHatch.Indy:Donington.National);
            }
            else if (warmupFrames==2)
            {
                SelectFilmVenue(null);
                EndGraphicsWarmup();
                WarmLiveryFrame();
            }
            if (warmupFrames==1)
            {
                displayCar!.Hide();
                foreach(var car in cast) car.Hide();
                lensEffect.SetShaderParameter("blueprint",OpeningShots[filmIndex].Camera==FilmCamera.CornerEdit);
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
        PauseOpening(false);
        EndIntroZoom();
        CloseFilmPit();
        StopFilmEffects();
        CloseFilmLift();
        // A guest shot occupies a separate world. Closing it uncovers
        // Briarfall, even when the player chose the same venue as the shot.
        bool mainScene=activeFilmVenue==null;
        CloseFilmVenues();
        world.SetTimeOfDay(TrackTime.Day);
        world.EndFilmWeather();
        SetFilmLook(false);
        EndGraphicsWarmup();
        SetWeather(0);
        ClearFilmDust();
        // A stock circuit can be both the film location and the player's
        // circuit. Compare the actual design before reusing its terrain.
        bool reuse=mainScene && !economyScenery && film!=null && editTime==1 && film.Name==track.Name && film.Closed==track.Closed &&
            film.Forest==track.Forest && film.Width==track.Width && film.AutoKerbs==track.AutoKerbs &&
            film.PitEnabled==track.PitEnabled && film.PitSide==track.PitSide &&
            film.PitSegment==track.PitSegment && film.Points.SequenceEqual(track.Points) &&
            film.VenuePaving==track.VenuePaving && film.Paving==track.Paving && film.PatchSeed==track.PatchSeed &&
            film.DressingSeed==track.DressingSeed && PostcardCache.Key(film)==PostcardCache.Key(track) &&
            film.VenueId==track.VenueId && film.VenueName==track.VenueName &&
            film.KerbBand==track.KerbBand && film.KerbStripe==track.KerbStripe && film.KerbAccent==track.KerbAccent &&
            film.KerbEmblem==track.KerbEmblem && film.Pattern==track.Pattern && film.KerbMark==track.KerbMark &&
            film.Flag==track.Flag && track.Props is not { Count:>0 } && track.Rivers is not { Count:>0 };
        reuse|=mainScene && !economyScenery && filmIndex==0 && ReferenceEquals(shot,layout);
        EndFilmSurface();
        film=null;
        foreach (var car in cast) { car.StopExhaust(); car.Hide(); car.QueueFree(); }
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
            if(OpeningShots[filmIndex].Camera==FilmCamera.PitService) CloseFilmPit();
            foreach(var car in filmCars[filmIndex])
            {
                if(contact && OpeningShots[index].Camera!=FilmCamera.TitleBoom) car.ClearDebris();
                car.StopExhaust();
                car.Hide();
            }
        }
        filmIndex=index;
        var cue=OpeningShots[index];
        if (index>0 && !fixedFilmClock)
            playtest?.Write("event",FormattableString.Invariant($"Intro {cue.Camera} at {opening:F3}s · cue {cue.At:F3}s"));
        bool passing=cue.Camera is FilmCamera.Approach or FilmCamera.TracksidePass;
        if(cue.Camera==FilmCamera.Approach) stormPaintBeat=-1;
        if(cue.Camera is FilmCamera.Kerb or FilmCamera.Contact or FilmCamera.TitleBoom)
        {
            world.SetTimeOfDay(TrackTime.Night);
            SetRainIntensity(cue.Rain);
            world.FilmWeather(cue.Rain,1);
        }
        else if(!passing)
        {
            world.SetTimeOfDay(TrackTime.Day);
            world.EndFilmWeather();
            if(cue.Rain!=rainLevel) SetWeather(cue.Rain);
        }
        for(int i=0;i<filmCars[index].Length;i++)
        {
            var car=filmCars[index][i];
            var spec=cue.Cars[i];
            if((cue.Rain>0 || passing) && car.Compound!=TyreCompound.Wet) car.SetCompound(TyreCompound.Wet);
            if(cue.Rain==0 && !passing && car.Compound==TyreCompound.Wet && spec.Class==CarClass.Formula)
                car.SetCompound(spec.Lane<0 ? TyreCompound.Hard : spec.Variant==0?TyreCompound.Soft:TyreCompound.Medium);
            car.Show();
        }
        bool edit=cue.Camera is FilmCamera.CornerEdit;
        lensEffect.SetShaderParameter("blueprint",edit);

        // A film set has its own scene and private layout. The editor and
        // all later scenes share the same Briarfall mesh behind those shots.
        var stage=FilmVenue(cue.Circuit);
        SelectFilmVenue(stage);
        var source=stage?.Course ?? examples.First(c=>c.Name==cue.Circuit);
        film=source.Copy();
        PrepareFilmSurface();
        if(edit)
        {
            editTime=-1;
            BeginCornerEdit();
            // If the player already skipped this shot, warm the actual stock
            // layout. Keep the film's private bend and repairs out of the editor.
            if (skipAfterLoad && !fixedFilmClock && !economyScenery && track.Name==source.Name &&
                PostcardCache.Key(track)==PostcardCache.Key(source))
            {
                shot=layout;
                world.Rebuild(track,layout);
                details.Build(track,layout,world);
                editTime=1;
            }
            return;
        }
        shot=stage?.Layout ?? miniatures[source.Name];
        if(stage==null && editTime<1)
        {
            // A slow frame can skip the last step of the animated bend.
            world.Rebuild(film,shot);
            details.Build(film,shot,world);
            editTime=1;
        }
        if(cue.Camera==FilmCamera.TitleBoom) details.ResetEquipment();
        shotOrigin=cue.Camera is FilmCamera.Approach or FilmCamera.TracksidePass
            ? TrackEquipment.Gantry(shot).Distance : shot.StartDistance;
        if (cue.Section is int section)
            foreach (var sample in shot.Road)
                if (sample.Segment==section) { shotOrigin=sample.Distance; break; }
        shotOrigin+=cue.Offset;
        if(cue.Camera==FilmCamera.Kerb) StageKerb();
        if(cue.Camera==FilmCamera.Contact)
        {
            StageContact();
            PrepareFilmLift();
        }
        else if(cue.Camera==FilmCamera.TitleBoom && !filmStruck)
        {
            // Handle an explicit seek or a suspended window skipping the cue.
            StageContact();
            PrepareFilmLift();
            FilmContact(FilmHit+.8f,.05f);
            ClearFilmDust();
        }
    }

    // Give each livery the same time on screen.
    static int PaintBeat(float age) => age < .58f ? 0 : age < 1.16f ? 1 : 2;

    // Prime the first ground-level camera and its unscaled scene resolve
    // before music playback. Never seek the film or advance a vehicle.
    void WarmLiveryFrame()
    {
        int i=Array.FindIndex(OpeningShots,s=>s.Camera==FilmCamera.Livery);
        if(i<0) return;
        var cue=OpeningShots[i];
        var car=filmCars[i][0];
        float d=shot.Road.First(s=>s.Segment==cue.Section).Distance+cue.Offset+cue.Cars[0].Lead;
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
        if(cue.Camera is not (FilmCamera.Contact or FilmCamera.Kerb)) MixFilmEffects(dt);
        lensEffect.SetShaderParameter("clock",opening);
        float next = index+1<OpeningShots.Length ? OpeningShots[index+1].At : Reveal;
        float hit = 1-Mathf.SmoothStep(0,.19f,age) + Mathf.SmoothStep(next-.1f,next,opening);
        // The wet pass is a continuous pan. Do not trigger lens compression
        // or a colour pulse as the camera moves from approach to follow.
        if(cue.Camera==FilmCamera.Approach) hit=1-Mathf.SmoothStep(0,.19f,age);
        if(cue.Camera==FilmCamera.TracksidePass) hit=Mathf.SmoothStep(next-.1f,next,opening);
        if (cue.Camera==FilmCamera.Livery)
            hit+=.55f*(1-Mathf.SmoothStep(0,.105f,Math.Min(Math.Abs(age-.58f),Math.Abs(age-1.16f))));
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
            MixFilmEffects(dt);
            return;
        }
        lensEffect.SetShaderParameter("impact",hit);
        if(cue.Camera is FilmCamera.Monster or FilmCamera.Jump)
        {
            FrameFilmTrucks(cue,age,next-cue.At,Math.Min(age,dt));
            return;
        }
        if(cue.Camera==FilmCamera.PitService)
        {
            FilmPit(age,dt);
            return;
        }
        if(cue.Camera==FilmCamera.TitleBoom)
        {
            FrameFilmLift(age,next-cue.At);
            return;
        }
        if(cue.Camera==FilmCamera.CornerEdit)
        {
            FilmCornerEdit(age);
            return;
        }
        if(cue.Camera==FilmCamera.Kerb)
        {
            FilmKerb(cue,age,next-cue.At,Math.Min(age,dt));
            MixFilmEffects(dt);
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
            if(activeFilmVenue==null) PlaceCar(car,position,forward);
            else if(activeFilmVenue!=filmHighveld)
            {
                PlaceFilmCar(car,distance,spec.Lane);
                car.BrakeHeat(dt,0,cue.Speed);
            }
            else
            {
                // Guest shots run on level sections at their own asphalt datum.
                car.Position=World(position,activeFilmVenue.World.HeightAt(position));
                car.Rotation=new Vector3(0,MathF.Atan2(-forward.X,-forward.Y),0);
            }
            float steer=V.Dot(OnTrack(shot,distance+6)-OnTrack(shot,distance),SurfaceMap.Right(forward))/6;
            car.Animate(dt*(cue.Speed+spec.ExtraSpeed),steer,false);
            car.PoseDriver(steer*6,Math.Clamp(steer*23,-2,2),.24f,dt);
        }
        d+=cue.Cars[0].Lead+age*cue.Cars[0].ExtraSpeed;
        V f=V.Normalize(OnTrack(shot,d+2)-OnTrack(shot,d-2));
        var carCenter=cars[0].Position;
        if(cue.Camera is FilmCamera.Approach or FilmCamera.TracksidePass)
        {
            RaceMontage(carCenter,f);
            if(rainLevel>0) FilmRain(cars,dt);
            return;
        }
        if (cue.Camera==FilmCamera.Livery)
        {
            details.UpdateEquipment(dt,Math.Min(5,1+(int)(age/.39f)),false,"");
            // Track one rolling car from rear quarter to nose. Animate all the
            // wheels together so the paint changes without jumping the wheels.
            FilmGroove(d);
            LiveryCamera(carCenter,f,age/(next-cue.At));
            return;
        }
        FrameFilmAction(cue,cars,age,next-cue.At,f);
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

    // Retrace the bend we shaped in the editor behind the final logo.
    void FilmTrace(float progress)
    {
        const int steps=196;
        float scale=Math.Min(Size.X/1460f,Size.Y/830f);
        Vector2 ProjectTrace(float u)
        {
            V spot=OnTrack(shot,shot.StartDistance+shot.Length*u);
            return Size*.5f+Screen(spot).Rotated(-.24f)*scale*1.52f;
        }
        var previous=ProjectTrace(0);
        for (int i=1;i<=steps;i++)
        {
            float u=(float)i/steps;
            var point=ProjectTrace(u);
            float strength=Mathf.Clamp(1-(progress-u)*3,0,1);
            if (u>progress) strength=0;
            var shade=new Color(SignalRed,.10f+strength*.38f);
            DrawLine(previous,point,shade,2,true);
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
        bool edit=cue.Camera is FilmCamera.CornerEdit;
        float title=OpeningShots[^1].At;
        float dark=Ease(title-.3f,title+.21f);
        Box(new Rect2(Vector2.Zero,Size),new Color(FilmBlack,edit?.22f:.04f+.42f*dark));
        if(dark>0)
        {
            var shade=new Color(FilmBlack,.62f*dark);
            var clear=new Color(FilmBlack,0);
            DrawPolygon([Vector2.Zero,new(w*.91f,0),new(w*.73f,h),new(0,h)],[shade,clear,clear,shade]);
        }
        float step=edit?64+(t-cue.At)*6:88;
        Color gridColor=new(new Color("e6f4ff"),edit?.128f:.036f+dark*.026f);
        for(float x=t*32%step;x<w;x+=step) Line(x,0,x,h,gridColor);
        for(float y=t*12%step;y<h;y+=step) Line(0,y,w,y,gridColor);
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
            bool location=cue.Camera is FilmCamera.Banking or FilmCamera.Brands or FilmCamera.Donington or FilmCamera.Kyalami;
            float leave=location?Ease(cue.At+.86f,cue.At+1.23f):0;
            float slide=1-Ease(cue.At+.02f,cue.At+.33f)+leave*1.35f;
            float x=w*.072f-slide*(w*.072f+Math.Max(390,Measure(cue.Caption,68,display))+10),y=h*.782f;
            DrawPolygon(new Vector2[]{new(0,h*.48f),new(w*.68f,h*.48f),new(w*.68f,h),new(0,h)},
                new Color[]{new(FilmBlack,0),new(FilmBlack,0),new(FilmBlack,0),new(FilmBlack,.9f*(1-leave))});
            Label(cue.Heading,x+5,y-48,15,Colors.White,bold);
            Box(new Rect2(x+5,y-30,44,4),SignalRed);
            Label(cue.Caption,x,y+14,68,Colors.White,display);
            if (cue.Camera==FilmCamera.Livery)
            {
                int beat=PaintBeat(t-cue.At);
                var spec=cue.Cars[beat];
                for(int i=0;i<3;i++)
                {
                    float u=Ease(cue.At+beat*.58f+i*.035f,cue.At+beat*.58f+.16f+i*.035f);
                    float a=x+5+65*i-20*(1-u),b=y+58;
                    var paint=new Color(garage.Colour((int)spec.Class,spec.Variant,spec.Pattern,i));
                    DrawColoredPolygon(new Vector2[]{new(a+5,b),new(a+66,b),new(a+61,b+11),new(a,b+11)},new Color(paint,u));
                }
            }
        }
        else
        {
            FilmTrace((t-title)*.65f);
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
        OpeningSweep(1.94f,.48f);
        OpeningSweep(3.68f,.29f,-1);
        OpeningSweep(BridgeCut,.33f);
        OpeningSweep(CupStart,.44f,-1);
        OpeningSweep(MonsterStart,.27f);
        OpeningSweep(JumpStart,.17f,-1);
        OpeningSweep(FilmPitStart,.23f,-1);
        OpeningSweep(Incident+CockpitDuration,.23f,-1);
        OpeningSweep(title,.48f);
        float letterbox=h*.054f;
        Box(new Rect2(0,0,w,letterbox),FilmBlack);
        Box(new Rect2(0,h-letterbox,w,letterbox),FilmBlack);
        float inset=fpsText.Visible?fpsText.GetRect().End.X:0;
        Icon("mark",new(inset+39,letterbox*.5f),SignalRed,26);
        if(captureLeft<=0)
        {
            Label("Skip   ›",w-32,h-letterbox*.5f,14,new Color("c9cbd8"),bold,1);
            Box(new Rect2(0,h-3,w*t/Sting,3),SignalRed);
        }
        foreach (var cut in OpeningShots) if (cut.Wipe>0) Wipe(cut.At,cut.Wipe);
        Wipe(Reveal,.68f);
        // Let the side-on helmet shot breathe into the wide airfield.
        // Keep the rain visible as we cross into the cockpit.
        float Dip(float cut,float down,float up)=>Ease(cut-down,cut)*(1-Ease(cut,cut+up));
        float cover=1-Ease(0,.35f)+.94f*Dip(BankStart,.14f,.22f)+.25f*Dip(Incident,.08f,.1f);
        Box(new Rect2(Vector2.Zero,Size),new Color(FilmBlack,cover));
        if(cover>0) Icon("mark",center,new Color(SignalRed,cover),82+92*(1-cover));
        DrawFilmResponse();
        Register(new Rect2(Vector2.Zero,Size),()=>Skip(IntroSkip.Pointer));
    }
}
