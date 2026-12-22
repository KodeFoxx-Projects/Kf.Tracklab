using Microsoft.Data.Sqlite;
using TrackLab;

static class TelemetryChecks
{
    public static void Run(string root)
    {
        string path=Path.Combine(root,"Telemetry é");
        var warnings=new List<string>();
        if(TelemetryStore.OpenExisting(path,warnings.Add)!=null || Directory.Exists(path))
            throw new Exception("Opted-out history created a profile");
        var run=new RunInfo("a","hash","Spa","GT","Push","2026-12-15","0.2");
        using(var db=new TelemetryStore(path,warnings.Add))
        {
            db.Start(run);
            db.Sample(run.Id,[new TracePoint{Tick=12,Speed=27},new TracePoint{Tick=24,Speed=30}]);
            db.Sample(run.Id,[new TracePoint{Tick=36,Speed=35,Brake=1,PadBrake=.67f,PadGas=0,PadStick=-.6f,Surface="Kerb"}]);
            db.Lap(run.Id,new(2,"Manual",63,true,20,21,22));
            db.Verdicts(run.Id,[new(1,2,7,"Observed"),new(1,2,7,"Waiting")]);
            db.Verdicts(run.Id,[new(1,2,7,"Testing"),new(1,2,7,"Retained"),new(2,2,7,"Skipped")]);
            db.Brief(run.Id,"Take a wider entry.");
            db.SaveLine(run.Layout,7,"wide");
        }
        if(warnings.Count>0)
            throw new Exception("Initial telemetry write or shutdown failed · "+string.Join(" | ",warnings));
        using(var db=TelemetryStore.OpenExisting(path,warnings.Add) ?? throw new Exception("Missing existing history"))
        {
            var details=db.Load(db.Runs().Result.Single()).Result;
            var review=LapReview.FromHistory(details,new());
            if(review.Decision(review.Left,7)!="Retained" || review.Decision(review.Left,8)!="" ||
                review.Decision(new ReviewLap(2,details.Laps.Single(),default),7)!="Skipped")
                throw new Exception("Verdicts crossed a stint boundary or lost the latest result");
            if(details.Info!=run || !details.Samples.Select(s=>s.Tick).SequenceEqual([12,24,36]) ||
                details.Samples[0] is not {PadBrake:null,PadStick:null,Surface:null} ||
                details.Samples[2] is not {Brake:1,PadBrake:.67f,PadGas:0,PadStick:-.6f,Surface:"Kerb"} ||
                details.Laps.Single().Seconds!=63 || details.Briefings.Single()!="Take a wider entry." ||
                db.Lines(run.Layout).Result[7]!="wide" || db.Lines("edited").Result.Count!=0)
                throw new Exception("History does not match the saved run");
            var practice=run with {Id="practice",Plan="Changing weather · Practice"};
            db.Start(practice);
            db.Lap(practice.Id,new(2,"Manual",63,true,20,21,22));
            if(db.Load(practice).Result.Laps.Single() is not {Status:"Weather",Valid:false,Seconds:0,S1:20,S2:21,S3:22})
                throw new Exception("Weather practice can preserve splits but never an official time");
            for(int i=0;i<62;i++) db.Start(run with{Id=i.ToString()});
            int retained=db.Runs().Result.Length;
            int staleSamples=db.Load(run).Result.Samples.Length;
            if(retained!=60 || staleSamples!=0)
                throw new Exception($"Run retention failed · {retained} runs (expected 60), {staleSamples} samples "+
                    $"from the evicted run (expected 0) · warnings {warnings.Count} "+string.Join(" | ",warnings));
        }
        if(warnings.Count>0)
            throw new Exception("Reopened telemetry store reported warnings · "+string.Join(" | ",warnings));
        ClassHistory(Path.Combine(root,"Classes"),run);
        LockedWriter(Path.Combine(root,"Locked"),run);
        FullQueue(Path.Combine(root,"Overflow"),run);
        LongHistory(Path.Combine(root,"Long"),run);
        File.WriteAllText(Path.Combine(path,TelemetryStore.FileName),"bad data");
        using(var bad=new TelemetryStore(path,warnings.Add))
            if(bad.Runs().Result.Length!=0 || bad.Available) throw new Exception("Malformed DB");
        Console.WriteLine("Telemetry persistence, opt-out, chronology, retention, layout isolation, overflow, history cancellation and locked writer checks passed");
    }

