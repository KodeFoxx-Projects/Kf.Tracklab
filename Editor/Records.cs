using Godot;
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace TrackLab;
public partial class Studio
{
    sealed class Results
    {
        public float[] Best {get;set;}=new float[4];
        public float[] Learned {get;set;}=Array.Empty<float>();
    }
    Results times=new();
    string timingFile="";
    // A rename keeps the car's knowledge. A geometric edit starts a new leaderboard.
    void ReadRecords()
    {
        times=new Results();
        var key=JsonSerializer.SerializeToUtf8Bytes(new { version=1, track.Width, track.Points, track.Forest,
            track.AutoKerbs, layout.PitSide, layout.PitSegment, carClass });
        string hash=Convert.ToHexString(SHA256.HashData(key));
        timingFile=Path.Combine(Path.GetDirectoryName(configPath)!,"timing",hash+".json");
        try
        {
            var file=new FileInfo(timingFile);
            if (!file.Exists || file.Length>1000000) return;
            var data=JsonSerializer.Deserialize<Results>(File.ReadAllBytes(timingFile));
            if (data?.Best is not {Length:4} || data.Learned==null) return;
            race.LoadLearning(data.Learned);
            times=data;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        { store.Log("Could not read lap records. "+ex.Message, "error"); }
    }
    void WriteRecords()
    {
        if (race.Learned==0 && race.BestLap==0) return;
        times.Learned=race.ExportLearning();
        for(int i=0;i<4;i++)
        {
            float t=i==0 ? race.BestLap : race.BestSectors[i-1];
            if (t>0 && (times.Best[i]<=0 || t<times.Best[i])) times.Best[i]=t;
        }
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(timingFile)!);
            string tmp=timingFile+"."+OS.GetProcessId()+".tmp";
            File.WriteAllBytes(tmp,JsonSerializer.SerializeToUtf8Bytes(times));
            File.Move(tmp,timingFile,true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        { store.Log("Could not save lap records. "+ex.Message, "error"); }
    }
}
