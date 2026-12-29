using System;
using System.IO;
using System.Text.Json;

namespace TrackLab;
public partial class Studio
{
    readonly RecordWriter recordWriter=new();
    LapRecords times=new();
    int RecordOwner
    {
        get
        {
            int owner=owners==0 ? (race.AutoDrive?1:2) : owners;
            return times.ByOwner is { } rows && rows[owner][0]==0 && rows[0][0]>0 ? 0 : owner;
        }
    }
    float[] OwnerBest=>times.ByOwner?[RecordOwner]??times.Best;

    void RecordOwnership()
    {
        if (race.IsPractice || !race.LastCrossingTimed || changingWeather) return;
        bool improved=times.Record(owners,true,race.LastLap,race.LastSectors);
        if (owners==2 && (improved || ghostEnabled && ghostRecorder.Candidate!=null))
        {
            if(!ghostEnabled)
            {
                // Preserve an older clean recording only as a practice run.
                times.PracticeGhost=times.Ghost??times.PracticeGhost;
                times.Ghost=null;
            }
            else
            {
                var best=times.Replay(layout.Length);
                if(ghostRecorder.Candidate is {} lap)
                {
                    if(!tvTest && archive!=null)
                        recordWriter.KeepGhost(archive,timingFile,ghostRun,runLap,lap,store.Log);
                    if(best==null || lap.Seconds<best.Seconds) best=lap;
                    if(pinnedGhost==null && (ghostBest==null || lap.Seconds<ghostBest.Seconds)) ghostBest=lap;
                }
                // A pinned comparison from different conditions never enters the PB.
                times.SaveReplay(best);
            }
        }
        if(!improved) return;
        if(owners==2) frameTimings.Mark(FrameEvent.ManualBest);
        playtest?.Write("personal-best",FormattableString.Invariant(
            $"driver={Ownership} seconds={LapClock.Seconds(race.LastLap)} ghost={owners==2 && ghostBest!=null}"));
    }

    string timingFile="";
    // A rename keeps the car's knowledge. A geometric edit starts a new leaderboard.
    // The track prefix still identifies the map in history. Comparisons require
    // the same physics, session, starting tyre, fuel and clock settings.
    string SessionKey(SessionMode mode,float fuel,TyreCompound tyre,int clock,DriveAssist assist)=>
        LapRecords.Key(track,layout,carClass)+FormattableString.Invariant(
            $"-v07f-{mode}-a{(int)assist}-f{BitConverter.SingleToInt32Bits(fuel):X8}-{tyre}-c{clock}-p{(int)program}");
    string startKey="",sessionStartLabel="";
    string DryTimingKey=>startKey+(race.TimeOfDay==TrackTime.Day?"":"-"+race.TimeOfDay)
        +(race.StartedRubberedIn?"-rubbered":race.RubberActive?"-green":"");
    void ReadRecords()
    {
        recordWriter.Finish();
        CloseGhost();
        times=new LapRecords();
        times.Prepare();
        // Snapshot once. The weather, active driver and fitted tyres can all
        // change by the time the player saves a replay or reviews the stint.
        string surface=!race.RubberActive?"Fixed":race.StartedRubberedIn?"Rubbered":"Green";
        string sky=(changingWeather?"Variable ":"")+(race.Wetness>0?$"{race.Wetness:0%} water":"Dry");
        sessionStartLabel=$"{(race.FixedConsumables?"Hotlap":"Practice Day")} · {race.StartingFuel:0%} fuel · {race.Compound} · Aids {race.Assist} · {race.TimeOfDay} {SessionClockRate}× · {surface} · {sky} · {program}";
        string hash=DryTimingKey;
        if(race.Wetness>0) hash+="-water"+(int)Math.Round(race.Wetness*100);
        timingFile=Path.Combine(Path.GetDirectoryName(configPath)!,"timing",hash+".json");
        if (race.IsPractice || tvTest || changingWeather) return;
        try
        {
            if (RecordWriter.Read(timingFile) is {} data)
            {
                race.LoadLearning(data.Learned);
                times=data;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        { store.Log("Could not read lap records. "+ex.Message, "error"); }
        if(ghostEnabled) LoadGhost();
    }
    void WriteRecords()
    {
        if (race.IsPractice || tvTest || changingWeather || (race.Learned==0 && race.BestLap==0)) return;
        var priorLearning=times.Learned;
        times.Learned=race.ExportLearning();
        for(int i=0;i<4;i++)
        {
            float t=i==0 ? race.BestLap : race.BestSectors[i-1];
            if (t>0 && (times.Best[i]<=0 || t<times.Best[i])) times.Best[i]=t;
        }
        recordWriter.Queue(timingFile,times,store.Log,layout.Length,priorLearning);
    }
}
