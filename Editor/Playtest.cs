using Godot;
using System;
using System.IO;
using System.Runtime.InteropServices;
using static System.FormattableString;

namespace TrackLab;

public partial class Studio
{
    RunLog? playtest;
    readonly FrameTimings frameTimings=new();
    EngineDiagnostics? diagnostics;
    ulong previousFrame, windowStart, longestFrame, lastStall, nextDriverCheck;
    ulong shortestFrame=ulong.MaxValue, lastDip;
    bool frameDip;
    int stableFrames;
    string FrameScene => bootStep!=0?"Startup":loadingVenue!=null?"Loading":circuitFlyover?"Flyover":
        tvTest || benchmarking?"Benchmark":libraryOpen?"ReplayLibrary":playback!=null?"Replay":
        inRecovery?"Recovery":racePaused?"Pause":
        dialog==Dialog.Library?"Library":home?(opening<Reveal?"Intro":"Menu"):view==View.Race?"Driving":"Designer";
    string FrameSettings => $"scene={FrameScene} renderer={device.Method} api={device.Api} quality={quality} msaa={edgeMode} limit={renderLimit}";
    int windowFrames, slowFrames, markerCount;
    readonly int[] intervalHistogram=new int[501];
    int PercentileMs(int n)
    {
        int wanted=(n*windowFrames+99)/100;
        for(int ms=0;ms<intervalHistogram.Length;ms++)
            if((wanted-=intervalHistogram[ms])<=0) return ms;
        return intervalHistogram.Length-1;
    }
    int recordedGates;
    bool tyresHot, correcting;
    int previousContact;
    readonly ulong[] nextContactLog = new ulong[4];
    string lastPhase = "";
    bool wasValid, focused = true;

    void StartLog(string profile,bool testRun)
    {
        string? reports = testRun ? null : OS.HasFeature("editor") ?
            ProjectSettings.GlobalizePath("res://Builds/Logs/"+BuildInfo.Profile) :
            OperatingSystem.IsWindows() ? Path.Combine(Path.GetDirectoryName(OS.GetExecutablePath())!, "Logs", BuildInfo.Profile) :
            Path.Combine(profile, "Logs", "Sessions");
        playtest = new RunLog(profile,reports,deferSamples:true);
        string gpu = RenderingServer.GetVideoAdapterName();
        if (string.IsNullOrWhiteSpace(gpu)) gpu = DisplayServer.GetName();
        playtest.Write("startup", $"{BuildInfo.Version} ({BuildInfo.Id}) · {OS.GetName()} {OS.GetVersion()} · {RuntimeInformation.ProcessArchitecture} · {gpu} · {GetWindow().Size}");
        diagnostics = new EngineDiagnostics(playtest.Write);
    }

    string DrivingContext() => Invariant($"driver={(race.AutoDrive ? "AI" : "manual")} phase={race.Phase} lap={race.Lap} S{race.Sector} m={race.Progress:F0} km/h={race.Speed*3.6f:F0} gear={race.Gear} surface={race.Surface} tyreC={race.TyreTemp:F0} compound={race.Compound} water={race.TrackWetness:F2} contactWater={race.LocalWetness:F2} rain={race.Rainfall:F2} timeOfDay={race.TimeOfDay} trackC={trackTempC:F1} wear={race.Wear*100:F1}% fuel={race.Fuel*100:F0}% camera={angle} filter={BroadcastNames[broadcast]} speed={multiplier}x paused={racePaused} planKmh={race.TargetSpeed*3.6f:F0} paceAdjust={race.LearnedPace*100:F1}% brake={race.Brake:F2} slip={race.Slip:F2} latG={race.LateralG:F2} longG={race.LongitudinalG:F2} peakG={race.PeakG:F2} tvPan={sound.BroadcastPan:F2} tvPitch={sound.BroadcastPitch:F2} tvGain={sound.BroadcastGain:F2} tvWet={sound.BroadcastWet:F2} tvBrake={sound.BroadcastBrake:F2} flag={race.Flag} damage={race.Damage} misses={race.DriverMistakes} confidence={race.Learned*100:F1}% order={race.Order} warming={race.WarmingTyres} frontC={race.FrontTyreTemp:F1} rearC={race.RearTyreTemp:F1} grip={race.TyreGripFactor:F3}") +
        (race.GamepadDriving && !race.AutoDrive ? Invariant($" padBrake={race.AppliedBrake:F2} padGas={race.AppliedThrottle:F2} abs={race.BrakeLimited} tc={race.TractionLimited}") : "") +
        (carClass==CarClass.Truck ? Invariant($" brakeC={race.BrakeTemperature:F1} sprayL={race.SprayWater:F2} spraying={race.Spraying} brakeEfficiency={race.BrakeEfficiency:F3}") : "") +
        (angle==Chase.Director ? Invariant($" shot={tvShot} shotAge={tvAge:F1}") : "");

