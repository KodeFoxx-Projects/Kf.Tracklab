using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using static System.FormattableString;

namespace TrackLab;
public partial class Studio
{
    // One fixed-step camera run, with an isolated garage, lap history and preferences.
    // The test counts rendered frames, independently of capped simulation time.
    bool tvTest, tvInteractive, savedAutopilot, savedMuted;
    int savedBroadcast;
    RunPlan savedPlan;
    readonly List<ulong> tvAll=new(3800);
    string tvRate="Starting TV cameras…";

    // A short in-game benchmark uses the actual scene. Do not read or write
    // records, line memory or garage settings during this diagnostic.
    void StartTVPass()
    {
        if(!home || tvTest || benchmarking) return;
        if(!track.Closed || layout.Intersects || layout.Pit.Length<2 ||
           !Vehicle.CanLaunch(layout,carClass,RunPlan.Push,BenchmarkTyre,SurfaceWater[tvConditions]))
        {
            Notify("Open a driveable circuit before running the TV test.");
            return;
        }
        savedAutopilot=autopilot; savedPlan=program;
        savedMuted=muted; savedBroadcast=broadcast;
        tvInteractive=tvTest=true;
        tvSeconds=30;
        tvBox=tvIncident=false;
        tvPrevious=tvStart=tvWindow=0;
        tvTotal=tvFrame=tvSlow=tvCuts=0;
        tvAll.Clear(); tvIntervals.Clear();
        measuredShot=TvShot.None;
        renderCpu=renderGpu=0;
        tvRate="Starting TV cameras…";
        benchmarkSize=GetWindow().Size;
        EnterStudio();
        StartTVPassCore(false,broadcast);
    }
    void StopTVPass(bool cancelled)
    {
        if(!tvInteractive) { BeginShutdown(); return; }
        RenderingServer.ViewportSetMeasureRenderTime(GetViewport().GetViewportRid(),false);
        EndSession();
        tvInteractive=tvTest=false;
        muted=savedMuted; program=savedPlan; autopilot=savedAutopilot;
        SetBroadcast(savedBroadcast);
        Welcome();
        tvAll.Sort();
        if(cancelled || tvAll.Count==0)
            FinishBenchmark(0,0,0);
        else
        {
            float fps=1e6f*tvAll.Count/(tvPrevious-tvStart);
            FinishBenchmark(fps,tvAll[(95*tvAll.Count-1)/100]*.001f,tvAll.Count(v=>v>=50000));
            resultLabel=$"TV · {Conditions[tvConditions]}   /   "+resultLabel;
        }
        targets.Clear();
    }
    void DrawTVPass()
    {
        float x=Size.X/2-250,y=Size.Y-102;
        Glass(x,y,500,78,.94f,.82f);
        Label($"TV   /   {CarNames[ClassId]}   /   {Conditions[tvConditions]}",x+18,y+20,16,White,bold);
        Label(tvRate,x+18,y+48,14,White,medium);
        Button(new(x+363,y+14,120,43),usingPad?"Cancel   B":"Cancel   Esc",()=>StopTVPass(true));
        float duration=tvStart==0?0:(tvPrevious-tvStart)*.000001f;
        Box(new(x+16,y+67,468*Math.Clamp(duration/tvSeconds,0,1),3),High);
    }
    int tvSeconds, tvFrame, tvCuts, tvConditions;
    TyreCompound BenchmarkTyre=>SuggestedAt(SurfaceWater[tvConditions],RunPlan.Push);
    ulong tvStart, tvPrevious, tvWindow;
    readonly List<ulong> tvIntervals=new(1400);
    TvShot measuredShot;
    int tvSlow, tvTotal;
    double renderCpu, renderGpu;
    bool tvIncident, tvBox;
    long treeBytes, treeWrites;
    void BeginTVTest(string[] args)
    {
        if(DisplayServer.GetName()=="headless") throw new InvalidOperationException("TV tests require a real display");
        int Opt(string k,int def,int max) => int.TryParse(args.FirstOrDefault(x=>x.StartsWith(k+"="))?.Split('=')[1],out int v) ? Math.Clamp(v,0,max):def;
        tvSeconds=Math.Max(10,Opt("--seconds",40,3600));
        carClass=(CarClass)Opt("--car",0,2);
        Switch(examples[Opt("--track",5,examples.Length-1)].Copy());
        tvConditions=Opt("--rain",0,Conditions.Length-1);
        edgeMode=Opt("--msaa",-1,8) switch { 0=>1, 2=>2, 4=>3, 8=>4, _=>0 };
        SetQuality(Opt("--quality",2,QualityNames.Length-1));
        if(args.Contains("--no-focus")) useFocus=false;
        if(args.Contains("--no-shadows")) useShadows=false;
        if(args.Contains("--no-flare")) useFlares=false;
        focusReference=args.Contains("--reference");
        RefreshDisplay();
        StartTVPassCore(args.Contains("--outlap"),Opt("--filter",1,3));
        tvIncident=args.Contains("--tow");
        tvBox=args.Contains("--box");
        if(tvIncident && !introProbe) WarmCarrier(model.Transform);
    }
    void StartTVPassCore(bool outLap,int filter)
    {
        program=RunPlan.Push;
        autopilot=true;
        muted=true;
        StartSession();
        if(isolated && (race.Wetness!=SurfaceWater[tvConditions] || rainLevel!=race.Wetness || race.Compound!=SuggestedCompound))
            throw new InvalidOperationException("Benchmark weather and tyre setup disagree");
        SetBroadcast(filter);
        if(!outLap)
        {
            for(int i=0;i<120*690 && race.Lap<1;i++) race.Step(StepTime,0,0,0);
            SyncCapture();
        }
        CameraMode(Chase.Director);
        elapsedAtRefresh=0;
        sound.Silence(true);
        treeWrites=world.TreeUploads; treeBytes=world.TreeUploadBytes;
        RenderingServer.ViewportSetMeasureRenderTime(GetViewport().GetViewportRid(),true);
        var window=GetWindow();
        var pixels=window.Size;
        var scale=window.Scaling3DScale;
        GD.Print($"TV_RENDER renderer={RenderingServer.GetCurrentRenderingMethod()} resolution={(int)(pixels.X*scale)}x{(int)(pixels.Y*scale)} msaa={window.Msaa3D} weather={Conditions[tvConditions]} tyres={race.Compound}");
        GD.Print($"TV_START {BuildInfo.Id} {track.Name} {carClass} {GetWindow().Size} {QualityNames[quality]} scale={GetWindow().Scaling3DScale} focus={useFocus} shadows={useShadows} flares={useFlares} filter={BroadcastNames[broadcast]} duration={tvSeconds}");
        if(!introProbe) GD.Print("TRACKLAB_RUN_LOG="+playtest?.FilePath);
    }

