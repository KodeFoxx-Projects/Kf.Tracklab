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

    static bool TuneMet(PassStats sample,int goal)=>float.IsFinite(sample.Fps) &&
        sample.Fps>=goal && MeetsFrameBudget(sample.P95,goal);

    static int TunePick(List<PassStats> samples,int goal)
    {
        // If no preset fits, rank the weaker of throughput and frame pacing.
        // A small noisy gain alone should never cost the player visual detail.
        static float Score(PassStats s)=>s.P95>0 && float.IsFinite(s.Fps) && float.IsFinite(s.P95)
            ? Math.Min(s.Fps,1000f/s.P95) : 0;
        int best=0;
        for(int i=0;i<samples.Count;i++)
        {
            if(TuneMet(samples[i],goal)) return i;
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
        playtest?.Write("auto-tune",FormattableString.Invariant(
            $"pass={run.Samples.Count} quality={quality} limit={renderLimit} msaa={edgeMode} shadows={useShadows} focus={useFocus} flares={useFlares} drops={useLensDrops} economy={economyScenery} fps={stats.Fps:F2} p95Ms={stats.P95:F2} over50={stats.Slow} target={FrameGoal}"));
        if(TuneMet(stats,FrameGoal) || run.Samples.Count==run.Profiles.Count) return false;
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
        run.Pick=TunePick(run.Samples,FrameGoal);
        run.Elapsed=Time.GetTicksUsec()-benchmarkStarted;
        lastTune=run;
        playtest?.Write("auto-tune",FormattableString.Invariant(
            $"tested={run.Samples.Count} recommended={run.Pick+1} elapsedMs={run.Elapsed/1000} restored=true"));
    }

    bool TuneCurrent(TuneRun run)=>CurrentTune==run.Profiles[run.Applied?run.Pick:0] &&
        (run.Applied || run.Size==GetWindow().Size);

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
        Label($"Target   {FrameGoal} FPS   /   {1000f/FrameGoal:F1} ms",x,y+121,21,Text,bold);
        Label("95% of frames rendered in the P95 time or less.",x,y+148,14,Dim);
        Button(new(right-206,y+132,206,30),FitLabel("GPU & FPS  ·  "+device.Name,bold,14,190),()=>GraphicsPage(DevicePage),hint:device.Summary);
        Label("TESTED SETUP",x+10,y+182,12,Dim,bold);
        Label("AVERAGE",right-181,y+182,12,Dim,bold,1);
        Label("P95",right-89,y+182,12,Dim,bold,1);
        Label("GOAL",right-10,y+182,12,Dim,bold,1);
        for(int i=0;i<run.Samples.Count;i++)
        {
            var profile=run.Profiles[i];
            var stats=run.Samples[i];
            bool hit=TuneMet(stats,FrameGoal);
            float row=y+213+i*38;
            if(i==run.Pick) Box(new(x,row-17,580,34),Active,6);
            string label=i==0?"Your setup":profile.Limit+"p limit";
            Label($"{label}   /   {QualityNames[profile.Quality]}",x+10,row,15,Text,bold);
            Label($"{MathF.Floor(stats.Fps*10)/10:F1} FPS",right-181,row,14,Text,bold,1);
            Label($"{stats.P95:F1} ms",right-89,row,14,Text,medium,1);
            Label(hit?"Met":"Missed",right-10,row,13,hit?Text:Warning,bold,1);
        }
        if(run.Shortened) Label("Time limit reached. Only complete passes count.",x,y+291,14,Dim);
        var best=run.Profiles[run.Pick];
        bool met=TuneMet(run.Samples[run.Pick],FrameGoal);
        if(run.Samples.Count==1 && met)
            Label("No further tests needed at this resolution.",x+10,y+251,14,Dim);
        string title=run.Pick==0?"Keep your setup":run.Applied?"Applied":"Recommended";
        if(run.Pick!=0) title+=$"   /   {QualityNames[best.Quality]}   ·   {best.Limit}p limit";
        Label(title,x,y+336,20,Text,bold,0,580);
        if(run.Pick==0)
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
        Label(!TuneCurrent(run)?"Settings or size changed. Test again.":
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
        UseTune(lastTune!);
        Check(CurrentTune!=original && System.IO.File.ReadAllText(configPath)!=preferences,"apply");
        UseTune(lastTune!);
        Check(CurrentTune==original && System.IO.File.ReadAllText(configPath)==preferences,"restore");
        lastTune=null;
        GraphicsPage(0);
        if(DisplayServer.GetName()!="headless")
        {
            await capture("Tune-Settings");
            // Some test hosts start a window in the background. Exercise the
            // render path there without requesting keyboard focus from the OS.
            if(!focused)
            {
                GD.Print("Auto tune smoke window started in the background. Functional check only.");
                focused=true;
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
        }
        GD.Print("Auto tune probe passed");
    }
}