    string RunContext() => view == View.Race ? DrivingContext() :
        $"{(home ? (opening < Reveal ? "intro" : "menu") : view.ToString())} · {dialog} · {track.Name} · points={track.Points.Count} · tool={mode} · selected={selected+1}";

    void LogDesign(string message) => playtest?.Write("design", message);

    void Bookmark(bool reveal)
    {
        if (playtest?.FilePath is not string file || playtest.Failed) Notify("Playtest log unavailable");
        else if (reveal)
        {
            if (OS.ShellShowInFileManager(playtest.ReportPath ?? file) != Error.Ok) Notify("Could not open the logs folder");
        }
        else
        {
            string contact=view==View.Race ? " · "+ContactContext(race.Tyres) : "";
            bool saved=playtest.TryMark($"#{++markerCount} · {RunContext()}{contact}");
            Notify(saved ? $"Moment {markerCount} marked in this playtest" : "Moment in live history only. Log full or unavailable.");
        }
    }

    // Sample wall time, independent of the physics multiplier and Godot's capped delta.
    // Avoid formatting strings, allocating collections or touching storage per frame.
    void ObserveFrames(ulong? measuredAt=null)
    {
        if (playtest == null || !focused)
        {
            ResetFrameWindow();
            return;
        }
        ulong now = measuredAt ?? Time.GetTicksMsec();
        if (previousFrame == 0) { previousFrame = windowStart = now; return; }
        ulong elapsed = now - previousFrame;
        previousFrame = now;
        longestFrame = Math.Max(longestFrame,elapsed);
        shortestFrame = Math.Min(shortestFrame,Math.Max(1,elapsed));
        ++windowFrames;
        ++intervalHistogram[(int)Math.Min(500UL,elapsed)];
        if (elapsed >= 50) ++slowFrames;
        if(elapsed>=50 && !frameDip && (lastDip==0 || now-lastDip>=3000))
        {
            frameDip=true;
            lastDip=now;
            playtest.Write("fps-dip",$"frameMs={elapsed} {FrameSettings}");
        }
        if(frameDip)
        {
            stableFrames=elapsed<=Math.Ceiling(1000d/FrameGoal)+1?stableFrames+1:0;
            if(stableFrames>=FrameGoal/2)
            {
                playtest.Write("fps-recovery",$"afterMs={now-lastDip} {FrameSettings}");
                frameDip=false;
                stableFrames=0;
            }
        }
        // A cut can follow another in under a second. Report both frames
        // during real-time playback, retaining the usual throttle elsewhere.
        bool liveFilm=home && opening<Reveal && warmupFrames==0 && !fixedFilmClock;
        if (elapsed >= 150 && (liveFilm || lastStall == 0 || now - lastStall >= 3000))
        {
            lastStall=now;
            playtest.Write("stall", $"Frame {elapsed} ms · {FrameSettings} · {(bootStep==0?RunContext():"Startup")}");
        }
        if (now-windowStart < 10000) return;
        playtest.Write("sample", Invariant($"fps={1000.0*windowFrames/(now-windowStart):F1} minFps={1000d/Math.Max(1,longestFrame):F1} maxFps={1000d/shortestFrame:F1} p95Ms={PercentileMs(95)} p99Ms={PercentileMs(99)} maxFrameMs={longestFrame} framesOver50ms={slowFrames} · {FrameSettings} · {(bootStep==0?RunContext():"Startup")}"));
        ResetFrameWindow();
    }

    void ResetFrameWindow()
    {
        if(windowFrames>0) Array.Clear(intervalHistogram);
        previousFrame = longestFrame = 0;
        shortestFrame=ulong.MaxValue;
        windowFrames = slowFrames = 0;
    }

    void LogStint()
    {
        previousContact=recordedGates=0;
        tyresHot=correcting=false;
        Array.Clear(nextContactLog);
        lastPhase = race.Phase;
        wasValid = race.LapValid;
        nextDriverCheck = Time.GetTicksMsec()+15000;
        ResetFrameWindow();
        string id = Path.GetFileNameWithoutExtension(timingFile);
        playtest?.Write("session", Invariant($"{track.Name} · {carClass} · model {Variant+1} · livery {Pattern+1} · {PlanNames[(int)program]} · {(race.AutoDrive?"AI":"manual")} · {layout.Length:F0} m · width={track.Width:F1} m · layout={id} · {BroadcastNames[broadcast]} · driverVoice={RadioNames[DriverSpeaker]} engineerVoice={RadioNames[EngineerSpeaker]} tyres={race.Compound} water={race.Wetness:F2} teamVoice={teamVoice} raceMusic={raceMusic}"));
    }

