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
    string RecordLabel=>RecordOwner switch
    {
        1=>"AI best", 2=>"Manual best", 3=>"Assisted best", _=>"Unclassified"
    };

    void RecordOwnership()
    {
        if (race.IsPractice || !times.Record(owners,race.LastCrossingTimed,race.LastLap,race.LastSectors)) return;
        if (owners==2)
        {
            // A faster lap without a full recording invalidates the old
            // replay. It must not be shown against a different lap time.
            ghostBest=ghostEnabled ? ghostRecorder.Candidate : null;
            times.Ghost=ghostBest?.Encode();
        }
        playtest?.Write("personal-best",FormattableString.Invariant(
            $"driver={Ownership} seconds={race.LastLap:F3} ghost={owners==2 && ghostBest!=null}"));
    }

    string timingFile="";
    // A rename keeps the car's knowledge. A geometric edit starts a new leaderboard.
    void ReadRecords()
    {
        recordWriter.Finish();
        CloseGhost();
        times=new LapRecords();
        times.Prepare();
        string hash=LapRecords.Key(track,layout,carClass);
        if(race.Wetness>0) hash+="-water"+(int)Math.Round(race.Wetness*100);
        timingFile=Path.Combine(Path.GetDirectoryName(configPath)!,"timing",hash+".json");
        if (race.IsPractice || tvTest) return;
        try
        {
            if (RecordWriter.Read(timingFile) is not { } data) return;
            race.LoadLearning(data.Learned);
            times=data;
            if (ghostEnabled) LoadGhost();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        { store.Log("Could not read lap records. "+ex.Message, "error"); }
    }
    void WriteRecords()
    {
        if (race.IsPractice || tvTest || (race.Learned==0 && race.BestLap==0)) return;
        times.Learned=race.ExportLearning();
        for(int i=0;i<4;i++)
        {
            float t=i==0 ? race.BestLap : race.BestSectors[i-1];
            if (t>0 && (times.Best[i]<=0 || t<times.Best[i])) times.Best[i]=t;
        }
        recordWriter.Queue(timingFile,times,store.Log);
    }
}