    static void ClassHistory(string path,RunInfo run)
    {
        string[] labels=["Formula","GT","Truck","Clio Cup","M2 CS"];
        var warnings=new List<string>();
        using(var db=new TelemetryStore(path,warnings.Add))
        {
            for(int i=0;i<labels.Length;i++)
            {
                var stint=run with {Id="run-"+i, Layout="same-track-class-"+i, Car=labels[i]};
                db.Start(stint);
                db.Lap(stint.Id,new(2,"AI",72+i,true,24,24,24+i));
                db.Sample(stint.Id,[new TracePoint {Tick=12,Speed=40+i}]);
                db.SaveLine(stint.Layout,2,"line-"+i);
            }
        }
        using var saved=TelemetryStore.OpenExisting(path,warnings.Add) ?? throw new Exception("Missing class history");
        var all=saved.Runs().Result;
        if(all.Length!=labels.Length) throw new Exception("Incomplete class history");
        for(int i=0;i<labels.Length;i++)
        {
            var info=all.Single(s=>s.Car==labels[i]);
            var details=saved.Load(info).Result;
            if(info.Id!="run-"+i || details.Laps.Single().Seconds!=72+i ||
               details.Samples.Single().Speed!=40+i || saved.Lines(info.Layout).Result[2]!="line-"+i ||
               warnings.Count!=0)
                throw new Exception("Crossed class history for "+labels[i]);
        }
    }

    static void LongHistory(string path,RunInfo run)
    {
        var warnings=new List<string>();
        using var db=new TelemetryStore(path,warnings.Add);
        db.Start(run);
        // The oldest included batch straddles the two-hour boundary.
        const int total=72013;
        for(int start=0;start<total;start+=100)
        {
            db.Sample(run.Id,Enumerable.Range(start,Math.Min(100,total-start))
                .Select(i=>new TracePoint{Tick=i*12,Lap=i/800,Surface="Kerb",Compound="Wet"}).ToArray());
            if(start%10000==0) _=db.Runs().Result;
        }
        db.Brief(run.Id,"Rain at Liège");
        using var cancelled=new CancellationTokenSource();
        cancelled.Cancel();
        if(db.Load(run,cancelled.Token).Result.Samples.Length!=0 || !db.Available)
            throw new Exception("Abandoned history read kept its samples or stopped recording");
        var data=db.Load(run).Result;
        if(data.Samples.Length!=72000 || data.Samples.Where((p,i)=>p.Tick!=(i+13)*12).Any() ||
            data.Samples[^1] is not {Surface:"Kerb",Compound:"Wet"} ||
            data.Briefings.Single()!="Rain at Liège" || warnings.Count!=0)
            throw new Exception("Long history failed to retain the newest two hours in order");
    }

    static void LockedWriter(string path,RunInfo run)
    {
        var warnings=new List<string>();
        using(var db=new TelemetryStore(path,warnings.Add))
        {
            db.Start(run);
            db.Sample(run.Id,[new TracePoint{Tick=12,Speed=30}]);
            if(db.Runs().Result.Single()!=run) throw new Exception("Initial telemetry unavailable");
            using var blocker=new SqliteConnection(new SqliteConnectionStringBuilder{
                DataSource=Path.Combine(path,TelemetryStore.FileName),Pooling=false}.ToString());
            blocker.Open();
            using var held=blocker.BeginTransaction(deferred:false);
            db.Start(run with {Id="blocked"});
            for(int i=0;i<32;i++) db.Brief("blocked","Stalled batch");
            var pending=db.Runs();
            if(!pending.Wait(TimeSpan.FromSeconds(4)) || pending.Result.Length!=0 || db.Available)
                throw new Exception("Locked writer kept accepting data or stranded a read");
            db.SaveLine(run.Layout,7,"must not be written");
            if(!Task.Run(db.Dispose).Wait(TimeSpan.FromSeconds(4)) || warnings.Count!=1)
                throw new Exception("Shutdown retried a failed writer");
        }
        using var reopen=new TelemetryStore(path,warnings.Add);
        var interrupted=reopen.Load(reopen.Runs().Result.Single()).Result;
        if(interrupted.Info!=run || interrupted.Samples.Single().Tick!=12 || interrupted.Laps.Length!=0 ||
            reopen.Lines(run.Layout).Result.Count!=0 || warnings.Count!=1)
            throw new Exception("Interrupted session changed or lost after a failed write");
    }

    static void FullQueue(string path,RunInfo run)
    {
        var warnings=new List<string>();
        using(var db=new TelemetryStore(path,warnings.Add))
        {
            db.Start(run);
            if(db.Runs().Result.Single()!=run) throw new Exception("Initial telemetry unavailable");
            using var blocker=new SqliteConnection(new SqliteConnectionStringBuilder{
                DataSource=Path.Combine(path,TelemetryStore.FileName),Pooling=false}.ToString());
            blocker.Open();
            using var held=blocker.BeginTransaction(deferred:false);
            for(int i=0;i<300;i++) db.Brief(run.Id,i.ToString());
            if(db.Available || db.Runs().Result.Length!=0) throw new Exception("Full queue still accepting work");
        }
        using var reopen=new TelemetryStore(path,warnings.Add);
        var notes=reopen.Load(run).Result.Briefings;
        if(warnings.Count!=1 || notes.Length is <256 or >257 || !notes.SequenceEqual(Enumerable.Range(0,notes.Length).Select(i=>i.ToString())))
            throw new Exception("Overflow discarded or reordered accepted batches");
    }
}
