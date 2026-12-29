using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace TrackLab;

// One producer (the studio thread). Each queued write owns its arrays, and
// only reads the previous file after acquiring the cross-process lock.
internal sealed class RecordWriter
{
    Task pending = Task.CompletedTask;

    internal void KeepGhost(GhostArchive archive,string file,DateTime run,int lap,GhostLap candidate,Action<string,string> log)
    {
        var previous=pending;
        pending=Task.Run(async ()=>
        {
            await previous.ConfigureAwait(false);
            try { archive.Keep(file,run,lap,candidate); }
            catch(Exception e) when(e is IOException or UnauthorizedAccessException or JsonException)
            { log("Could not save this ghost lap.","warning"); }
        });
    }

    public void Queue(string file, LapRecords source, Action<string,string> log, float length=0,
        float[]? priorLearning=null)
    {
        var basis = (float[]?)priorLearning?.Clone();
        var snapshot = new LapRecords
        {
            Best = (float[])source.Best.Clone(),
            Learned = (float[])source.Learned.Clone(),
            ByOwner = source.ByOwner?.Select(row => (float[])row.Clone()).ToArray(),
            Ghost = (byte[]?)source.Ghost?.Clone(),
            PracticeGhost = (byte[]?)source.PracticeGhost?.Clone()
        };
        var previous = pending;
        pending = Task.Run(async () =>
        {
            await previous.ConfigureAwait(false);
            try
            {
                for (int attempt = 0; ; ++attempt)
                {
                    try { Save(file,snapshot,length,basis); break; }
                    // Release every handle before sleeping. At most 465 ms
                    // total delay on a persistently locked record.
                    catch (IOException) when (attempt < 5)
                    {
                        await Task.Delay(15 << attempt).ConfigureAwait(false);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
            {
                log("Could not save lap records. " + ex.Message, "error");
            }
        });
    }

    public void Finish() => pending.GetAwaiter().GetResult();

    public static LapRecords? Read(string file)
    {
        try
        {
            using var stream = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (stream.Length > 1_000_000) throw new JsonException("Lap record is too large.");
            var record = JsonSerializer.Deserialize<LapRecords>(stream);
            if (record == null || !record.Prepare()) throw new JsonException("Invalid lap record.");
            return record;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return null; }
    }

    static void Save(string file, LapRecords snapshot,float length,float[]? basis)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        // Keep this empty lock file. Deleting it would let another writer
        // open a different inode while an earlier process still holds it.
        using var guard = File.Open(file + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        if (!snapshot.Prepare()) throw new JsonException("Invalid lap record.");
        if (Read(file) is { } previous) Merge(snapshot,previous,length,basis);
        Replace(file,snapshot);
    }

    // Caller holds the record lock. Also used to remove only replay data.
    internal static void Replace(string file,LapRecords snapshot)
    {
        string temporary = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var output = File.Open(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                JsonSerializer.Serialize(output, snapshot);
            File.Move(temporary, file, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }

    static void Merge(LapRecords snapshot, LapRecords previous,float length,float[]? basis)
    {
        static void Best(float[] target, float[] old)
        {
            for (int i = 0; i < target.Length; ++i)
                if (old[i] > 0 && (target[i] == 0 || old[i] < target[i])) target[i] = old[i];
        }

        // A concurrent faster lap without a recording demotes the slower
        // replay to practice. Check each replay against its own record first.
        var current=snapshot.Replay(length);
        var saved=previous.Replay(length);
        Best(snapshot.Best, previous.Best);
        for (int i = 0; i < snapshot.ByOwner!.Length; ++i)
            Best(snapshot.ByOwner[i], previous.ByOwner![i]);
        snapshot.SaveReplay(saved!=null && (current==null || saved.Seconds<=current.Seconds) ? saved : current);

        // Coaching can lower confidence. Accept the new pair unless another
        // writer changed this section since our last read or queued snapshot.
        // Without a matching baseline keep the stronger pair, preferring disk on ties.
        if (snapshot.Learned.Length == 0) snapshot.Learned = previous.Learned;
        if (snapshot.Learned.Length != previous.Learned.Length) return;
        for (int i = 1; i < snapshot.Learned.Length; i += 2)
        {
            bool keepDisk = basis?.Length == snapshot.Learned.Length
                ? previous.Learned[i-1] != basis[i-1] || previous.Learned[i] != basis[i]
                : previous.Learned[i] >= snapshot.Learned[i];
            if (!keepDisk) continue;
            snapshot.Learned[i-1] = previous.Learned[i-1];
            snapshot.Learned[i] = previous.Learned[i];
        }
    }
}
