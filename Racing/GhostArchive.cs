using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace TrackLab;

// One compact pose stream per lap. The index is the filename, so a page of
// lap times doesn't require loading hundreds of recordings into memory.
internal sealed class GhostArchive(string timing,string key,float length,Action<string,string> log)
{
    internal sealed record Entry(string Id,string Timing,DateTime? Run,int? Lap,float Seconds,string Digest)
    {
        internal bool Legacy=>Run==null;
    }

    string Folder=>Path.Combine(timing,"ghosts",key);
    static string Digest(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes));
    static bool Expected(Exception e)=>e is IOException or UnauthorizedAccessException or JsonException;

    // Run on the record writer's queue, before it replaces an earlier best.
    internal void Keep(string file,DateTime run,int lap,GhostLap candidate)
    {
        string stem=Path.GetFileNameWithoutExtension(file);
        Directory.CreateDirectory(Folder);
        try
        {
            if(RecordWriter.Read(file)?.Replay(length) is {} prior)
            {
                var bytes=prior.Encode();
                if(!Directory.EnumerateFiles(Folder,stem+"_*_"+Digest(bytes)+".lap").Any())
                    Write(stem,0,0,prior.Seconds,bytes);
            }
        }
        catch(Exception e) when(Expected(e)) { log("Could not archive an earlier recording.","warning"); }
        Write(stem,run.Ticks,lap,candidate.Seconds,candidate.Encode());
    }

    void Write(string stem,long ticks,int lap,float seconds,byte[] bytes)
    {
        string id=FormattableString.Invariant($"{stem}_{ticks}_{lap}_{seconds:R}_{Digest(bytes)}.lap");
        string path=Path.Combine(Folder,id);
        string temporary=Path.Combine(Folder,Guid.NewGuid().ToString("N")+".tmp");
        try
        {
            File.WriteAllBytes(temporary,bytes);
            File.Move(temporary,path,true);
        }
        finally { File.Delete(temporary); }
    }

    IEnumerable<Entry> Saved(string stem)
    {
        if(!Directory.Exists(Folder)) yield break;
        foreach(string file in Directory.EnumerateFiles(Folder,stem+"*.lap"))
        {
            var f=Path.GetFileNameWithoutExtension(file).Split('_');
            if(f.Length!=5 || !long.TryParse(f[1],out long ticks) || ticks<0 || ticks>DateTime.MaxValue.Ticks ||
                !int.TryParse(f[2],out int lap) || lap<0 || !float.TryParse(f[3],NumberStyles.Float,CultureInfo.InvariantCulture,out float seconds) ||
                !(seconds>0 && seconds<86400) || f[4].Length!=64) continue;
            yield return new(Path.GetFileName(file),f[0],ticks==0?null:new DateTime(ticks,DateTimeKind.Utc),
                lap==0?null:lap,seconds,f[4]);
        }
    }

    internal List<Entry> List()
    {
        var entries=new List<Entry>();
        try
        {
            entries.AddRange(Saved(key));
            if(!Directory.Exists(timing)) return entries;
            foreach(string file in Directory.EnumerateFiles(timing,key+"*.json"))
            {
                try
                {
                    if(RecordWriter.Read(file)?.Replay(length) is not {} old) continue;
                    string stem=Path.GetFileNameWithoutExtension(file),digest=Digest(old.Encode());
                    if(!entries.Exists(e=>e.Timing==stem && e.Digest==digest))
                        entries.Add(new(stem+"_"+digest,stem,null,null,old.Seconds,digest));
                }
                catch(Exception e) when(Expected(e)) { log("Skipped an unreadable earlier ghost.","warning"); }
            }
        }
        catch(Exception e) when(Expected(e)) { log("Cannot list saved ghosts.","warning"); }
        return entries;
    }

    internal GhostLap? Read(Entry entry)
    {
        try
        {
            if(!entry.Timing.StartsWith(key,StringComparison.Ordinal) || entry.Id!=Path.GetFileName(entry.Id)) return null;
            if(!entry.Id.EndsWith(".lap",StringComparison.Ordinal))
            {
                var old=RecordWriter.Read(Path.Combine(timing,entry.Timing+".json"))?.Replay(length);
                return old!=null && Digest(old.Encode())==entry.Digest ? old : null;
            }
            using var file=File.OpenRead(Path.Combine(Folder,entry.Id));
            if(file.Length>GhostLap.MaxBytes) return null;
            byte[] data=new byte[file.Length];
            file.ReadExactly(data);
            return Digest(data)==entry.Digest ? GhostLap.Decode(data,length,entry.Seconds) : null;
        }
        catch(Exception e) when(Expected(e)) { log("Cannot read saved ghost.","warning"); return null; }
    }

    internal GhostLap? Best(string file,GhostLap? best)
    {
        string stem=Path.GetFileNameWithoutExtension(file);
        try
        {
            foreach(var entry in Saved(stem).Where(e=>e.Timing==stem && (best==null || e.Seconds<best.Seconds))
                .OrderBy(e=>e.Seconds))
                if(Read(entry) is {} lap) return lap;
        }
        catch(Exception e) when(Expected(e)) { log("Cannot read archived laps.","warning"); }
        return best;
    }

    internal bool Delete(Entry entry)
    {
        try
        {
            if(!entry.Timing.StartsWith(key,StringComparison.Ordinal) || entry.Id!=Path.GetFileName(entry.Id)) return false;
            string file=Path.Combine(timing,entry.Timing+".json");
            using var guard=File.Open(file+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
            bool stored=entry.Id.EndsWith(".lap",StringComparison.Ordinal);
            string path=Path.Combine(Folder,entry.Id);
            // Remove the archive first. A missing or locked file must never
            // invalidate the playable best in the timing file.
            if(stored && !File.Exists(path)) return false;
            LapRecords? data;
            try { data=RecordWriter.Read(file); }
            catch(JsonException) when(stored) { data=null; }
            bool cached=data?.Replay(length) is {} lap && Digest(lap.Encode())==entry.Digest;
            if(stored) File.Delete(path);
            if(cached)
            {
                data!.SaveReplay(null);
                RecordWriter.Replace(file,data);
            }
            return stored || cached;
        }
        catch(Exception e) when(Expected(e)) { log("Failed to remove a ghost.","warning"); return false; }
    }
}
