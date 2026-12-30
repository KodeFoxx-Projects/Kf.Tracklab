using System;
using Godot;
using V = System.Numerics.Vector2;

namespace TrackLab;
public partial class Studio
{
    bool ghostEnabled;
    GhostLap? ghostBest;
    readonly GhostRecorder ghostRecorder = new();
    RaceCar? ghostCar;
    enum GhostPhase { Off, Waiting, Recording, Ready, Playing, Finished, Paused }
    readonly record struct GhostState(GhostPhase Phase,string Reason="");
    GhostState? lastGhostState;
    GhostLap? lastGhostSource;
    bool PracticeGhost=>ghostBest!=null && ghostBest.Seconds!=times.ByOwner![2][0];
    string GhostSource=>pinnedGhost!=null?"Selected lap":PracticeGhost?"Manual practice":"Manual best";

    GhostState GhostStatus()
    {
        if(!ghostEnabled) return new(GhostPhase.Off);
        if(changingWeather) return new(GhostPhase.Paused,"Changing weather");
        if(race.IsPractice) return new(GhostPhase.Paused,"Corner drill");
        if(inRecovery || race.NeedsRecovery || race.StagingCrash) return new(GhostPhase.Paused,"Recovery");
        if(race.PitRequested) return new(GhostPhase.Paused,"Pit stop");
        if(race.Damage>0) return new(GhostPhase.Paused,"Repairs needed");
        if(!race.LapValid) return new(GhostPhase.Paused,"Invalid lap");
        if(owners==3 && race.FlyingLap) return new(GhostPhase.Paused,"Shared lap");
        if(ghostBest!=null)
            return new(!race.FlyingLap ? GhostPhase.Ready :
                race.LapTime<=ghostBest.Seconds ? GhostPhase.Playing : GhostPhase.Finished);
        if(ghostRecorder.Recording && !race.AutoDrive && race.FlyingLap) return new(GhostPhase.Recording);
        return new(GhostPhase.Waiting,race.AutoDrive?"AI driving":race.FlyingLap?"Next lap":"At the line");
    }

    long GhostDelta=>ClockMs(race.LapTime)-ClockMs(ghostBest!.AtDistance(race.Progress));
    string GhostLabel(GhostState state)=>state.Phase switch
    {
        GhostPhase.Waiting=>"Waiting for a full manual lap",
        GhostPhase.Recording=>"Recording your lap",
        GhostPhase.Ready=>$"Ready · {GhostSource} {TimeLabel(ghostBest!.Seconds)}",
        GhostPhase.Playing=>$"{GhostSource} · {Number(GhostDelta/1000f,"+0.000;-0.000;0.000")} s",
        GhostPhase.Finished=>GhostSource+" finished",
        GhostPhase.Paused=>"Paused · "+state.Reason,
        _=>"Off"
    };
    string GhostStatusText=>"Ghost · "+GhostLabel(GhostStatus());

    string GhostHelp(GhostState state)=>state.Phase switch
    {
        _ when changingWeather=>"Ghost needs fixed weather. Restarting resets session times.",
        GhostPhase.Off=>"Enable to record a clean manual lap or replay a saved one.",
        GhostPhase.Waiting when times.ByOwner?[2][0]>0=>"Best has no replay. Next clean solo lap saves a practice ghost.",
        GhostPhase.Waiting when race.AutoDrive=>"Take over before the line. AI laps cannot record your ghost.",
        GhostPhase.Waiting=>"Recording starts at the next timed crossing. Drive the whole lap.",
        GhostPhase.Paused=>"Retry at the next full timed lap after a clean crossing.",
        GhostPhase.Recording=>"Finish cleanly without handing over or pitting.",
        GhostPhase.Finished=>"Playback restarts at the next timed crossing.",
        _ when pinnedGhost!=null=>"Your selected lap stays pinned. Faster laps save separately.",
        _ when PracticeGhost=>"Practice replay only. Your faster personal best stays on record.",
        GhostPhase.Playing=>"The replay car hides at close range. The delta stays live.",
        _=>"Playback starts at the next timed crossing."
    };

    void LogGhost(GhostState state)
    {
        if(lastGhostState==state && lastGhostSource==ghostBest) return;
        lastGhostState=state;
        lastGhostSource=ghostBest;
        string source=ghostBest==null?"none":GhostSource+" "+TimeLabel(ghostBest.Seconds);
        playtest?.Write("ghost",$"state={state.Phase} {state.Reason} · source={source} · lap={race.Lap}");
    }

    void ToggleGhost()
    {
        if (changingWeather && !ghostEnabled) { Notify(GhostHelp(GhostStatus())); return; }
        if (race.IsPractice) return;
        ghostEnabled = !ghostEnabled;
        if (ghostEnabled) LoadGhost();
        else CloseGhost();
        var state=GhostStatus();
        LogGhost(state);
        Notify(state.Phase==GhostPhase.Waiting ? GhostHelp(state) : GhostStatusText);
        SavePreferences();
        QueueRedraw();
    }

