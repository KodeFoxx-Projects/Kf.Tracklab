using System;
using Godot;

namespace TrackLab;

public partial class Studio
{
    Circuit? loadingVenue;
    Layout? loadingRoad;
    bool loadingPit,venueSubmitted,skipOnArrival,loadingGuide;
    ulong pitRequestedAt,voiceLoadUs,slowestVoiceUs;
    int voicesLoaded;

    static int? LoadingShotFor(Circuit course)
    {
        if(course.PrivatePreview) return null;
        int shot=Array.FindIndex(LoadingReels,reel=>
            string.Equals(reel.Name,course.VenueName??course.Name,StringComparison.Ordinal));
        return shot>=0?shot:null;
    }

    // A rapid second click on the library can otherwise activate the hidden
    // designer or race button. The first press clears the opaque cover.
    bool DismissVenueCover(InputEvent e)
    {
        if(loadingFade==0 || loadingDestination==null || loadingPit || confirmExit ||
            Time.GetTicksMsec()-loadingFade>=215) return false;
        if(e is not (InputEventMouseButton { Pressed:true } or InputEventScreenTouch { Pressed:true } or
            InputEventKey { Pressed:true,Keycode:Key.Enter or Key.KpEnter or Key.Space or Key.F5 } or
            InputEventJoypadButton { Pressed:true,ButtonIndex:JoyButton.A or JoyButton.Start })) return false;
        StopLoadingVisual();
        QueueRedraw();
        return true;
    }

    void OpenVenueCircuit(Circuit course)
    {
        if(ShowVenueLoad(course,false)) return;
        FinishCircuitChoice(course);
    }

    void FinishCircuitChoice(Circuit course,Layout? road=null)
    {
        bool drive=choosingHotlap;
        choosingHotlap=false;
        Switch(course,road);
        ClearVenue();
        if(drive) PrepareRace();
    }

    // Let the renderer present one real frame before synchronous geometry,
    // telemetry and audio setup. There is no timer or estimated percentage.
    bool ShowVenueLoad(Circuit course,bool pit)
    {
        if(loadingVenue!=null) return true;
        if(isolated && !flyoverProbe || DisplayServer.GetName()=="headless") return false;
        if(pit)
        {
            pitRequestedAt=Time.GetTicksUsec();
            voiceLoadUs=slowestVoiceUs=0;
            voicesLoaded=0;
        }
        loadingVenue=course;
        BeginLoadingAudio();
        loadingPit=pit;
        skipOnArrival=venueSubmitted=false;
        targets.Clear();
        padArea=default;
        if(pit && !course.PrivatePreview)
        {
            StopLoadingVisual();
            loadingGuide=route.Visible;
            route.Hide();
            PrepareOverview();
            PitOverview(0);
        }
        else
        {
            // The editor hasn't built the selected scene yet. Match the
            // full-resolution game footage instead of enlarging a thumbnail.
            BeginLoadingVisual(LoadingShotFor(course));
        }
        loadingRoad=pit?layout:Geometry.Build(course);
        loadingBrief=DescribeCircuit(course,loadingRoad);
        QueueRedraw();
        return true;
    }

    void DrawVenueLoad()
    {
        var course=loadingVenue!;
        DrawLoadOverlay(loadingPit?"Preparing the pit lane":"Building the circuit",0,0,
            loadingBrief?.Title,liveScene:loadingPit && !course.PrivatePreview);
        if(venueSubmitted) return;
        venueSubmitted=true;
        ScheduleVenueLoad();
    }

    void ScheduleVenueLoad()
    {
        // A covered window may never deliver FramePostDraw. ProcessFrame
        // also resumes promptly if the player switches to another app.
        GetTree().Connect(SceneTree.SignalName.ProcessFrame,Callable.From(CompleteVenueLoad),
            (uint)ConnectFlags.OneShot);
    }

    void CompleteVenueLoad()
    {
        var course=loadingVenue;
        // Keep the cover and any early skip until the selected voices are
        // ready. Cached starts and ordinary circuit edits need no extra frame.
        bool voiceFailed=false;
        if(course!=null && loadingPit && !closing && IsInsideTree() && !confirmExit)
        {
            ulong started=Time.GetTicksUsec();
            bool loaded=false;
            try { loaded=sound.PrepareNextVoice(DriverSpeaker,EngineerSpeaker); }
            catch(Exception error)
            {
                playtest?.Write("radio","Voice preparation failed · "+error.GetType().Name);
                Notify("Could not load the radio voices. Check the game files and retry.");
                voiceFailed=true;
            }
            if(loaded)
            {
                ulong elapsed=Time.GetTicksUsec()-started;
                voiceLoadUs+=elapsed;
                slowestVoiceUs=Math.Max(slowestVoiceUs,elapsed);
                voicesLoaded++;
                QueueRedraw();
                ScheduleVenueLoad();
                return;
            }
        }
        var road=loadingRoad;
        loadingRoad=null;
        loadingVenue=null;
        if(course==null || closing || !IsInsideTree()) return;
        if(loadingPit && !course.PrivatePreview) { route.Visible=loadingGuide; world.AerialHaze(0); }
        if(confirmExit || voiceFailed)
        {
            if(loadingPit) RestoreDesignRoad();
            StopLoadingVisual(); UpdateCamera(); QueueRedraw(); return;
        }
        if(loadingPit)
        {
            ulong launch=Time.GetTicksUsec();
            LaunchHotlap();
            ulong elapsed=Time.GetTicksUsec()-launch;
            playtest?.Write("frame-time",FormattableString.Invariant(
                $"pit-load stagedVoices={voicesLoaded} stagedVoiceMs={voiceLoadUs*.001:F2} slowestVoiceMs={slowestVoiceUs*.001:F2} requestToLaunchMs={(launch-pitRequestedAt)*.001:F2} launchMs={elapsed*.001:F2} earlySkip={skipOnArrival}"));
            if(circuitFlyover && skipOnArrival) { FinishCircuitFlyover(true,prepareChase:true); return; }
            if(view!=View.Race) UpdateCamera();
        }
        else
        {
            FinishCircuitChoice(course,road);
        }
        BeginLoadingFade();
    }
}
