using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace TrackLab;

public partial class Studio
{
    sealed record GhostEntry(string Id,float Seconds,string Run,int? Lap,string Condition,TrackTime? Time,
        bool? RubberedIn,bool Matches,bool Legacy);
    readonly Dictionary<string,GhostArchive.Entry> ghostFiles=new();
    GhostArchive? archive;
    GhostLap? pinnedGhost;
    DateTime ghostRun;

    GhostArchive CurrentArchive(string key)=>new(Path.Combine(Path.GetDirectoryName(configPath)!,"timing"),
        key,layout.Length,store.Log);

    GhostEntry[] ListGhosts(HotlapPlan plan)
    {
        recordWriter.Finish();
        ghostFiles.Clear();
        var key=SessionKey(plan.Session,plan.Fuel,plan.Manual??SuggestedAt(plan.Water),plan.ClockMultiplier,driveAssist);
        var rows=new List<GhostEntry>();
        foreach(var file in CurrentArchive(key).List())
        {
            string suffix=file.Timing[key.Length..];
            TrackTime time=TrackTime.Day;
            int water=0;
            bool? prepared=null;
            bool valid=true;
            foreach(string flag in suffix.Split('-',StringSplitOptions.RemoveEmptyEntries))
            {
                if(flag=="rubbered") prepared=true;
                else if(flag=="green") prepared=false;
                else if(flag.StartsWith("water",StringComparison.Ordinal) && int.TryParse(flag.AsSpan(5),out int percent) &&
                    percent is >=0 and <=100) water=percent;
                else if(Enum.TryParse<TrackTime>(flag,out var sky) && Enum.IsDefined(sky)) time=sky;
                else valid=false;
            }
            if(!valid) continue;
            bool matches=!plan.Variable && plan.Time==time && prepared==plan.RubberedIn && water==Math.Round(plan.Water*100);
            string label=file.Run?.ToLocalTime().ToString("dd MMM yy · HH:mm",CultureInfo.InvariantCulture)??"Earlier lap";
            ghostFiles[file.Id]=file;
            rows.Add(new(file.Id,file.Seconds,label,file.Lap,water==0?"Dry":$"Water {water}%",time,
                prepared,matches,file.Legacy));
        }
        return rows.OrderBy(r=>r.Seconds).ThenByDescending(r=>ghostFiles[r.Id].Run).ToArray();
    }

    bool DeleteGhost(GhostEntry lap)
    {
        recordWriter.Finish();
        return ghostFiles.TryGetValue(lap.Id,out var file) &&
            CurrentArchive(SessionKey(hotlapPlan.Session,hotlapPlan.Fuel,hotlapPlan.Manual??SuggestedAt(hotlapPlan.Water),hotlapPlan.ClockMultiplier,driveAssist)).Delete(file);
    }

    void StartGhostRun(HotlapPlan? plan)
    {
        startKey=SessionKey(race.Mode,race.StartingFuel,race.Compound,SessionClockRate,race.Assist);
        pinnedGhost=null;
        ghostRun=DateTime.UtcNow;
        archive=null;
        if(tvTest || practice!=null || changingWeather) return;
        archive=CurrentArchive(startKey);
        if(plan?.RecordGhost is {} enabled && ghostEnabled!=enabled)
        {
            ghostEnabled=enabled;
            SavePreferences();
        }
        if(!ghostEnabled || plan?.Target is not {} target) return;
        if(ghostFiles.TryGetValue(target.Id,out var file)) pinnedGhost=archive.Read(file);
        if(pinnedGhost==null) Notify("Selected ghost unavailable. Using automatic best.");
    }
}