    void LoadGhost()
    {
        if (race.IsPractice || times.ByOwner == null) return;
        ulong loadAt=Time.GetTicksUsec();
        ghostBest = pinnedGhost ?? times.Replay(layout.Length);
        if(pinnedGhost==null && archive!=null) ghostBest=archive.Best(timingFile,ghostBest);
        ulong replayReady=Time.GetTicksUsec();
        // Build and tint the complete car at session setup or explicit enable.
        // The first recorded crossing must only change its pose and visibility.
        ghostCar ??= CreateGhost();
        ghostCar.Hide();
        frameTimings.Mark(FrameEvent.GhostLoaded);
        playtest?.Write("frame-time",FormattableString.Invariant(
            $"ghost replayMs={(replayReady-loadAt)*.001:F2} modelMs={(Time.GetTicksUsec()-replayReady)*.001:F2} saved={ghostBest!=null}"));
    }

    void CloseGhost()
    {
        ghostBest = null;
        lastGhostState=null;
        lastGhostSource=null;
        ghostRecorder.Reset();
        if (ghostCar != null)
        {
            ghostCar.Visible = false;
            ghostCar.QueueFree();
            ghostCar = null;
        }
    }

    void GhostStep()
    {
        if (ghostEnabled && !changingWeather) ghostRecorder.Step(race, layout.Length, StepTime);
    }

    // The ghost is a visual sibling. No simulation, skid marks, audio,
    // collision shapes, marshal signals or driver memory are attached to it.
    RaceCar CreateGhost()
    {
        var body = new RaceCar();
        AddChild(body);
        body.Setup(carClass, Variant);
        TintGhost(body);
        return body;
    }

    void TintGhost(RaceCar body)
    {
        var tint = new StandardMaterial3D
        {
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(.2f, .84f, 1, .32f),
            EmissionEnabled = true, Emission = new Color(.02f, .28f, .39f),
            RimEnabled = true, Rim = .8f
        };
        // The transparent override has its own driver pipeline. Prime each
        // vertex format during setup rather than on the first timed replay.
        var warmed=new System.Collections.Generic.HashSet<ulong>();
        void Paint(Node root)
        {
            if (root is GeometryInstance3D geometry)
            {
                // This ground quad depends on a soft shadow texture. Applying
                // the body tint to it would draw a cyan slab under the ghost.
                if (geometry.Name=="Contact") { geometry.Hide(); return; }
                geometry.MaterialOverride = tint;
                geometry.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                if(geometry is MeshInstance3D {Mesh:Mesh mesh} && mesh.GetSurfaceCount()>0 &&
                    DisplayServer.GetName()!="headless" && RenderingServer.GetCurrentRenderingMethod()=="gl_compatibility" &&
                    warmed.Add(mesh is ArrayMesh array?(ulong)array.SurfaceGetFormat(0):0))
                {
                    var proxy=new MeshInstance3D {Mesh=mesh,MaterialOverride=tint,
                        CastShadow=GeometryInstance3D.ShadowCastingSetting.Off,
                        Position=Vector3.Down*20000};
                    AddChild(proxy);
                    RenderingServer.InstanceSetIgnoreCulling(proxy.GetInstance(),true);
                    RenderingServer.Singleton.Connect(RenderingServer.SignalName.FramePostDraw,
                        new Callable(proxy,Node.MethodName.QueueFree),(uint)GodotObject.ConnectFlags.OneShot);
                }
            }
            foreach (var child in root.GetChildren()) Paint(child);
        }
        Paint(body);
    }

    void RenderGhost()
    {
        var state=GhostStatus();
        LogGhost(state);
        if (state.Phase!=GhostPhase.Playing || ghostCar==null)
        {
            if (ghostCar != null) ghostCar.Visible = false;
            return;
        }
        frameTimings.First(FrameEvent.GhostPlaying);
        var pose = ghostBest!.AtTime(race.LapTime);
        // Keep the live car readable at a near-perfect overlap.
        bool visible=V.DistanceSquared(pose.Position, race.Position) > 1.5f;
        ghostCar.Visible = visible;
        if(visible) frameTimings.First(FrameEvent.GhostVisible);
        int road=layout.HasBridge?SurfaceMap.Interval(layout.Road,(layout.StartDistance+pose.Metres)%layout.Length):-1;
        PlaceDriverCar(ghostCar,pose.Position,pose.Heading,.03f,road,pose.Lift,pose.Pitch,pose.Roll);
    }

    Rect2 ghostBounds;
    void GhostHud()
    {
        if (race.IsPractice || hudHidden || racePaused || inRecovery) return;
        if (!ghostEnabled && (!usingPad || controlsTime<=0 || changingWeather || race.NeedsRecovery || race.StagingCrash)) return;
        float x = Size.X * .5f, y = GtOnboard ? Size.Y*.68f : Size.Y - 210;
        var state=GhostStatus();
        string status=GhostLabel(state);
        string title=usingPad?PadHint(padButtons[4])+"   GHOST":"G   GHOST";
        float reserve=Measure(title,11,bold)+30;
        float width=Math.Clamp(Measure(status,12,bold)+reserve,188,298);
        ghostBounds=new(x-width/2,y-15,width,30);
        if(ghostBounds.Intersects(radioBounds))
        {
            ghostBounds=AboveOverlay(new(Size.X-240-width,y-15,width,30),radioBounds);
        }
        y=ghostBounds.GetCenter().Y;
        Glass(ghostBounds.Position.X,y-15,width,30,.84f,.65f,6);
        Label(title,ghostBounds.Position.X+10,y,11,new Color("72e4ff"),bold);
        Label(status,ghostBounds.End.X-10,y,12,state.Phase!=GhostPhase.Playing ? White :
            GhostDelta<=0 ? GoColor : CoastColor,bold,1,width-reserve);
        Register(ghostBounds,null,GhostHelp(state));
    }
}
