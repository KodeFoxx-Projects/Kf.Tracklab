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
            var first=db.DisposeAsync().AsTask();
            var second=db.DisposeAsync().AsTask();
            Task.WhenAll(first,second).WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
            if(db.Available) throw new Exception("Closed telemetry still accepts records");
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
        FullQueue(Path.Combine(root,"Overflow"),run,concurrent:false);
        FullQueue(Path.Combine(root,"Concurrent"),run,concurrent:true);
        CriticalOverflow(Path.Combine(root,"Critical"),run);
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
        var db=new TelemetryStore(path,warnings.Add);
        try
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
        finally
        {
            // Reopen only after all five runs are committed and the writer has closed.
            db.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
        }
        if(warnings.Count!=0) throw new Exception($"Class history write failed · warnings {warnings.Count}");
        using var saved=TelemetryStore.OpenExisting(path,warnings.Add) ?? throw new Exception("Missing class history");
        var all=saved.Runs().Result;
        if(all.Length!=labels.Length || warnings.Count!=0)
            throw new Exception($"Incomplete class history · {all.Length}/{labels.Length} runs · warnings {warnings.Count}");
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
            if(db.SavePlan(run.Layout,"rejected").Result) throw new Exception("Unavailable writer confirmed storage");
            if(!Task.Run(db.Dispose).Wait(TimeSpan.FromSeconds(4)) || warnings.Count!=1)
                throw new Exception("Shutdown retried a failed writer");
        }
        using var reopen=new TelemetryStore(path,warnings.Add);
        var interrupted=reopen.Load(reopen.Runs().Result.Single()).Result;
        if(interrupted.Info!=run || interrupted.Samples.Single().Tick!=12 || interrupted.Laps.Length!=0 ||
            reopen.Lines(run.Layout).Result.Count!=0 || warnings.Count!=1)
            throw new Exception("Interrupted session changed or lost after a failed write");
    }

    static void FullQueue(string path,RunInfo run,bool concurrent)
    {
        var warnings=new System.Collections.Concurrent.ConcurrentQueue<string>();
        var next=run with {Id="next"};
        var lap=new LapResult(2,"Manual",63,true,20,21,22);
        using(var db=new TelemetryStore(path,warnings.Enqueue))
        {
            db.Start(run);
            if(db.Runs().Result.Single()!=run) throw new Exception("Initial telemetry unavailable");
            using var blocker=new SqliteConnection(new SqliteConnectionStringBuilder{
                DataSource=Path.Combine(path,TelemetryStore.FileName),Pooling=false}.ToString());
            blocker.Open();
            using var held=blocker.BeginTransaction(deferred:false);
            // SQLite can hold one write in flight outside the 256 queued slots.
            if(concurrent)
                Parallel.For(0,512,i=>db.Brief(run.Id,i.ToString()));
            else
                // Submit the lap next so a late dequeue cannot admit a gap.
                for(int tick=1;tick<=257;tick++) db.Sample(run.Id,[new TracePoint{Tick=tick}]);
            db.Lap(run.Id,lap);
            db.Start(next);
            db.Sample(next.Id,[new TracePoint{Tick=12}]);
            db.Brief(next.Id,"dropped");
            db.SaveLine(next.Layout,1,"dropped");
            var proposal=db.SavePlan(next.Layout,"retained");
            var retiring=db.SavePlan("previous","old");
            var revoked=db.SavePlan("previous","{}");
            if(proposal.IsCompleted || retiring.IsCompleted || revoked.IsCompleted)
                throw new Exception("Plan acknowledged while another writer held the database");
            db.Verdicts(next.Id,[new(1,2,7,"dropped")]);
            var pending=db.Runs();
            if(!db.Available || pending.IsCompleted)
                throw new Exception("Sample pressure closed recording or bypassed pending writes");
            held.Rollback();
            if(!pending.Wait(TimeSpan.FromSeconds(4)) || !pending.Result.SequenceEqual([next,run]))
                throw new Exception("Reserved read missed a run header or stalled after unlock");
            if(!proposal.Result || !retiring.Result || !revoked.Result)
                throw new Exception("Plans lost to ordinary sample pressure");
            db.Sample(next.Id,[new TracePoint{Tick=24}]);
            db.Brief(next.Id,"resumed");
            db.SaveLine(next.Layout,2,"resumed");
            db.Verdicts(next.Id,[new(1,2,7,"resumed")]);
        }
        using var reopen=new TelemetryStore(path,warnings.Enqueue);
        var saved=reopen.Load(run).Result;
        var resumed=reopen.Load(next).Result;
        int count=concurrent?saved.Briefings.Length:saved.Samples.Length;
        bool intact=concurrent?saved.Briefings.Distinct().Count()==count:
            saved.Samples.Select(s=>s.Tick).SequenceEqual(Enumerable.Range(1,count));
        if(count is <256 or >257 || !intact ||
            !saved.Laps.SequenceEqual([lap]) || !reopen.Runs().Result.SequenceEqual([next,run]))
            throw new Exception($"Pressure changed accepted data ({count} batches), lap or run headers");
        var lines=reopen.Lines(next.Layout).Result;
        if(resumed.Samples.Single().Tick!=24 || resumed.Briefings.Single()!="resumed" ||
            resumed.Verdicts.Single().Text!="resumed" || lines.Count!=2 || lines[0]!="retained" || lines[2]!="resumed" ||
            reopen.Lines("previous").Result[0]!="{}" ||
            !warnings.SequenceEqual(["Telemetry queue full. Some data could not be saved."]))
            throw new Exception("Ordinary batches did not resume cleanly after pressure · "+string.Join(" | ",warnings));
        Console.WriteLine($"Telemetry pressure · concurrent={concurrent} · {count} batches, lap, both headers and resumed data retained");
    }

    static void CriticalOverflow(string path,RunInfo run)
    {
        var warnings=new List<string>();
        var rejected=run with {Id="missing-header"};
        using(var db=new TelemetryStore(path,warnings.Add))
        {
            db.Start(run);
            if(db.Runs().Result.Single()!=run) throw new Exception("Initial telemetry unavailable");
            using var blocker=new SqliteConnection(new SqliteConnectionStringBuilder{
                DataSource=Path.Combine(path,TelemetryStore.FileName),Pooling=false}.ToString());
            blocker.Open();
            using var held=blocker.BeginTransaction(deferred:false);
            // Exhaust both the 256 regular slots and the 128 reserved slots,
            // including the possible in-flight lap, before another run starts.
            for(int i=1;i<=385;i++) db.Lap(run.Id,new(i,"AI",63,true,20,21,22));
            db.Start(rejected);
            db.Lap(rejected.Id,new(1,"AI",63,true,20,21,22));
            db.Sample(rejected.Id,[new TracePoint{Tick=12}]);
            var fallback=db.Runs();
            if(db.Available || !fallback.IsCompletedSuccessfully || fallback.Result.Length!=0)
                throw new Exception("Critical overflow left recording open or stranded a read");
        }
        using var reopen=new TelemetryStore(path,warnings.Add);
        var laps=reopen.Load(run).Result.Laps;
        var orphan=reopen.Load(rejected).Result;
        if(laps.Length is <384 or >385 || !laps.Select(l=>l.Number).SequenceEqual(Enumerable.Range(1,laps.Length)) ||
            reopen.Runs().Result.Single()!=run || orphan.Laps.Length!=0 || orphan.Samples.Length!=0 ||
            !warnings.SequenceEqual(["Telemetry queue full. Recording stopped to preserve queued data."]))
            throw new Exception($"Critical overflow damaged the prefix ({laps.Length} laps) or admitted an orphan · "+
                string.Join(" | ",warnings));
        Console.WriteLine($"Telemetry critical overflow · {laps.Length} ordered laps retained, no orphan");
    }
}
