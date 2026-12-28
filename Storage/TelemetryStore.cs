using Microsoft.Data.Sqlite;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using System.Text.Json;

namespace TrackLab;

// SI units. Ticks are relative to the run, including out laps and pit stops.
public readonly record struct TracePoint(int Tick, int Lap, float Metres, float X, float Y,
    float Speed, float Gas, float Brake, float Steering, float FrontC, float RearC,
    float Fuel, float Wear, float Grip, float Slip, float LateralG, float LongitudinalG, bool AI)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public float? PadBrake { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public float? PadGas { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public float? PadStick { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Surface { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public bool? WithinTrackLimits { get; init; }
    // Physics distance of a lap invalidation since the preceding sample.
    // A car can already be back on the white line by this sample.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public float? LimitAt { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public float? Rainfall { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public float? LocalWater { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public float? TrackTempC { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Compound { get; init; }
    // A handover can start and finish between two 10 Hz samples.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool BreakBefore { get; init; }
    public float? LapSeconds { get; init; }
}
public readonly record struct TurnGate(int Number,float Apex,float Reach,int Knot=-1);
public readonly record struct RunInfo(string Id, string Layout, string Track, string Car,
    string Plan, string Started, string Build)
{
    // Display only. Older timing keys cannot distinguish Green from a run before rubber simulation.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? StartConditions { get; init; }
    // Keep comparisons available even if a custom circuit is later edited.
    public TurnGate[]? Turns { get; init; }
    public float Length { get; init; }
    public float Width { get; init; }
    public float[]? Sectors { get; init; }
    // Interleaved XY points at equal distance from the timing line.
    public float[]? Centreline { get; init; }

    // Older runs identify weather practice only in the plan. A stale
    // LastLap value must never become a record, even on a dry schedule.
    internal LapResult ForReview(LapResult lap)
    {
        if(lap.Status!="Weather" && Plan?.StartsWith("Changing weather",StringComparison.Ordinal)!=true) return lap;
        return lap with {Valid=false,Seconds=0,Status=lap.Status is "Partial" or "Pit / reset" ? lap.Status : "Weather"};
    }
}
public readonly record struct LapResult(int Number, string Driver, float Seconds, bool Valid,
    float S1, float S2, float S3)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public LapTiming? Timing { get; init; }
    // The final fraction of a lap may end before the next 10 Hz sample.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public float? FinishLimit { get; init; }
    public string? Status { get; init; }
    public string? Weather { get; init; }
    public string? Tyre { get; init; }
    public int? Stint { get; init; }
    public float? Progress { get; init; }
}
internal readonly record struct TurnVerdict(int Stint,int Lap,int Knot,string Text);
public sealed record RunDetails(RunInfo Info, TracePoint[] Samples, LapResult[] Laps, string[] Briefings)
{
    internal TurnVerdict[] Verdicts {get;init;}=[];
}

// One serialized writer. Store immutable batches, not a transaction per physics step.
// Reads are enqueued after prior writes for a consistent view without locking the game.
public sealed class TelemetryStore : IDisposable, IAsyncDisposable
{
    const int OrdinaryLimit=256, CriticalReserve=128;
    readonly object admission=new();
    bool warnedLoss;
    readonly record struct Work(Action<SqliteConnection> Execute,bool Batch);
    readonly Channel<Work> queue=Channel.CreateBounded<Work>(
        new BoundedChannelOptions(OrdinaryLimit+CriticalReserve){SingleReader=true, AllowSynchronousContinuations=false});
    readonly Task writer;
    readonly Action<string> warn;
    readonly TaskCompletionSource stopped=new(TaskCreationOptions.RunContinuationsAsynchronously);
    int closing,overflow;
    public const int Limit=60;
    public const string FileName="telemetry.sqlite3";
    public bool Available=>Volatile.Read(ref closing)==0 && Volatile.Read(ref overflow)==0 && !stopped.Task.IsCompleted;
    public TelemetryStore(string folder,Action<string> warning) : this(folder,warning,true) { }
    TelemetryStore(string folder,Action<string> warning,bool create)
    {
        warn=warning;
        writer=Task.Run(()=>Run(folder,create));
    }

    // History stays readable with recording off. Never recreate a removed
    // database, even if it disappears between the existence check and Open.
    public static TelemetryStore? OpenExisting(string folder,Action<string> warning) =>
        File.Exists(Path.Combine(folder,FileName)) ? new TelemetryStore(folder,warning,false) : null;

    async Task Run(string folder,bool create)
    {
        try
        {
            if(create) Directory.CreateDirectory(folder);
            using var db=new SqliteConnection(new SqliteConnectionStringBuilder{
                Mode=create ? SqliteOpenMode.ReadWriteCreate : SqliteOpenMode.ReadWrite,
                DataSource=Path.Combine(folder,FileName),Pooling=false,DefaultTimeout=1}.ToString());
            db.Open();
            using(var schema=db.CreateCommand())
            {
                schema.CommandText="""
                    PRAGMA foreign_keys=ON;
                    PRAGMA journal_mode=WAL;
                    PRAGMA synchronous=NORMAL;
                    CREATE TABLE IF NOT EXISTS runs(id TEXT PRIMARY KEY,layout TEXT NOT NULL,info TEXT NOT NULL);
                    CREATE TABLE IF NOT EXISTS data(run TEXT NOT NULL REFERENCES runs(id) ON DELETE CASCADE,
                         kind TEXT NOT NULL, payload TEXT NOT NULL);
                    CREATE INDEX IF NOT EXISTS run_data ON data(run,kind);
                    CREATE INDEX IF NOT EXISTS run_chronology ON data(run);
                    CREATE TABLE IF NOT EXISTS lines(layout TEXT NOT NULL, knot INTEGER NOT NULL,
                         evidence TEXT NOT NULL, PRIMARY KEY(layout,knot));
                    """;
                schema.ExecuteNonQuery();
            }
            await foreach(var work in queue.Reader.ReadAllAsync().ConfigureAwait(false))
            {
                if(stopped.Task.IsCompleted) break;
                // Drain an existing backlog in short transactions. Never wait for
                // another packet while holding the lock. Reads, run headers and
                // acknowledged saves are barriers and must see committed writes.
                if(!work.Batch || !queue.Reader.TryPeek(out var next) || !next.Batch)
                {
                    work.Execute(db);
                    continue;
                }
                Write(db,"BEGIN IMMEDIATE");
                work.Execute(db);
                for(int i=1;i<32 && queue.Reader.TryPeek(out next) && next.Batch &&
                    queue.Reader.TryRead(out next);i++) next.Execute(db);
                Write(db,"COMMIT");
            }
        }
        catch(Exception e)
        {
            // A missing run header would leave all its queued samples orphaned.
            // Stop once instead of paying a busy timeout for every pending write.
            Stop("Telemetry unavailable · "+e.GetType().Name);
        }
        finally { while(queue.Reader.TryRead(out _)) { } }
    }

    void Stop(string reason)
    {
        if(!stopped.TrySetResult()) return;
        queue.Writer.TryComplete();
        warn(reason);
    }

    static void Write(SqliteConnection db,string sql,params (string Name,object Value)[] fields)
    {
        using var c=db.CreateCommand();
        c.CommandText=sql;
        foreach(var f in fields) c.Parameters.AddWithValue(f.Name,f.Value);
        c.ExecuteNonQuery();
    }
    bool Submit(Action<SqliteConnection> work,bool critical=false,bool batch=false)
    {
        // Keep headers, laps and reads in the same FIFO as samples. Serialize
        // only admission so concurrent producers cannot spend the reserve.
        // Never wait for capacity, run SQL or call the logger under this lock.
        lock(admission)
        {
            if(!Available) return false;
            if(!critical && queue.Reader.Count>=OrdinaryLimit)
            {
                if(warnedLoss) return false;
                warnedLoss=true;
            }
            else
            {
                if(queue.Writer.TryWrite(new(work,batch))) return true;
                if(!Available) return false;
                // A missing header would orphan later rows. Close admission
                // but allow the writer to drain all previously accepted work.
                Volatile.Write(ref overflow,1);
                queue.Writer.TryComplete();
            }
        }
        warn(critical ? "Telemetry queue full. Recording stopped to preserve queued data."
                      : "Telemetry queue full. Some data could not be saved.");
        return false;
    }
    async Task<T> Read<T>(Func<SqliteConnection,T> query,T fallback)
    {
        var result=new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        if(!Submit(db=>{
            try { result.TrySetResult(query(db)); }
            catch(Exception e) { warn("Could not read telemetry · "+e.GetType().Name); result.TrySetResult(fallback); }
        },critical:true)) return fallback;
        // A failed writer or an expired shutdown budget also releases an
        // in-flight read, without disposing a connection from another thread.
        var finished=await Task.WhenAny(result.Task,stopped.Task).ConfigureAwait(false);
        return finished==result.Task ? result.Task.Result : fallback;
    }
    public void Start(RunInfo info)=>Submit(db=>Write(db,"""
        BEGIN IMMEDIATE;
        INSERT INTO runs(id,layout,info) VALUES ($id,$layout,$value);
        DELETE FROM runs WHERE rowid NOT IN (SELECT rowid FROM runs ORDER BY rowid DESC LIMIT $limit);
        COMMIT;
        """,("$id",info.Id),("$layout",info.Layout),("$value",JsonSerializer.Serialize(info)),("$limit",Limit)),critical:true);
    void Append<T>(string id,string kind,T payload,bool critical=false)=>Submit(db=>Write(db,
        "INSERT INTO data(run,kind,payload) VALUES ($id,$kind,$value)",
        ("$id",id),("$kind",kind),("$value",JsonSerializer.Serialize(payload))),critical,batch:true);
    public void Sample(string id,TracePoint[] points)
    {
        if(points.Length>0) Append(id,"samples",points);
    }
    public void Lap(string id,LapResult lap)=>Append(id,"lap",lap,critical:true);
    internal void Verdicts(string id,TurnVerdict[] verdicts)=>Append(id,"turns",verdicts);
    public void Brief(string id,string text)=>Append(id,"brief",text);
    public void SaveLine(string layout,int knot,string evidence)=>Submit(db=>Write(db,
        "INSERT OR REPLACE INTO lines VALUES ($layout,$knot,$evidence)",
        ("$layout",layout),("$knot",knot),("$evidence",evidence)),batch:true);

    // Both adoption and revocation use the reserved FIFO slots. An accepted
    // queue entry alone is insufficient proof that the proposal survived.
    public async Task<bool> SavePlan(string layout,string evidence)
    {
        var committed=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if(!Submit(db=>{
            Write(db,"INSERT OR REPLACE INTO lines VALUES ($layout,0,$evidence)",
                ("$layout",layout),("$evidence",evidence));
            committed.TrySetResult();
        },critical:true)) return false;
        return await Task.WhenAny(committed.Task,stopped.Task).ConfigureAwait(false)==committed.Task;
    }
    public Task<Dictionary<int,string>> Lines(string layout)=>Read(db=>{
        var result=new Dictionary<int,string>();
        using var c=db.CreateCommand();
        c.CommandText="SELECT knot,evidence FROM lines WHERE layout=$layout AND length(evidence)<8192 LIMIT 256";
        c.Parameters.AddWithValue("$layout",layout);
        using var r=c.ExecuteReader();
        while(r.Read()) result[r.GetInt32(0)]=r.GetString(1);
        return result;
    },new());

    public Task<RunInfo[]> Runs(CancellationToken cancel=default)=>Read(db=>{
        if(cancel.IsCancellationRequested) return Array.Empty<RunInfo>();
        var runs=new List<RunInfo>();
        using var c=db.CreateCommand();
        c.CommandText="SELECT info FROM runs ORDER BY rowid DESC LIMIT $limit";
        c.Parameters.AddWithValue("$limit",Limit);
        using var r=c.ExecuteReader();
        while(!cancel.IsCancellationRequested && r.Read())
        {
            try { var info=JsonSerializer.Deserialize<RunInfo>(r.GetString(0)); if(!string.IsNullOrEmpty(info.Id)) runs.Add(info); }
            catch(JsonException) { }
        }
        return cancel.IsCancellationRequested ? Array.Empty<RunInfo>() : runs.ToArray();
    },Array.Empty<RunInfo>());
    public Task<RunDetails> Load(RunInfo run,CancellationToken cancel=default)=>Read(db=>{
        if(cancel.IsCancellationRequested) return new RunDetails(run,[],[],[]);
        const int maxPoints=72000;
        // Keep the original batches until we know the exact sample count.
        // Repeatedly growing a List of 152-byte samples churns the large object heap.
        var batches=new List<TracePoint[]>();
        int count=0;
        var laps=new List<LapResult>();
        var notes=new List<string>();
        var verdicts=new List<TurnVerdict>();
        using var c=db.CreateCommand();
        // Decision batches have a separate budget. Reviewing more turns must
        // never evict a sample or timing row from the existing history window.
        c.CommandText="""
            SELECT kind,payload FROM (
                SELECT kind,payload FROM data WHERE run=$id AND kind!='turns' AND length(payload)<262144
                ORDER BY rowid DESC LIMIT 6000)
            UNION ALL
            SELECT kind,payload FROM (
                SELECT kind,payload FROM data WHERE run=$id AND kind='turns' AND length(payload)<262144
                ORDER BY rowid DESC LIMIT 6000)
            """;
        c.Parameters.AddWithValue("$id",run.Id);
        using var r=c.ExecuteReader();
        while(!cancel.IsCancellationRequested && r.Read())
        {
            try
            {
                switch(r.GetString(0))
                {
                    case "samples" when count<maxPoints:
                        // SQLite already stores the JSON as UTF-8. Avoid a UTF-16
                        // string per batch just to transcode it back to bytes.
                        var chunk=JsonSerializer.Deserialize<TracePoint[]>(r.GetFieldValue<byte[]>(1));
                        if(chunk is {Length:>0})
                        {
                            batches.Add(chunk);
                            count+=Math.Min(maxPoints-count,chunk.Length);
                        }
                        break;
                    case "lap": laps.Add(run.ForReview(JsonSerializer.Deserialize<LapResult>(r.GetString(1)))); break;
                    case "brief": notes.Add(JsonSerializer.Deserialize<string>(r.GetString(1))??""); break;
                    case "turns":
                        // Events arrive newest batch first. Reverse within each batch
                        // as well, so the final decision supersedes its pending state.
                        var turns=JsonSerializer.Deserialize<TurnVerdict[]>(r.GetString(1));
                        if(turns!=null)
                            for(int i=turns.Length-1;i>=0;i--)
                                if(turns[i].Text is {Length:>0 and <=512}) verdicts.Add(turns[i]);
                        break;
                }
            }
            catch(JsonException) { }
        }
        if(cancel.IsCancellationRequested) return new RunDetails(run,[],[],[]);
        var points=new TracePoint[count];
        foreach(var batch in batches)
        {
            int take=Math.Min(count,batch.Length);
            count-=take;
            batch.AsSpan(batch.Length-take).CopyTo(points.AsSpan(count));
        }
        laps.Reverse(); notes.Reverse(); verdicts.Reverse();
        return new RunDetails(run,points,laps.ToArray(),notes.ToArray()){Verdicts=verdicts.ToArray()};
    },new RunDetails(run,[],[],[]));
    // A caller reopening this database needs the connection and its WAL
    // checkpoint finished as well as a drained queue. Keep the game loop
    // responsive while SQLite releases the last handle.
    public async ValueTask DisposeAsync()
    {
        if(Interlocked.Exchange(ref closing,1)==0) queue.Writer.TryComplete();
        await writer.ConfigureAwait(false);
    }

    public void Dispose()
    {
        if(Interlocked.Exchange(ref closing,1)!=0) return;
        queue.Writer.TryComplete();
        // Drain ordinary batches on exit. If the disk is unavailable, the
        // worker owns its last command and closes its connection when it returns.
        if(!writer.Wait(TimeSpan.FromSeconds(3)))
            Stop("Telemetry shutdown timed out. Some data could not be saved.");
    }
}
