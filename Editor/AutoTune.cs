using Godot;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace TrackLab;

public partial class Studio
{
    const int TuneResultsPage=4, TuneSeconds=10;
    readonly record struct TuneProfile(int Quality,int Limit,int Edges,bool Scenery,
        bool Shadows,bool Focus,bool Flares,bool Drops);
    TuneProfile CurrentTune=>new(quality,renderLimit,edgeMode,economyScenery,
        useShadows,useFocus,useFlares,useLensDrops);
    sealed class TuneRun(TuneProfile current,Vector2I size,string circuit)
    {
        public readonly List<TuneProfile> Profiles=TuneProfiles(current);
        public readonly List<PassStats> Samples=new(3);
        public readonly List<GraphicsDevice> Devices=new(3);
        public bool MixedDevices=>Devices.Count>1 && Devices.Exists(d=>d!=Devices[0]);
        public readonly Vector2I Size=size;
        public readonly string Circuit=circuit;
        public int Pick;
        public bool Applied,Shortened;
        public ulong Elapsed;
    }
    TuneRun? activeTune,lastTune;

    static List<TuneProfile> TuneProfiles(TuneProfile current)
    {
        // Never increase the player's quality, render cap or enabled effects.
        // Stop as soon as the least intrusive change meets both targets.
        int Limit(int height)=>current.Limit==0 ? height : Math.Min(current.Limit,height);
        var lighter=current with {Quality=Math.Min(1,current.Quality),Limit=Limit(900),Edges=1,Focus=false};
        var fastest=new TuneProfile(0,Limit(540),1,true,false,false,false,false);
        var profiles=new List<TuneProfile>(3) { current };
        if(lighter!=current) profiles.Add(lighter);
        if(fastest!=lighter) profiles.Add(fastest);
        return profiles;
    }

    static bool TuneMet(PassStats sample,int goal)=>double.IsFinite(sample.Fps) &&
        sample.Fps>=goal && MeetsFrameBudget(sample.P95,goal);

    // At a matching fixed refresh, presentation includes a little scheduling
    // jitter. Keep the strict benchmark verdict independent of this decision.
    static bool DisplayPaced(PassStats sample,int goal)=>
        Math.Abs(sample.SyncHz-goal)<=.15f && Math.Abs(sample.Fps-sample.SyncHz)<=.25f &&
        sample.Slow==0 && sample.P95>0 && sample.P95<=1000f/sample.SyncHz+.25f;

    static int TunePick(List<PassStats> samples,int goal)
    {
        // If no preset fits, rank the weaker of throughput and frame pacing.
        // A small noisy gain alone should never cost the player visual detail.
        static double Score(PassStats s)=>s.P95>0 && double.IsFinite(s.Fps) && float.IsFinite(s.P95)
            ? Math.Min(s.Fps,1000f/s.P95) : 0;
        int best=0;
        for(int i=0;i<samples.Count;i++)
        {
            if(TuneMet(samples[i],goal) || DisplayPaced(samples[i],goal)) return i;
            if(Score(samples[i])>Score(samples[best])*1.05f) best=i;
        }
        return best;
    }

    static bool TimeForTunePass(ulong elapsed) =>
        elapsed<BenchmarkBudgetUs-(TuneSeconds*1_000_000UL+WarmupUs+2_000_000);

    void SetTestProfile(TuneProfile profile)
    {
        if(CurrentTune==profile) return;
        (quality,renderLimit,edgeMode,economyScenery,useShadows,useFocus,useFlares,useLensDrops)=
            (profile.Quality,profile.Limit,profile.Edges,profile.Scenery,
                profile.Shadows,profile.Focus,profile.Flares,profile.Drops);
        if(!useLensDrops || quality==0) lensRain?.Hide();
        RefreshDisplay(); // Trial profiles are never saved.
    }

    void StartAutoTune()=>StartTrackPass(true,false,true);

    bool ContinueTune(PassStats stats)
    {
        playtest?.Write("benchmark-device",device.Summary);
        var run=activeTune!;
        run.Samples.Add(stats);
        run.Devices.Add(device);
        playtest?.Write("auto-tune",FormattableString.Invariant(
            $"pass={run.Samples.Count} quality={quality} limit={renderLimit} msaa={edgeMode} shadows={useShadows} focus={useFocus} flares={useFlares} drops={useLensDrops} economy={economyScenery} fps={stats.Fps:F2} p95Ms={stats.P95:F3} over50={stats.Slow} target={FrameGoal}"));
        if(DisplayPaced(stats,FrameGoal) && !TuneMet(stats,FrameGoal))
            playtest?.Write("auto-tune",FormattableString.Invariant(
                $"displayPaced=true syncHz={stats.SyncHz:F2} strictGoalMet=false"));
        if(run.MixedDevices || TuneMet(stats,FrameGoal) || DisplayPaced(stats,FrameGoal) ||
            run.Samples.Count==run.Profiles.Count) return false;
        if(!TimeForTunePass(Time.GetTicksUsec()-benchmarkStarted))
        {
            run.Shortened=true;
            return false;
        }
        SetTestProfile(run.Profiles[run.Samples.Count]);
        BeginMeasuredPass();
        return true;
    }

