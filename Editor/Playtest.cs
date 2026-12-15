using Godot;
using System;
using System.IO;
using System.Runtime.InteropServices;
using static System.FormattableString;

namespace TrackLab;

public partial class Studio
{
    RunLog? playtest;
    EngineDiagnostics? diagnostics;
    ulong previousFrame, windowStart, longestFrame, lastStall, nextDriverCheck;
    int windowFrames, slowFrames, markerCount;
    string lastPhase = "";
    bool wasValid, focused = true;

    void StartLog(string profile)
    {
        playtest = new RunLog(profile);
        string gpu = RenderingServer.GetVideoAdapterName();
        if (string.IsNullOrWhiteSpace(gpu)) gpu = DisplayServer.GetName();
        playtest.Write("startup", $"{BuildInfo.Version} ({BuildInfo.Id}) · {OS.GetName()} {OS.GetVersion()} · {RuntimeInformation.ProcessArchitecture} · {gpu} · {GetWindow().Size}");
        diagnostics = new EngineDiagnostics(playtest.Write);
    }

    string DrivingContext() => Invariant($"driver={(race.AutoDrive ? "AI" : "manual")} phase={race.Phase} lap={race.Lap} S{race.Sector} m={race.Progress:F0} km/h={race.Speed*3.6f:F0} gear={race.Gear} surface={race.Surface} tyreC={race.TyreTemp:F0} wear={race.Wear*100:F1}% fuel={race.Fuel*100:F0}% camera={angle} filter={BroadcastNames[broadcast]} speed={multiplier}x paused={racePaused}");

    string RunContext() => view == View.Race ? DrivingContext() :
        $"{(home ? (opening < Reveal ? "intro" : "menu") : view.ToString())} · {dialog} · {track.Name} · points={track.Points.Count} · tool={mode} · selected={selected+1}";

    void Bookmark(bool reveal)
    {
        if (playtest?.FilePath is not string file) Notify("Playtest log unavailable");
        else if (reveal)
        {
            if (OS.ShellShowInFileManager(file) != Error.Ok) Notify("Could not open the logs folder");
        }
        else
        {
            playtest.Write("marker", $"#{++markerCount} · {RunContext()}");
            Notify($"Moment {markerCount} marked in this playtest");
        }
    }

    // Sample wall time, independent of the physics multiplier and Godot's capped delta.
    // Avoid formatting strings, allocating collections or touching storage per frame.
    void ObserveFrames()
    {
        if (playtest == null || !focused || (view == View.Race && racePaused))
        {
            ResetFrameWindow();
            return;
        }
        ulong now = Time.GetTicksMsec();
        if (previousFrame == 0) { previousFrame = windowStart = now; return; }
        ulong elapsed = now - previousFrame;
        previousFrame = now;
        longestFrame = Math.Max(longestFrame,elapsed);
        ++windowFrames;
        if (elapsed >= 50) ++slowFrames;
        if (elapsed >= 150 && (lastStall == 0 || now - lastStall >= 3000))
        {
            lastStall=now;
            playtest.Write("stall", $"Frame {elapsed} ms · {RunContext()}");
        }
        if (now-windowStart < 10000) return;
        playtest.Write("sample", Invariant($"fps={1000.0*windowFrames/(now-windowStart):F1} maxFrameMs={longestFrame} framesOver50ms={slowFrames} · {RunContext()}"));
        ResetFrameWindow();
    }

    void ResetFrameWindow()
    {
        previousFrame = longestFrame = 0;
        windowFrames = slowFrames = 0;
    }

    void LogStint()
    {
        lastPhase = race.Phase;
        wasValid = race.LapValid;
        nextDriverCheck = Time.GetTicksMsec()+15000;
        ResetFrameWindow();
        string id = Path.GetFileNameWithoutExtension(timingFile);
        playtest?.Write("session", Invariant($"{track.Name} · {carClass} · model {Variant+1} · livery {Pattern+1} · {PlanNames[(int)program]} · {(race.AutoDrive?"AI":"manual")} · {layout.Length:F0} m · width={track.Width:F1} m · layout={id} · {BroadcastNames[broadcast]}"));
    }

    void ObserveStint(int previous)
    {
        if (race.Lap > previous)
        {
            string result = previous == 0 ? "out lap" : previous == 1 ? "warm-up" :
                !race.LastCrossingTimed ? "untimed" :
                $"valid · {TimeLabel(race.LastLap)} · splits {TimeLabel(race.LastSectors[0])} / {TimeLabel(race.LastSectors[1])} / {TimeLabel(race.LastSectors[2])}";
            store.Log($"Lap {previous} · {result} · best {TimeLabel(race.BestLap)} · learned {race.Learned*100:F0}%", "lap");
        }
        if (race.Phase != lastPhase)
        {
            lastPhase = race.Phase;
            playtest?.Write(lastPhase is "OUT LAP" or "IN LAP" or "SERVICE" ? "pit" : "event", DrivingContext());
        }
        if (wasValid && !race.LapValid && race.Lap >= 2 && !race.PitRequested)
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
