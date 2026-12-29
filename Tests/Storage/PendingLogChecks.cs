using TrackLab;

internal static class PendingLogChecks
{
    sealed class SlowFile(string path) : FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.Read)
    {
        public readonly ManualResetEventSlim Started = new(), Release = new();
        public bool Fail, Durable;
        public override void Flush(bool durable)
        {
            Started.Set();
            if(!Release.Wait(TimeSpan.FromSeconds(10)) || Fail) throw new IOException("Synthetic flush failure");
            base.Flush(durable);
            Durable |= durable;
        }
    }

    static void Check(bool success,string label)
    {
        if(!success) throw new InvalidOperationException("Run log queue: "+label);
    }

    public static void Run(string root)
    {
        using(var slow=new SlowFile(Path.Combine(root,"tracklab-20261222T120000.0000000Z-0123456789abcdef0123456789abcdef.jsonl")))
        using(var log=new RunLog(slow))
        {
            try
            {
                log.Write("tyres","on kerb");
                Check(slow.Started.Wait(TimeSpan.FromSeconds(5)),"writer started");
                log.Write("library","open=1 firstDrawMs=3.13");
                // A slow disk must not stall the impact or its marshal call.
                var incident=Task.Run(()=>
                {
                    log.Write("briefing","Damage");
                    log.Write("impact","Front left");
                    log.Write("radio","Double yellow");
                    log.Write("flag","DoubleYellow");
                    log.Write("event","driver=AI phase=STOPPING lap=1");
                    log.Write("ghost","state=Off · source=none · lap=1");
                    log.Write("recovery","Flatbed prepared");
                    log.Write("pit","service complete");
                    log.Write("pit","driver=AI phase=OUT LAP");
                    log.Write("briefing","Tyre change · Soft");
                    log.Write("event","Paused");
                    log.Write("camera","Pit TV ended · Chase");
                    log.Write("stunt","Force crash confirmed · seed=1");
                    log.Write("event","Resumed");
                    log.Write("preparation","Tyres ready");
                    log.Write("sector","S3");
                    log.Write("lap","Lap 1");
                });
                Check(incident.Wait(2000),"incident waits for disk");
                for(int i=18;i<64;i++) log.Write("sample",i.ToString());
                Check(log.Revision==65 && log.Snapshot()[1].Kind=="library" && log.Snapshot().Last().Message=="63","live feed while blocked");
                var full=Task.Run(()=>log.Write("fps-dip","65"));
                Check(!full.Wait(50),"pressure bounded");
                slow.Release.Set();
                Check(full.Wait(5000),"pressure drains");
                log.Write("error","barrier");
                Check(log.Snapshot().SequenceEqual(RunLog.ReadRecent(slow.Name)),"error flushed in order");
                Check(!log.Failed,"unexpected write failure");
            }
            finally { slow.Release.Set(); }
        }
        const string cue="Intro CityOrbit at 10.516s · cue 10.500s";
        foreach(string kind in new[]{"event","error","fatal","exception","crash"})
        {
            using var slow=new SlowFile(Path.Combine(root,kind+".jsonl"));
            using var log=new RunLog(slow);
            try
            {
                log.Write("event",cue);
                Check(slow.Started.Wait(TimeSpan.FromSeconds(5)),"cue arrived");
                log.Write("radio","PIT WALL · takecare_3");
                Check(log.Snapshot().Length==2 && !log.Failed,"cue and radio stay responsive");
                using var entering=new ManualResetEventSlim();
                var urgent=Task.Run(()=>{ entering.Set(); log.Write(kind,kind=="event"?"Intro started":cue); });
                Check(entering.Wait(5000) && !urgent.Wait(50),"critical rows wait for earlier cues");
                slow.Release.Set();
                Check(urgent.Wait(5000) && slow.Durable==(kind!="event"),"critical row is durable on return");
                using var reader=new StreamReader(File.Open(slow.Name,FileMode.Open,FileAccess.Read,FileShare.ReadWrite));
                var lines=reader.ReadToEnd().Split('\n',StringSplitOptions.RemoveEmptyEntries);
                Check(lines.Length==3 && lines[0].Contains("CityOrbit") && lines[1].Contains("takecare_3") &&
                    lines[2].Contains($"\"kind\":\"{kind}\""),"cue, radio, barrier order");
            }
            finally { slow.Release.Set(); }
        }
        using(var failed=new SlowFile(Path.Combine(root,"fail.jsonl")){Fail=true})
        using(var log=new RunLog(failed))
        {
            failed.Release.Set();
            log.Write("tyres","blocked");
            log.Write("sample","sample");
            log.Write("marker","after");
            Check(log.Failed && log.FlushedPath()==null && log.Snapshot().Length==3,"local fallback");
        }
        foreach(bool shutdown in new[]{false,true})
        {
            using var slow=new SlowFile(Path.Combine(root,shutdown?"shutdown.jsonl":"read.jsonl"));
            using var log=new RunLog(slow);
            log.Write("sample","on track");
            Check(slow.Started.Wait(TimeSpan.FromSeconds(5)),"slow writer");
            try
            {
                log.Write("tyres","on grass");
                var barrier=Task.Run(()=>
                {
                    if(shutdown) log.Dispose();
                    else Check(log.FlushedPath()==slow.Name,"report path");
                });
                Check(!barrier.Wait(50),"no partial report or early exit");
                slow.Release.Set();
                Check(barrier.Wait(5000),"report or exit drain");
                using var reader=new StreamReader(File.Open(slow.Name,FileMode.Open,FileAccess.Read,FileShare.ReadWrite));
                var lines=reader.ReadToEnd().Split('\n',StringSplitOptions.RemoveEmptyEntries);
                Check(lines.Length==(shutdown?3:2) && lines[0].Contains("on track") && lines[1].Contains("on grass") &&
                    (!shutdown || lines[2].Contains("exit")),"ordered read and close");
            }
            finally { slow.Release.Set(); }
        }
        using(var absent=new RunLog(Path.Combine(root,"fail.jsonl"),deferSamples:true))
        {
            absent.Write("sample","sample");
            Check(absent.Failed && absent.FlushedPath()==null && absent.Snapshot().Length==1,"missing output fallback");
        }
        using var concurrent=new RunLog(Path.Combine(root,"queued"),deferSamples:true);
        Parallel.For(0,320,i=>concurrent.Write(i%7==0?"radio":"tyres","line "+i));
        Check(concurrent.Revision==320 && concurrent.Snapshot().SequenceEqual(
            RunLog.ReadRecent(concurrent.FlushedPath()!)),"parallel order and snapshot");
        for(int i=0;i<80;i++) concurrent.Write("stall","stall "+i);
        concurrent.Dispose();
        concurrent.Dispose();
        concurrent.Write("sample","ignored");
        var disk=RunLog.ReadRecent(concurrent.FilePath!);
        Check(disk.Length==401 && disk.Last().Kind=="exit" && disk.SequenceEqual(concurrent.Snapshot()),
            "drained once before exit");
        Console.WriteLine("Run log queue passed (blocked, full, failed, parallel, live report, cue, radio, critical, exit)");
    }
}