    void EndTune(bool cancel)
    {
        var run=activeTune!;
        SetTestProfile(run.Profiles[0]);
        activeTune=null;
        if(cancel) return;
        run.Pick=run.MixedDevices?0:TunePick(run.Samples,FrameGoal);
        run.Elapsed=Time.GetTicksUsec()-benchmarkStarted;
        lastTune=run;
        playtest?.Write("auto-tune",FormattableString.Invariant(
            $"tested={run.Samples.Count} recommended={(run.MixedDevices?0:run.Pick+1)} elapsedMs={run.Elapsed/1000} restored=true"));
    }

    bool TuneCurrent(TuneRun run)=>CurrentTune==run.Profiles[run.Applied?run.Pick:0] &&
        (run.Applied || !run.MixedDevices && run.Devices[0]==device && run.Size==GetWindow().Size);

    void UseTune(TuneRun run)
    {
        if(!TuneCurrent(run) || run.Pick==0 || run!=lastTune) return;
        if(!run.Applied && run.Circuit!=LapRecords.Key(track,layout,carClass))
        {
            Notify("Car or circuit changed. Test again before applying.");
            return;
        }
        run.Applied=!run.Applied;
        SetTestProfile(run.Profiles[run.Applied?run.Pick:0]);
        SavePreferences();
        playtest?.Write("auto-tune",run.Applied?"Applied recommendation":"Restored original settings");
        targets.Clear();
        QueueRedraw();
    }

    void TuneResults(float x,float y,float right,TuneRun run)
    {
        Label("AUTO TUNE",x,y+88,13,High,bold);
        Label($"Heavy rain   ·   Chase   ·   {run.Size.X} × {run.Size.Y}   ·   {run.Elapsed*.000001:F1} s",
            right,y+88,14,Dim,medium,1);
        Label($"Target   {FrameGoal} FPS   /   {FrameBudgetMs(FrameGoal):F3} ms",x,y+121,21,Text,bold);
        Label("95% of frames rendered in the P95 time or less.",x,y+148,14,Dim);
        Label("Choose a setup for GPU details",right,y+148,13,High,medium,1);
        Label("TESTED SETUP",x+10,y+182,12,Dim,bold);
        Label("AVERAGE",right-181,y+182,12,Dim,bold,1);
        Label("P95",right-89,y+182,12,Dim,bold,1);
        Label("GOAL",right-10,y+182,12,Dim,bold,1);
        bool changed=!run.Applied && (run.MixedDevices || run.Devices[0]!=device);
        for(int i=0;i<run.Samples.Count;i++)
        {
            var profile=run.Profiles[i];
            var stats=run.Samples[i];
            bool hit=TuneMet(stats,FrameGoal);
            float row=y+213+i*38;
            if(!changed && i==run.Pick) Box(new(x,row-17,580,34),Active,6);
            string label=i==0?"Your setup":profile.Limit+"p limit";
            int index=i;
            var button=new Rect2(x+4,row-15,265,30);
            Button(button,$"{label}  /  {QualityNames[profile.Quality]}  ·  GPU",
                ()=>ShowResultDevice(run.Devices[index],$"Auto tune {index+1}  ·  {label}  ·  {stats.Fps:F2} FPS",button),
                hint:"Benchmark hardware  ·  "+label);
            Label($"{Math.Floor(stats.Fps*10)/10:F1} FPS",right-181,row,14,Text,bold,1);
            Label($"{stats.P95:F3} ms",right-89,row,14,Text,medium,1);
            Label(hit?"Met":DisplayPaced(stats,FrameGoal)?"VSync":"Missed",right-10,row,13,hit?Text:Warning,bold,1);
        }
        if(run.Shortened) Label("Time limit reached. Only complete passes count.",x,y+291,14,Dim);
        var best=run.Profiles[run.Pick];
        bool met=TuneMet(run.Samples[run.Pick],FrameGoal);
        if(!changed && run.Samples.Count==1 && met)
            Label("No further tests needed at this resolution.",x+10,y+251,14,Dim);
        string title=run.Pick==0?"Keep your setup":run.Applied?"Applied":"Recommended";
        if(run.Pick!=0) title+=$"   /   {QualityNames[best.Quality]}   ·   {best.Limit}p limit";
        Label(changed?"Graphics device or driver changed":title,x,y+336,20,Text,bold,0,580);
        if(changed)
            Label("Run the test again on your current device.",x,y+368,15,Text);
        else if(!met && DisplayPaced(run.Samples[run.Pick],FrameGoal))
        {
            Label("Frame rate matches your display with VSync on.",x,y+368,15,Text);
            Label("The strict frame budget was missed. Retest uncapped to check headroom.",x,y+394,14,Dim);
        }
        else if(run.Pick==0)
        {
            Label(met?"Your current settings met both goals.":"No tested change gave a clear improvement.",x,y+368,15,Text);
            Label(met?"On a busier circuit, retest before turning down anti-aliasing or shadows.":
                "Try a smaller window or reduce the display resolution.",x,y+394,14,Dim);
        }
        else
        {
            Label(best.Quality==0 && !best.Shadows && !best.Flares && !best.Drops && best.Scenery
                ?"Light scenery. MSAA, focus, shadows, flares and lens rain off."
                :"MSAA and cinematic focus off. Other effects keep your settings.",x,y+368,14,Text);
            Label(met?"The highlighted setup met both goals in this run.":
                "Still below target. Try a smaller window or lower display resolution.",x,y+394,14,met?Dim:Warning);
        }
        Label(changed?"Your original settings are still active.":!TuneCurrent(run)?"Settings or size changed. Test again.":
            run.Applied?"Saved. Restore to undo this change.":"Your original settings are still active.",x,y+444,14,Text,bold);
        Button(new(x,y+484,173,46),"Back to graphics",()=>GraphicsPage(0));
        Button(new(x+184,y+484,155,46),"Test again",StartAutoTune);
        if(run.Pick!=0)
            Button(new(x+350,y+484,230,46),run.Applied?"Restore my settings":"Use recommended",
                TuneCurrent(run)?()=>UseTune(run):null,primary:true);
        else Button(new(x+350,y+484,230,46),"Done",GraphicsOptions,primary:true);
    }