    double elapsedAtRefresh;
    void TickTVTest()
    {
        if(tvInteractive && (!focused || GetWindow().Size!=benchmarkSize || racePaused))
        {
            StopTVPass(true);
            return;
        }
        int f=Engine.GetFramesDrawn();
        if(f==tvFrame) return;
        tvFrame=f;
        ulong now=Time.GetTicksUsec();
        if(tvStart==0)
        {
            EndCarrierWarmup();
            tvPrevious=tvWindow=tvStart=now;
            return;
        }
        ulong dt=now-tvPrevious;
        tvPrevious=now;
        if(dt==0) return;
        tvIntervals.Add(dt);
        if(tvInteractive) tvAll.Add(dt);
        if(dt>=50000) tvSlow++;
        tvTotal++;
        if(tvShot!=measuredShot) { measuredShot=tvShot; tvCuts++; }
        var rid=GetViewport().GetViewportRid();
        renderCpu+=RenderingServer.ViewportGetMeasuredRenderTimeCpu(rid);
        renderGpu+=RenderingServer.ViewportGetMeasuredRenderTimeGpu(rid);
        var elapsed=(now-tvStart)/1000000d;
        if(tvInteractive && elapsed>=elapsedAtRefresh)
        {
            elapsedAtRefresh=elapsed+.25;
            tvRate=Invariant($"{elapsed:F1} / {tvSeconds} s    ·    {tvTotal/elapsed:F1} FPS    ·    {tvShot}");
        }
        if(tvBox && elapsed>=5) { tvBox=false; Box(); }
        if(tvIncident && elapsed>=tvSeconds-20 && !inRecovery)
        {
            tvIncident=false; PauseRace(true); AskCrash(); ConfirmCrash();
            if(racePaused) PauseRace(false);
        }
        if(now-tvWindow>=10_000_000 || elapsed>=tvSeconds)
        {
            tvIntervals.Sort();
            int n=tvIntervals.Count;
            double Quantile(int q)=>tvIntervals[(q*n+99)/100-1]*.001;
            string trees=$" uploads={world.TreeUploads-treeWrites} bytes={world.TreeUploadBytes-treeBytes} trees={world.TreeInstances} taps={(useFocus?FocusTaps:0)} managedMB={GC.GetTotalMemory(false)/(1024*1024)}";
            treeWrites=world.TreeUploads; treeBytes=world.TreeUploadBytes;
            string result=Invariant($"t={elapsed:F1} fps={1e6*n/(now-tvWindow):F1} p95Ms={Quantile(95):F2} p99Ms={Quantile(99):F2} maxMs={tvIntervals[^1]*.001:F1} over50={tvSlow} cpuMs={renderCpu/n:F2} gpuMs={renderGpu/n:F2} cuts={tvCuts} shot={tvShot} lap={race.Lap} kmh={race.Speed*3.6:F0} scale={GetWindow().Scaling3DScale:F2}")+trees;
            if(renderGpu==0) result=result.Replace("gpuMs=0.00","gpuMs=unavailable");
            playtest?.Write("tv-benchmark",result);
            GD.Print("TV_SAMPLE "+result);
            tvWindow=now;
            tvIntervals.Clear();
            tvCuts=tvSlow=0;
            renderCpu=renderGpu=0;
            if(elapsed>=tvSeconds)
            {
                if(introProbe) GD.Print($"First recovery returned to garage={backInPit}");
                GD.Print(Invariant($"TV_DONE avgFps={tvTotal/elapsed:F1}"));
                StopTVPass(false);
            }
        }
    }
}