    void RecordSplit()
    {
        recordedGates=race.SplitCount;
        int i=(race.Sector+1)%3;
        int lap=i==2?race.Lap-1:race.Lap;
        bool mixed=mixedWeatherSector;
        mixedWeatherSector=false;
        timingResults[i+1]=VisibleResult(race.LatestStatus[i],GateResult(i+1,race.LatestSectors[i],owners),
            mixed || changingWeather || practice!=null);
        if(practice==null)
            sessionTimes.Split(i,race.LatestSectors[i],!mixed && race.LatestStatus[i] is not (SplitStatus.Partial or SplitStatus.Empty),
                i==2 ? race.LastCrossingFlying : race.FlyingLap);
        if(!mixed) ReportTime(i);
        if(i==2) playtest?.Write("preparation",Invariant($"line lap={lap} tyreC={race.TyreTemp:F1} weaveS={race.WeaveSeconds:F2} peakM={race.PeakWeaveMetres:F2} status={race.TyreReadiness}"));
        string split=mixed?"partial · weather change":$"{TimeLabel(race.LatestSectors[i])} · "+
            (changingWeather?"weather practice · untimed":race.LatestStatus[i].ToString());
        playtest?.Write("sector", $"Lap {lap} · S{i+1} · {split} · driver={(race.AutoDrive?"AI":"manual")}");
    }

    void ObserveTyres(TyreContact tyres)
    {
        if(correcting!=race.CorrectingLine)
        {
            correcting=race.CorrectingLine;
            playtest?.Write("coaching",(correcting?$"Line correction · advice={race.Correction}":"Line settled")+" · "+DrivingContext());
        }
        if (tyresHot!=race.ManagingHeat)
        {
            tyresHot=race.ManagingHeat;
            if(!race.PitRequested) TyreReport(tyresHot);
            playtest?.Write("heat",(tyresHot?"Hot tyres · ":"Tyres cooled · ")+DrivingContext());
        }
        // Capture brief wheel strikes between the 10-second samples. Debounce each
        // material independently so sustained slip cannot hide a gravel transition.
        int mask=tyres.Speed<.45f?0:(tyres.Kerb>0?1:0)|(tyres.Grass>0?2:0)|
            (tyres.Gravel>0?4:0)|(tyres.Scrub>=.24f?8:0);
        int rising=mask & ~previousContact;
        previousContact=mask;
        if (rising==0) return;
        ulong now=Time.GetTicksMsec();
        bool record=false;
        for(int i=0;i<4;i++)
            if((rising & (1<<i))!=0 && now>=nextContactLog[i]) { nextContactLog[i]=now+650; record=true; }
        if(!record) return;
        playtest?.Write("tyres",Invariant($"km/h={tyres.Speed*3.6f:F0} m={race.Progress:F0} {ContactContext(tyres)} lap={race.Lap} driver={(race.AutoDrive?"AI":"manual")}"));
    }

    string ContactContext(TyreContact tyres)
    {
        var gain=muted||racePaused?default:sound.Gains;
        return Invariant($"kerb={tyres.Kerb:F2} grass={tyres.Grass:F2} gravel={tyres.Gravel:F2} scrub={tyres.Scrub:F2} mix={gain.Kerb:F2}/{gain.Grass:F2}/{gain.Gravel:F2}/{gain.Scrub:F2} muted={muted}");
    }

    void ObserveStint(int previous)
    {
        if (race.Lap > previous)
        {
            string result = changingWeather ? "weather practice · untimed" :
                previous == 0 ? "out lap" : previous == 1 && !race.LastCrossingFlying ? "warm-up" :
                !race.LastCrossingTimed ? "untimed" :
                $"valid · {TimeLabel(race.LastLap)} · splits {TimeLabel(race.LastSectors[0])} / {TimeLabel(race.LastSectors[1])} / {TimeLabel(race.LastSectors[2])}";
            if(!changingWeather) result+=$" · best {TimeLabel(race.BestLap)}";
            playtest?.Write("lap", $"Lap {previous} · {result} · coverage {race.Learned*100:F0}% · average pace adjustment {race.LearnedPace*100:+0.0;-0.0;0.0}%");
        }
        if (race.Phase != lastPhase)
        {
            lastPhase = race.Phase;
            playtest?.Write(lastPhase is "OUT LAP" or "IN LAP" or "SERVICE" ? "pit" : "event", DrivingContext());
        }
        if (wasValid && !race.LapValid && race.FlyingLap && !race.PitRequested)
            playtest?.Write("event", "Lap invalidated · " + DrivingContext());
        wasValid = race.LapValid;
        ulong now = Time.GetTicksMsec();
        if (!race.AutoDrive || race.Speed > 1 || race.Phase is "PIT BOX" or "SERVICE")
            nextDriverCheck = now + 15000;
        if (now >= nextDriverCheck)
        {
            playtest?.Write("warning", "Check stationary AI · " + DrivingContext());
            nextDriverCheck = now + 30000;
        }
    }
}