    static void VerifyTunePolicy()
    {
        static PassStats Sample(float fps,float p95)=>new(fps,p95,0,0);
        var good=Sample(60,16.666f);
        var synced=new PassStats(59.94f,16.83f,0,7,59.94f);
        if(TuneMet(synced,60) || !DisplayPaced(synced,60) ||
           TunePick([synced,good],60)!=0 || TunePick([synced with {SyncHz=0},good],60)!=1 ||
           DisplayPaced(synced with {Slow=1},60) || DisplayPaced(synced with {SyncHz=120},60) ||
           DisplayPaced(synced with {P95=17.5f},60) || DisplayPaced(synced with {Fps=59},60))
            throw new InvalidOperationException("Auto tune · fixed refresh, headroom and strict reporting");
        var uneven=Sample(80,29);
        var fair=Sample(48,25);
        if(TunePick([uneven,good,Sample(110,10)],60)!=1 || TunePick([uneven,good],30)!=0 ||
           TunePick([fair,Sample(49,24.8f),Sample(58,19)],60)!=2 ||
           TunePick([fair,Sample(49,24.8f)],60)!=0 || TuneMet(Sample(60,0),60) ||
           TuneMet(Sample(59.99f,14),60) || TuneMet(Sample(80,16.668f),60))
            throw new InvalidOperationException("Auto tune · average, pacing and smallest useful reduction");
        var full=new TuneProfile(3,0,4,false,true,true,true,true);
        var choices=TuneProfiles(full);
        if(choices.Count!=3 || choices[0]!=full || choices[1].Limit!=900 || choices[2].Limit!=540 ||
           TuneProfiles(choices[2]).Count!=1 || TuneProfiles(full with {Limit=720})[1].Limit!=720 ||
           BenchmarkBudgetUs>=60_000_000 || TimeForTunePass(BenchmarkBudgetUs) ||
           TimeForTunePass(BenchmarkBudgetUs-TuneSeconds*1_000_000UL-WarmupUs) ||
           !TimeForTunePass(30_000_000))
            throw new InvalidOperationException("Auto tune · bounded workload, settings and clock budget");
    }

