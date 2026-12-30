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
    // Keep the live JSONL rows. A slow console or Godot log can block
    // GD.Print for hundreds of milliseconds and skew the next interval.
    // The CLI pass is capped at one hour (at most 360 ten-second rows).
    readonly List<string> tvConsole=new(8);
    void FlushTVSamples()
    {
        if(tvConsole.Count==0) return;
        GD.Print(string.Join("\n",tvConsole));
        tvConsole.Clear();
    }

    string tvRate="Warming up…";
    bool driveTest, compareRain;
    int chosenWeather;
    ulong driveWarmup;
    int recentFrames;
    double passGpuTime;
    int passGpuSamples;
    readonly record struct PassStats(double Fps,float P95,int Slow,float GpuMs,float SyncHz=0);
    PassStats pendingDry;
    GraphicsDevice? pendingDryDevice;
    double recentStart;
    const int HeavyRainIndex=3;
    int PassWeather=>compareRain ? (tvConditions==0?1:2) : 0;

    // A short in-game benchmark uses the actual scene. Do not read or write
    // records, line memory or garage settings during this diagnostic.
    void StartTVPass()=>StartTrackPass(false,false);
    void StartTrackPass(bool chase,bool paired,bool tune=false)
    {
        if(!home || tvTest || benchmarking) return;
        benchmarkStarted=Time.GetTicksUsec();
        bool CanRun(int index)=>Vehicle.CanLaunch(layout,carClass,RunPlan.Push,
            SuggestedAt(SurfaceWater[index],RunPlan.Push),SurfaceWater[index]);
        if(!track.Closed || layout.Intersects || layout.Pit.Length<2 ||
           !(paired?CanRun(0) && CanRun(HeavyRainIndex):CanRun(tune?HeavyRainIndex:tvConditions)))
        {
            Notify("Open a driveable circuit before running the benchmark.");
            return;
        }
        savedAutopilot=autopilot; savedPlan=program;
        savedMuted=muted; savedBroadcast=broadcast;
        chosenWeather=tvConditions;
        compareRain=paired;
        driveTest=chase;
        if(paired) tvConditions=0;
        if(tune)
        {
            activeTune=new TuneRun(CurrentTune,GetWindow().Size,LapRecords.Key(track,layout,carClass));
            tvConditions=HeavyRainIndex;
        }
        tvInteractive=tvTest=true;
        tvSeconds=tune?TuneSeconds:paired?15:30;
        benchmarkSize=GetWindow().Size;
        EnterStudio();
        BeginMeasuredPass();
    }

    void BeginMeasuredPass()
    {
        tvBox=tvIncident=false;
        tvPrevious=tvStart=tvWindow=driveWarmup=0;
        tvTotal=tvFrame=tvSlow=tvCuts=recentFrames=0;
        recentStart=passGpuTime=0;
        passGpuSamples=0;
        tvAll.Clear(); tvIntervals.Clear();
        measuredShot=TvShot.None;
        renderCpu=renderGpu=0;
        tvRate="Warming up…";
        targets.Clear();
        StartTVPassCore(false,savedBroadcast);
    }

    void StopTVPass(bool cancelled)
    {
        EndTVTracking();
        FlushTVSamples();
        if(!tvInteractive) { BeginShutdown(); return; }
        bool timedOut=BenchmarkExpired;
        cancelled|=timedOut;
        RenderingServer.ViewportSetMeasureRenderTime(GetViewport().GetViewportRid(),false);
        EndSession();
        bool tuning=activeTune!=null;
        if(!cancelled && tvAll.Count>0)
        {
            tvAll.Sort();
            double fps=MeasuredFps(tvAll.Count,tvPrevious-tvStart);
            var stats=new PassStats(fps,FrameMilliseconds(tvAll[(95*tvAll.Count-1)/100]),tvAll.Count(v=>v>=50000),
                passGpuSamples==0?0:(float)(passGpuTime/passGpuSamples),BenchmarkSyncHz());
            if(tuning)
            {
                if(ContinueTune(stats)) return;
            }
            else if(PassWeather==1)
            {
                // Commit both rows together. Cancelling during rain preserves the previous comparison.
                pendingDry=stats;
                pendingDryDevice=device;
                tvConditions=HeavyRainIndex;
                BeginMeasuredPass();
                return;
            }
            else
            {
                if(PassWeather==2) RecordBenchmark(pendingDry,"Chase · "+Conditions[0],tvSeconds,pendingDryDevice);
                RecordBenchmark(stats,(driveTest?"Chase":"TV")+" · "+Conditions[tvConditions],tvSeconds);
            }
        }
        else playtest?.Write("benchmark","Cancelled");
        if(tuning) EndTune(cancelled || tvAll.Count==0);
        tvInteractive=tvTest=driveTest=compareRain=false;
        tvConditions=chosenWeather;
        muted=savedMuted; program=savedPlan; autopilot=savedAutopilot;
        SetBroadcast(savedBroadcast);
        Welcome();
        Open(Dialog.Graphics);
        if(tuning && !cancelled && tvAll.Count>0) GraphicsPage(TuneResultsPage);
        if(timedOut) Notify("Benchmark stopped at the time limit. Settings restored.");
        targets.Clear();
    }

    void DrawTVPass()
    {
        const float width=630;
        float x=(Size.X-width)/2,y=Size.Y-102;
        Glass(x,y,width,78,.94f,.82f);
        string mode=activeTune!=null?$"Auto tune {activeTune.Samples.Count+1}/{activeTune.Profiles.Count}":
            compareRain?$"{PassWeather} / 2":driveTest?"Chase":"TV";
        Label($"{mode}   ·   {CarNames[ClassId]}   ·   {Conditions[tvConditions]}   ·   {race.Speed*3.6:F0} km/h",
            x+18,y+20,16,White,bold,0,width-170);
        Label(tvRate,x+18,y+48,14,White,medium,0,width-170);
        Button(new(x+width-138,y+14,120,43),usingPad?"Cancel   B":"Cancel   Esc",()=>StopTVPass(true));
        float duration=tvStart==0?0:(tvPrevious-tvStart)*.000001f;
        Box(new(x+16,y+67,(width-32)*Math.Clamp(duration/tvSeconds,0,1),3),High);
    }
    int tvSeconds, tvFrame, tvCuts, tvConditions;
    TyreCompound BenchmarkTyre=>SuggestedAt(SurfaceWater[tvConditions],RunPlan.Push);
    ulong tvStart, tvPrevious, tvWindow;
    readonly List<ulong> tvIntervals=new(1400);
    TvShot measuredShot;
    int measuredCutSerial;
    bool CountCameraChange()
    {
        if(measuredCutSerial==tvCutNumber && measuredShot==tvShot) return false;
        measuredShot=tvShot;
        measuredCutSerial=tvCutNumber;
        return true;
    }
    int tvSlow, tvTotal;
    double renderCpu, renderGpu;
    bool tvIncident, tvBox;
    // Keep diagnostics off the normal driving path. Snapshot cumulative
    // counters at the timed boundary, after any loading and warm-up draws.
    readonly record struct TVCounters(long Uploads,long Bytes,long Groundings,int Gen0,int Gen1,int Gen2)
    {
        public static TVCounters Read(CircuitWorld scene)=>new(scene.TreeUploads,scene.TreeUploadBytes,
            scene.TreeGroundings,GC.CollectionCount(0),GC.CollectionCount(1),GC.CollectionCount(2));
        public static TVCounters operator -(TVCounters a,TVCounters b)=>new(
            a.Uploads-b.Uploads,a.Bytes-b.Bytes,a.Groundings-b.Groundings,
            a.Gen0-b.Gen0,a.Gen1-b.Gen1,a.Gen2-b.Gen2);
        public string Describe()=>Invariant($"uploads={Uploads} bytes={Bytes} groundings={Groundings} gc0={Gen0} gc1={Gen1} gc2={Gen2}");
    }

    readonly record struct SlowTVFrame(ulong Elapsed,ulong Duration,float Metres,int Lap,TvShot Shot,
        bool Cut,int Taps,double Cpu,double Gpu,TVCounters Delta,Chase Camera,int Recovery)
    {
        public string Describe()
        {
            string gpu=Gpu>0?Invariant($"{Gpu:F2}"):"unavailable";
            return Invariant($"t={Elapsed*.000001:F3} frameMs={Duration*.001:F3} lap={Lap} m={Metres:F1} shot={Shot} cut={Cut} taps={Taps} cpuMs={Cpu:F2} gpuMs={gpu} ")+Delta.Describe()+
                Invariant($" camera={Camera} recoveryShot={Recovery}");
        }
    }

    // Retain the first eight slow frames as values. Formatting and logging
    // happen after the timer stops, even in a long, overloaded session.
    readonly SlowTVFrame[] slowTVFrames=new SlowTVFrame[8];
    SlowTVFrame peakFrame,firstRear;
    TvShot venueDrawShot;
    readonly record struct TVEffect(int Frame,int Count,SlowTVFrame Sample);
    TVEffect firstLens,firstSpray,firstGlint,firstYellow;
    bool tvWarmWet,tvWarmGlint,glintBeforeTiming;
    TVRenderStats? tvRenderStats;

    // CLI only. Sample the last completed draw. Event timings cover that
    // entire frame, including work unrelated to the upload or camera cut.
    sealed class TVRenderStats(bool switchCameras)
    {
        int drawSamples,videoSamples,uploadFrames,switches,slowSwitches;
        long draws,peakDraws,peakVideo;
        ulong uploadMax,cutMax,switchMax;
        bool pendingSwitch;

        public void Sample(ulong dt,bool cut,bool uploaded)
        {
            long calls=(long)RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame);
            long video=(long)RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.VideoMemUsed);
            if(calls>0) { drawSamples++; draws+=calls; peakDraws=Math.Max(peakDraws,calls); }
            if(video>0) { videoSamples++; peakVideo=Math.Max(peakVideo,video); }
            if(uploaded) { uploadFrames++; uploadMax=Math.Max(uploadMax,dt); }
            if(cut) cutMax=Math.Max(cutMax,dt);
            if(!pendingSwitch) return;
            pendingSwitch=false;
            switches++;
            switchMax=Math.Max(switchMax,dt);
            if(dt>=50_000) slowSwitches++;
        }

        public bool SwitchDue(double elapsed)
        {
            if(!switchCameras || switches>=4 || elapsed<2*(switches+1)) return false;
            pendingSwitch=true;
            return true;
        }

        public string Describe()
        {
            string mean=drawSamples==0?"unavailable":Invariant($"{(double)draws/drawSamples:F1}");
            static string Peak(long value)=>value==0?"unavailable":Invariant($"{value}");
            return Invariant($" drawSamples={drawSamples} meanDrawCalls={mean} maxDrawCalls={Peak(peakDraws)} videoSamples={videoSamples} peakVideoBytes={Peak(peakVideo)}")+
                Invariant($" uploadFrames={uploadFrames} uploadMaxMs={uploadMax*.001:F3} cutMaxMs={cutMax*.001:F3}")+
                Invariant($" switchCameras={switchCameras} switches={switches} switchMaxMs={switchMax*.001:F3} switchOver50={slowSwitches}");
        }
    }
    TVCounters tvBaseline,tvWindowCounters,tvLastCounters;
    int tvSlowCount,tvCutCount;
    int ActiveFocusTaps=>focusScreen.Visible?currentFocusTaps:0;
    bool tvTracking,tvResized;
    Vector2I tvOutput;
    ulong tvFocusLost,tvAway;
    ulong tvFirstDraw,tvFocusWait,tvReady;
    bool tvFocusTimedOut,tvPriorFocus,tvStopOnInvalid;
    const ulong FocusSettleUs=100_000, FocusLimitUs=1_800_000;

    // On a fresh CLI launch a drawable window can precede OS activation.
    // Let launch events settle for 100 ms and require two consecutive
    // focused draws. A timeout always yields an unscored diagnostic.
    bool AwaitTVFocus(ulong now,bool hasFocus)
    {
        if(tvFirstDraw==0)
        {
            tvFirstDraw=now;
            venueDrawShot=tvShot;
            if(carrierPreview!=null) firstCarrierDraw=now;
            if(tvWarmWet) lensRain?.Hide();
            if(tvWarmGlint)
            {
                submitted=0;
                EndLensFrame();
            }
        }
        tvFocusWait=now-tvFirstDraw;
        tvFocusTimedOut=tvFocusWait>=FocusLimitUs;
        bool ready=tvPriorFocus && hasFocus && tvFocusWait>=FocusSettleUs;
        tvPriorFocus=hasFocus;
        return !ready && !tvFocusTimedOut;
    }

    void TVFocusOut()
    {
        if(tvFocusLost==0) tvFocusLost=Time.GetTicksUsec();
    }
    void TVFocusIn()
    {
        if(tvFocusLost==0) return;
        tvAway+=Time.GetTicksUsec()-tvFocusLost;
        tvFocusLost=0;
    }
    void TVResize()=>tvResized|=GetWindow().Size!=tvOutput;
    void StartTVTracking(ulong now)
    {
        measuredShot=tvShot;
        measuredCutSerial=tvCutNumber;
        tvBaseline=tvWindowCounters=tvLastCounters=TVCounters.Read(world);
        tvSlowCount=tvCutCount=0;
        peakFrame=firstRear=default;
        var window=GetWindow();
        tvResized=window.Size!=tvOutput;
        tvAway=0;
        tvFocusLost=window.HasFocus()?0:now;
        window.FocusExited+=TVFocusOut;
        window.FocusEntered+=TVFocusIn;
        window.SizeChanged+=TVResize;
        tvTracking=true;
    }
    void EndTVTracking()
    {
        if(!tvTracking) return;
        var window=GetWindow();
        window.FocusExited-=TVFocusOut;
        window.FocusEntered-=TVFocusIn;
        window.SizeChanged-=TVResize;
        tvTracking=false;
    }

    // Keep the frame crossing one second, including a stall that starts
    // inside that window. Summarise only after the timed pass has ended.
    string OpeningFrameStats()
    {
        int count=0;
        ulong elapsed=0;
        while(count<tvAll.Count && elapsed<1_000_000) elapsed+=tvAll[count++];
        var frames=tvAll.GetRange(0,count);
        frames.Sort();
        return Invariant($" firstSecondFrames={count} firstSecondP95Ms={frames[(95*count-1)/100]*.001:F3} firstSecondMaxMs={frames[^1]*.001:F3} firstSecondOver50={frames.Count(t=>t>=50_000)}")+
            Invariant($" firstFrameMs={tvAll[0]*.001:F3}")+
            (tvAll.Count>1 ? Invariant($" secondFrameMs={tvAll[1]*.001:F3}") : "");
    }

    void FinishTVReport(double elapsed)
    {
        void ReportEffect(string name,TVEffect effect)
        {
            if(effect.Frame==0) return;
            string detail=Invariant($"name={name} frame={effect.Frame} count={effect.Count} ")+effect.Sample.Describe();
            playtest?.Write("tv-effect",detail);
            GD.Print("TV_EFFECT "+detail);
        }
        string openingStats=tvInteractive ? "" : OpeningFrameStats();
        tvAll.Sort();
        float p95=FrameMilliseconds(tvAll[(95*tvAll.Count-1)/100]);
        double p99=tvAll[(99*tvAll.Count-1)/100]*.001;
        ulong away=tvAway+(tvFocusLost==0?0:tvPrevious-tvFocusLost);
        var totals=tvLastCounters-tvBaseline;
        for(int i=0;i<Math.Min(tvSlowCount,slowTVFrames.Length);i++)
        {
            string detail=slowTVFrames[i].Describe();
            playtest?.Write("tv-slow",detail);
            GD.Print("TV_SLOW "+detail);
        }
        double fps=MeasuredFps(tvTotal,tvPrevious-tvStart);
        string report=Invariant($"avgFps={fps:F1} p95Ms={p95:F3} targetFps={FrameGoal} meanMet={fps>=FrameGoal} p95Met={MeetsFrameBudget(p95,FrameGoal)}")+
            Invariant($" frames={tvTotal} elapsed={elapsed:F3} p99Ms={p99:F2} maxMs={tvAll[^1]*.001:F1} over50={tvSlowCount} cuts={tvCutCount} resized={tvResized} unfocusedMs={away*.001:F3} valid={!tvResized && away==0 && !tvFocusTimedOut} ")+totals.Describe();
        if(!tvInteractive)
        {
            void ReportFrame(string name,SlowTVFrame sample)
            {
                if(sample.Duration==0) return;
                string detail=$"name={name} "+sample.Describe();
                playtest?.Write("tv-frame",detail);
                GD.Print("TV_FRAME "+detail);
            }
            ReportFrame("peak",peakFrame);
            ReportFrame("firstRear",firstRear);
            ReportEffect("lens",firstLens);
            ReportEffect("spray",firstSpray);
            ReportEffect("glint",firstGlint);
            ReportEffect("yellow",firstYellow);
            report+=Invariant($" coldMs={tvFirstDraw*.001:F3} focusWaitMs={tvFocusWait*.001:F3} focusTimeout={tvFocusTimedOut} warmWet={tvWarmWet} glintBeforeTiming={glintBeforeTiming} warmGlint={tvWarmGlint}")+openingStats;
            report+=Invariant($" venueDrawMs={(tvFirstDraw-tvReady)*.001:F3} venueDrawShot={venueDrawShot}");
            report+=tvRenderStats?.Describe();
        }
        playtest?.Write("tv-summary",report);
        GD.Print("TV_DONE "+report);
    }
    void BeginTVTest(string[] args)
    {
        if(DisplayServer.GetName()=="headless") throw new InvalidOperationException("TV tests require a real display");
        int Opt(string k,int def,int max) => int.TryParse(args.FirstOrDefault(x=>x.StartsWith(k+"="))?.Split('=')[1],out int v) ? Math.Clamp(v,0,max):def;
        tvSeconds=Math.Max(10,Opt("--seconds",40,3600));
        tvStopOnInvalid=args.Contains("--stop-on-invalid");
        bool switches=args.Contains("--switch-cameras") && !introProbe && !args.Contains("--tow");
        if(switches || args.Contains("--render-stats")) tvRenderStats=new(switches);
        driveTest=args.Contains("--chase");
        carClass=(CarClass)Opt("--car",0,Garage.Cars-1);
        var venue=args.FirstOrDefault(x=>x.StartsWith("--venue=",StringComparison.Ordinal))?[8..];
        Circuit[] routes=venue switch
        {
            "snetterton"=>snetterton,
            "kyalami"=>[kyalami],
            "suzuka"=>[suzuka],
            Kestrel.Id=>kestrel,
            Monza.Id=>monza,
            Fiorano.Id=>fiorano,
            Lommel.Id=>lommel,
            BrandsHatch.Id=>brandsHatch,
            Donington.Id=>donington,
            "antwerp"=>city,
            "heathrow"=>airfield,
            null=>examples,
            _=>throw new ArgumentException("Expected --venue=antwerp, heathrow, snetterton, kyalami, suzuka, kestrel-ridge, monza, fiorano, lommel, brands-hatch or donington")
        };
        int route=venue==null?Opt("--track",5,routes.Length-1):Opt("--layout",0,routes.Length-1);
        tvConditions=Opt("--rain",0,Conditions.Length-1);
        edgeMode=Opt("--msaa",-1,8) switch { 0=>1, 2=>2, 4=>3, 8=>4, _=>0 };
        if(args.Contains("--low-power")) SetPowerProfile(true);
        else SetQuality(Opt("--quality",2,QualityNames.Length-1));
        Switch(routes[route].Copy());
        if(args.Contains("--no-focus")) useFocus=false;
        if(args.Contains("--no-shadows")) useShadows=false;
        if(args.Contains("--no-flare")) useFlares=false;
        focusReference=args.Contains("--reference");
        RefreshDisplay();
        StartTVPassCore(args.Contains("--outlap"),Opt("--filter",1,3));
        glintBeforeTiming=shown>0;
        bool compatibility=RenderingServer.GetCurrentRenderingMethod()=="gl_compatibility";
        tvWarmGlint=!introProbe && compatibility && !driveTest && useFlares && !glintBeforeTiming && !args.Contains("--cold-glint");
        if(tvWarmGlint) DrawDarkFlare();
        // Keep the historical cold path unless explicitly requested. Allow
        // the same wet setup comparison after the film as on a direct launch.
        tvWarmWet=compatibility && args.Contains("--warm-wet") && rainLevel>0;
        if(tvWarmWet)
        {
            ShowRain(0,0);
            PrepareWetDraw();
        }
        tvIncident=args.Contains("--tow");
        tvBox=args.Contains("--box");
        if(tvIncident && !introProbe) WarmCarrier(model.Transform);
        // After the intro, wait for a venue draw beyond the last menu frame.
        tvFrame=Engine.GetFramesDrawn();
        tvReady=Time.GetTicksUsec();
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
            for(int i=0;i<120*690 && race.Lap<1;i++)
            {
                if(tvInteractive && i%120==0 && BenchmarkExpired) { StopTVPass(true); return; }
                race.Step(StepTime,0,0,0);
            }
            if(activeTune!=null && (race.Lap<1 || race.Speed<1))
            {
                StopTVPass(true);
                Notify("Auto tune needs a flying lap. Try another circuit.");
                return;
            }
            SyncCapture();
        }
        CameraMode(driveTest?Chase.Chase:Chase.Director);
        // The CLI holds simulation for window activation. Draw the actual
        // lens from the first frame just as a normal session would.
        UpdateLensFlares();
        elapsedAtRefresh=.5;
        sound.Silence(true);
        RenderingServer.ViewportSetMeasureRenderTime(GetViewport().GetViewportRid(),true);
        var window=GetWindow();
        var pixels=tvOutput=window.Size;
        var scale=window.Scaling3DScale;
        GD.Print($"TV_RENDER renderer={RenderingServer.GetCurrentRenderingMethod()} resolution={(int)(pixels.X*scale)}x{(int)(pixels.Y*scale)} msaa={window.Msaa3D} weather={Conditions[tvConditions]} tyres={race.Compound} camera={(driveTest?"chase":"tv")} output={pixels.X}x{pixels.Y} rain={tvConditions} vsync={DisplayServer.WindowGetVsyncMode()}");
        GD.Print($"TV_START {BuildInfo.Id} {track.Name} {carClass} {GetWindow().Size} {QualityNames[quality]} scale={GetWindow().Scaling3DScale} focus={useFocus} shadows={useShadows} flares={useFlares} filter={BroadcastNames[broadcast]} duration={tvSeconds}");
        if(!introProbe) GD.Print("TRACKLAB_RUN_LOG="+playtest?.FilePath);
    }

    double elapsedAtRefresh;
    void RejectTVPass(string reason)
    {
        string report=$"reason={reason} valid=False";
        GD.Print("TV_REJECT "+report);
        playtest?.Write("tv-summary",report);
        StopTVPass(true);
    }

    void TickTVTest()
    {
        if(tvInteractive && (BenchmarkExpired || !focused || GetWindow().Size!=benchmarkSize || racePaused))
        {
            playtest?.Write("benchmark",$"Stop · timeout={BenchmarkExpired} focused={focused} resized={GetWindow().Size!=benchmarkSize} paused={racePaused}");
            StopTVPass(true);
            return;
        }
        // Focus or size can recover between ticks. Only a full CLI
        // diagnostic should continue after a recorded interruption.
        if((tvInteractive || tvStopOnInvalid) && tvTracking && (tvResized || tvFocusLost!=0 || tvAway!=0))
        {
            if(tvInteractive) StopTVPass(true);
            else RejectTVPass(tvResized?"resized":"focusLost");
            return;
        }
        int f=Engine.GetFramesDrawn();
        if(f==tvFrame)
        {
            // A covered window may stop drawing entirely while simulation
            // ticks continue. Do not invent a frame or leave the CLI stuck.
            if(!tvInteractive)
            {
                ulong deadline=tvStart==0 ? (tvFirstDraw==0?tvReady:tvFirstDraw)+FocusLimitUs :
                    tvStart+(ulong)tvSeconds*1_000_000+2_000_000;
                if(Time.GetTicksUsec()>=deadline) RejectTVPass("noDraw");
            }
            return;
        }
        tvFrame=f;
        ulong now=Time.GetTicksUsec();
        if(tvStart==0)
        {
            if(tvInteractive)
            {
                if(driveWarmup==0) driveWarmup=now;
                if(now-driveWarmup<WarmupUs) return;
            }
            else if(AwaitTVFocus(now,GetWindow().HasFocus())) return;
            if(tvStopOnInvalid && tvFocusTimedOut)
            {
                RejectTVPass("focusTimeout");
                return;
            }
            EndCarrierWarmup();
            tvPrevious=tvWindow=tvStart=now;
            StartTVTracking(now);
            return;
        }
        ulong dt=now-tvPrevious;
        tvPrevious=now;
        if(dt==0) return;
        tvIntervals.Add(dt);
        tvAll.Add(dt);
        tvTotal++;
        bool cut=CountCameraChange();
        if(cut) { tvCuts++; tvCutCount++; }
        var rid=GetViewport().GetViewportRid();
        double cpuMs=RenderingServer.ViewportGetMeasuredRenderTimeCpu(rid);
        renderCpu+=cpuMs;
        double gpuMs=RenderingServer.ViewportGetMeasuredRenderTimeGpu(rid);
        renderGpu+=gpuMs;
        var counters=TVCounters.Read(world);
        // TickTVTest runs before the next weather and camera updates. The
        // interval describes the whole frame with the first active instances,
        // including unrelated work. It cannot prove a shader cost or visibility.
        SlowTVFrame Sample()=>new(now-tvStart,dt,race.Progress,race.Lap,tvShot,cut,
            ActiveFocusTaps,cpuMs,gpuMs,counters-tvLastCounters,angle,inRecovery?recoveryShot:-1);
        if(!tvInteractive)
        {
            TVEffect Capture(int count)=>new(tvTotal,count,Sample());
            if(dt>peakFrame.Duration) peakFrame=Sample();
            // A run can open on Rear during setup, before the timed cuts begin.
            if(tvShot==TvShot.Rear && firstRear.Duration==0) firstRear=Sample();
            if(firstLens.Frame==0 && lensRain?.Visible==true)
                firstLens=Capture(lensRain.Multimesh.VisibleInstanceCount);
            if(firstSpray.Frame==0 && spray?.Visible==true)
                firstSpray=Capture(spray.Multimesh.VisibleInstanceCount);
            if(firstGlint.Frame==0 && shown>0) firstGlint=Capture(shown);
            if(firstYellow.Frame==0 && details.WavingCount>0)
                firstYellow=Capture(details.WavingCount);
        }
        if(dt>=50_000)
        {
            if(tvSlowCount<slowTVFrames.Length)
                slowTVFrames[tvSlowCount]=Sample();
            tvSlow++;
            tvSlowCount++;
        }
        tvRenderStats?.Sample(dt,cut,counters.Uploads>tvLastCounters.Uploads);
        tvLastCounters=counters;
        if(tvInteractive && gpuMs>0) { passGpuTime+=gpuMs; passGpuSamples++; }
        var elapsed=(now-tvStart)/1000000d;
        if(elapsed<tvSeconds && tvRenderStats?.SwitchDue(elapsed)==true)
            CameraMode(angle==Chase.Director ? Chase.Chase : Chase.Director);
        if(tvInteractive && elapsed>=elapsedAtRefresh)
        {
            elapsedAtRefresh=elapsed+.5;
            double current=(tvTotal-recentFrames)/(elapsed-recentStart);
            recentStart=elapsed;
            recentFrames=tvTotal;
            string gpu=passGpuSamples>0?Invariant($"   ·   GPU {passGpuTime/passGpuSamples:F2} ms"):"";
            tvRate=Invariant($"{current:F1} FPS   ·   {tvTotal/elapsed:F1} avg{gpu}   ·   {elapsed:F1} / {tvSeconds} s");
        }
        if(tvBox && elapsed>=5) { tvBox=false; Box(); }
        // Leave room for the live AI approach, stop, replay and full tow.
        if(tvIncident && elapsed>=tvSeconds-54 && !inRecovery)
        {
            tvIncident=false; PauseRace(true); AskCrash(); ConfirmCrash();
            if(racePaused) PauseRace(false);
        }
        if(now-tvWindow>=10_000_000 || elapsed>=tvSeconds)
        {
            tvIntervals.Sort();
            int n=tvIntervals.Count;
            double Quantile(int q)=>tvIntervals[(q*n+99)/100-1]*.001;
            string trees=" "+(counters-tvWindowCounters).Describe()+$" trees={world.TreeInstances} taps={ActiveFocusTaps} managedMB={GC.GetTotalMemory(false)/(1024*1024)}";
            tvWindowCounters=counters;
            string result=Invariant($"t={elapsed:F1} fps={1e6*n/(now-tvWindow):F1} p95Ms={Quantile(95):F3} p99Ms={Quantile(99):F2} maxMs={tvIntervals[^1]*.001:F1} over50={tvSlow} cpuMs={renderCpu/n:F2} gpuMs={renderGpu/n:F2} cuts={tvCuts} shot={tvShot} lap={race.Lap} kmh={race.Speed*3.6:F0} scale={GetWindow().Scaling3DScale:F2}")+trees;
            if(renderGpu==0) result=result.Replace("gpuMs=0.00","gpuMs=unavailable");
            playtest?.Write("benchmark-device",device.Summary);
            playtest?.Write("tv-benchmark",result);
            tvConsole.Add("TV_SAMPLE "+result);
            tvWindow=now;
            tvIntervals.Clear();
            tvCuts=tvSlow=0;
            renderCpu=renderGpu=0;
            if(elapsed>=tvSeconds)
            {
                FlushTVSamples();
                if(introProbe) GD.Print($"First recovery returned to garage={backInPit}");
                FinishTVReport(elapsed);
                StopTVPass(false);
            }
        }
    }
}
