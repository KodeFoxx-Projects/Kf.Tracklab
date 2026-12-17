using Godot;
using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;

namespace TrackLab;

public partial class Studio
{
    // Sample at the same idle scene every cycle. Collections are confined to
    // this isolated test so that allocator reserves and live data stay distinct.
    async Task VerifyMemory(Func<Task> frame)
    {
        if(!isolated) throw new InvalidOperationException("Needs a disposable profile");
        static long Read(Performance.Monitor metric)=>(long)Performance.GetMonitor(metric);
        using var process=Process.GetCurrentProcess();
        SetProcess(false);
        try
        {
            muted=true;
            SetQuality(2);
            Switch(examples.Single(t=>t.Name=="Circuit Zolder").Copy());
            world.Rebuild(track,layout,true);
            await frame();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            await frame();
            long before=Read(Performance.Monitor.MemoryStatic);
            int collections=GC.CollectionCount(0);
            long timer=Stopwatch.GetTimestamp();
            for(int i=0;i<16;i++) world.Rebuild(track,layout,true);
            long elapsed=Stopwatch.GetTimestamp()-timer;
            long after=Read(Performance.Monitor.MemoryStatic);
            GD.Print(FormattableString.Invariant($"MEM_REBUILD passes=16 nativeDelta={after-before} collections={GC.CollectionCount(0)-collections} ms={elapsed*1000d/Stopwatch.Frequency:F1}"));
            if(before>0 && after-before>8*1024*1024)
                throw new InvalidOperationException("More than 8 MiB pending after repeated mesh uploads");
            world.Rebuild(track,layout);
            long baselineNodes=0, baselineOrphans=0, baselineLive=0;
            for(int cycle=1;cycle<=10;cycle++)
            {
                long started=Stopwatch.GetTimestamp();
                long allocated=GC.GetTotalAllocatedBytes();
                foreach(var (name,kind,rain) in new[]{
                    ("Highbank Oval",CarClass.Truck,0),
                    ("Meadow Club",CarClass.Formula,0),
                    ("Circuit Zolder",CarClass.GT,3),
                    ("Circuit Zolder",CarClass.Formula,1)})
                {
                    GD.Print($"MEM_STAGE {cycle} {name} {kind} switch");
                    Switch(examples.Single(t=>t.Name==name).Copy());
                    femaleDriver=!femaleDriver;
                    if(carClass!=kind) SelectEstimateCar(kind);
                    conditions=rain;
                    SelectRunPlan(RunPlan.Push);
                    GD.Print($"MEM_STAGE {cycle} {name} {kind} setup");
                    PrepareRace();
                    StartSession();
                    if(rain>0)
                    {
                        PauseRace(true);
                        PreviewWeather(conditions);
                        ChangeSky();
                        PauseRace(false);
                    }
                    for(int i=0;i<600;i++)
                    {
                        TickSession(.05);
                        UpdateWeather(.05f);
                    }
                    await frame();
                    GD.Print($"MEM_STAGE {cycle} {name} {kind} teardown");
                    EndSession();
                    await frame();
                    if(GodotObject.IsInstanceValid(model)) throw new InvalidOperationException("Race car survived teardown");
                }
                recordWriter.Finish();
                if(telemetry!=null) await telemetry.Runs();
                long pending=Read(Performance.Monitor.MemoryStatic);
                double ms=Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                GC.Collect();
                GC.WaitForPendingFinalizers();
                await frame();
                long live=GC.GetTotalMemory(true);
                await frame();
                process.Refresh();
                long nodes=Read(Performance.Monitor.ObjectNodeCount);
                long orphans=Read(Performance.Monitor.ObjectOrphanNodeCount);
                long resources=Read(Performance.Monitor.ObjectResourceCount);
                long native=Read(Performance.Monitor.MemoryStatic);
                long video=Read(Performance.Monitor.RenderVideoMemUsed);
                long bytes=GC.GetTotalAllocatedBytes()-allocated;
                GD.Print(FormattableString.Invariant($"MEM_SAMPLE cycle={cycle} live={live} nodes={nodes} orphans={orphans} resources={resources} nativeBefore={pending} native={native} video={video} private={process.PrivateMemorySize64} allocated={bytes} ms={ms:F1}"));
                if(cycle==3) (baselineNodes,baselineOrphans,baselineLive)=(nodes,orphans,live);
                if(cycle==10 && (nodes>baselineNodes || orphans>baselineOrphans || live>baselineLive+8*1024*1024))
                    throw new InvalidOperationException("Retained nodes or more than 8 MiB of managed growth after warmup");
            }
            GD.Print("Memory probe passed · 40 stints in one process");
        }
        finally { SetProcess(true); }
    }
}