    // --smoke --auto-benchmark-probe. Headless checks exercise forced outcomes.
    // A real display additionally runs the same timed path as a player.
    async Task VerifyAutoTune(Func<Task> frame,Func<string,Task> capture)
    {
        static void Check(bool ok,string detail)
        {
            if(!ok) throw new InvalidOperationException("Auto tune · "+detail);
        }
        void Complete(ulong delta)
        {
            tvAll.Add(delta);
            tvStart=10;
            tvPrevious=tvStart+delta;
            StopTVPass(false);
        }
        Check(isolated,"requires a disposable profile");
        VerifyTunePolicy();
        ulong deadline=Time.GetTicksMsec()+5000;
        while(deviceQuery!=null && Time.GetTicksMsec()<deadline) await frame();
        Welcome();
        GraphicsOptions();
        SetPowerProfile(false);
        tvConditions=1;
        var original=CurrentTune;
        var state=(autopilot,program,muted,broadcast,conditions,tvConditions);
        var preferences=System.IO.File.ReadAllText(configPath);
        StartAutoTune();
        Check(tvInteractive && race.AutoDrive && race.Speed>0 && angle==Chase.Chase &&
            race.Compound==TyreCompound.Wet && rainLevel==1 && runId.Length==0,"isolated wet chase");
        Complete(66_667);
        Check(tvInteractive && CurrentTune!=original && System.IO.File.ReadAllText(configPath)==preferences,
            "second pass is temporary");
        StopTVPass(true);
        Check(home && dialog==Dialog.Graphics && CurrentTune==original && lastTune==null &&
            state==(autopilot,program,muted,broadcast,conditions,tvConditions),"cancel restores setup");
        StartAutoTune();
        Complete(66_667);
        Complete(12_000);
        Check(!tvInteractive && lastTune?.Pick==1 && CurrentTune==original &&
            System.IO.File.ReadAllText(configPath)==preferences,"recommend without saving");
        Check(lastTune!.Devices.Count==2 && lastTune.Devices[0]==device && lastTune.Devices[1]==device,
            "device retained with each tune result");
        var measured=device;
        device=measured with { Driver="Other driver" };
        UseTune(lastTune);
        Check(CurrentTune==original && !lastTune.Applied,"no stale recommendation after device switch");
        lastTune.Devices[1]=device;
        device=measured;
        Check(lastTune.MixedDevices && !TuneCurrent(lastTune),"mixed devices cannot be compared");
        lastTune.Devices[1]=measured;
        await frame();
        var hardware=targets.FindAll(t=>t.Hint.StartsWith("Benchmark hardware",StringComparison.Ordinal));
        Check(hardware.Count==2,"GPU details for each tested profile");
        for(int i=0;i<hardware.Count;i++)
        {
            hardware[i].Click!();
            await frame();
            Check(settingsPage==ResultDevicePage && resultDevice==lastTune.Devices[i] &&
                deviceCaption.StartsWith($"Auto tune {i+1} ") && deviceOrigin==TuneResultsPage,
                "GPU details opened from auto tune");
            Check(BackToGraphics() && settingsPage==TuneResultsPage,"return to tune results");
            await frame();
        }
        UseTune(lastTune!);
        Check(CurrentTune!=original && System.IO.File.ReadAllText(configPath)!=preferences,"apply");
        UseTune(lastTune!);
        Check(CurrentTune==original && System.IO.File.ReadAllText(configPath)==preferences,"restore");
        lastTune=null;
        GraphicsPage(0);
        if(DisplayServer.GetName()!="headless")
        {
            await capture("Tune-Settings");
            // The controls above can run in the background. Timing needs focus.
            if(!focused || !GetWindow().HasFocus())
            {
                GD.Print("Auto tune smoke window unfocused. Functional check only. Timed pass skipped.");
                GD.Print("Auto tune probe passed");
                return;
            }
            ulong start=Time.GetTicksUsec();
            StartAutoTune();
            await capture("Tune-Chase");
            while(tvInteractive && Time.GetTicksUsec()-start<60_000_000) await frame();
            Check(!tvTest && lastTune?.Samples.Count>0 && settingsPage==TuneResultsPage &&
                Time.GetTicksUsec()-start<60_000_000 && CurrentTune==original &&
                state==(autopilot,program,muted,broadcast,conditions,tvConditions) &&
                System.IO.File.ReadAllText(configPath)==preferences,"completed within one minute and restored");
            await capture("Tune-Results");
            var details=targets.FindAll(t=>t.Hint.StartsWith("Benchmark hardware",StringComparison.Ordinal));
            Check(details.Count==lastTune!.Samples.Count,"measured device rows");
            details[lastTune.Pick].Click!();
            await frame();
            Check(resultDevice==lastTune.Devices[lastTune.Pick],"recommended device");
            await capture("Tune-GPU");
            Check(BackToGraphics() && settingsPage==TuneResultsPage,"return from recommended device");
        }
        GD.Print("Auto tune probe passed");
    }
}
