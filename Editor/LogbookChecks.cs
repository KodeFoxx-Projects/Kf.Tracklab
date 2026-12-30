using Godot;
using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace TrackLab;

public partial class Studio
{
    bool measureLogDraw;
    long logDrawUs,logDrawBytes;

    // Keep the large fixture off the async state machine. Only the panel
    // should own the samples once this helper returns.
    [MethodImpl(MethodImplOptions.NoInlining)]
    WeakReference PopulateHistoryProbe()
    {
        TracePoint[] points=new TracePoint[72000];
        for(int i=0;i<points.Length;i++)
            points[i]=new(12*i,0,i,MathF.Cos(i*.001f),MathF.Sin(i*.001f),48+24*MathF.Sin(i*.01f),
                .4f,0,0,95,98,.3f,.04f,1,0,1.4f,0,true);
        detail=new(new("probe","layout","Zolder","Formula","Test","2026-01-01T10:00:00Z",BuildInfo.Id),
            points,[new(0,"AI",0,false,0,0,0)],[]);
        runHistory=[detail.Info]; lapIndex=0;
        lapTraces=HistoryChart.Group(points);
        (humanPasses,aiPasses)=HistoryPass.Read(detail);
        for(int i=1;i<4;i++)
        {
            var chart=new HistoryChart(detail,lapTraces,0,i);
            if(chart.Secondary.Length is <2 or >1038)
                throw new InvalidOperationException("Logbook: secondary trace");
        }
        return new WeakReference(points);
    }

    // Run in a disposable profile. Use the same frozen race HUD for every mode.
    // Time only the CPU work done by _Draw, not vsync or the previous GPU frame.
    async Task VerifyLogbook()
    {
        if(!isolated || playtest?.FilePath==null) throw new InvalidOperationException("Temporary profile required");
        void Check(bool success,string label)
        {
            if(!success) throw new InvalidOperationException("Logbook: "+label);
        }
        async Task Sample(string name,Action<int>? change=null)
        {
            int count=OS.GetCmdlineUserArgs().Contains("--short-logbook")?5:42;
            long[] times=new long[count],bytes=new long[count];
            for(int i=0;i<count;i++)
            {
                change?.Invoke(i);
                PollDesk(0);
                logDrawUs=-1;
                QueueRedraw();
                // An asynchronous archive can finish between the draw and
                // process signals. Wait for a real draw, without counting
                // vsync or the wait as layout work.
                for(int attempt=0;attempt<8 && logDrawUs<0;attempt++)
                    await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                Check(logDrawUs>=0,"missing draw "+name);
                times[i]=logDrawUs; bytes[i]=logDrawBytes;
            }
            GD.Print($"LOGBOOK {name}  first={times[0]}us  median={times.Skip(1).Order().ElementAt((count-1)/2)}us  p95={times.Skip(1).Order().ElementAt((count-2)*95/100)}us  allocated={bytes.Skip(1).Sum()/(count-1)}B/draw");
        }
        Switch(examples[5].Copy());
        muted=true;
        StartSession();
        SetProcess(false);
        string? fixturePath=null;
        try
        {
            string context=DrivingContext();
            var root=Path.GetDirectoryName(configPath)!;
            using(var archive=new RunLog(root))
            {
                fixturePath=archive.FilePath;
                for(int i=0;i<500;i++)
                {
                    string message=$"Lap {i} · "+context;
                    archive.Write("driver",message);
                    playtest.Write(i%7==0?"marker":"driver",message);
                }
            }
            measureLogDraw=true;
            await Sample("closed");
            Desk(0);
            Check(filtered.Length==500 && filtered[0].Message.Contains(context),"full unmodified text");
            await Sample("live");
            string partial=FitLabel("Zolder 🇧🇪   " + context,medium,12,120);
            Check(partial.EndsWith('…') && Measure(partial,12,medium)<=120,"long message fit");
            Check(FitLabel("🇧🇪"+context,medium,12,Measure("…",12,medium))=="…","split flag");
            await Sample("scroll",_=>ScrollLog(2));
            selectedLog=logOffset;
            var selectedEntry=filtered[selectedLog];
            playtest.Write("radio","New event");
            PollDesk(0);
            Check(selectedLog>=0 && filtered[selectedLog]==selectedEntry && selectedLog==logOffset,"scroll anchor moved");
            logFilter=MarksFilter; ApplyFilter(true);
            Check(filtered.Length>0 && filtered.All(e=>e.Kind=="marker"),"marker filter");
            logFilter=0;
            SelectLog(1);
            if(loadingRun!=null) await loadingRun;
            PollDesk(0);
            Check(filtered.Length==500,"archived run");
            await Sample("archive");
            PreviewPlaytest();
            await pendingReport!;
            PollDesk(0);
            Check(report!=null && report.Contains("F8 markers 0") && !report.Contains(context) && !copiedReport,
                "archived report must not include live markers or copy itself");
            CloseReport();
            SelectLog(0);
            PreviewPlaytest();
            await pendingReport!;
            PollDesk(0);
            Check(report!=null && report.Contains("F8 markers 72") && report.Contains(BuildInfo.Id) && !report.Contains(context),
                "read full launch beyond the 500-event ring");
            CloseReport();
            SelectLog(0); logPinned=true; deskOpen=false;
            await Sample("pinned");
            logPinned=false;
            EndSession();
            Welcome();
            Open(Dialog.Telemetry);
            var samples=PopulateHistoryProbe();
            await Sample("history",i=>pointer=Size/2+new Vector2(i-150,10));
            Check(historyChart!=null && historyChart.Samples.Length==72000 &&
                historyChart.Primary.Length<=1038 && historyChart.Map.Length<=1024,"bounded chart");
            Check(aiPasses.Length>0 && samples.IsAlive,"open panel owns history and passes");
            CancelDialog();
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            GC.Collect();
            Check(!samples.IsAlive && !loadingHistory && historyMap==null && runHistory.Length==0,
                "dismissed panel retained run data");
            GD.Print($"LOGBOOK history sample buffer · {72000L*Unsafe.SizeOf<TracePoint>()} B open · 0 B after dismissal");
            OpenHistory();
            var read=historyRead!.Token;
            CancelDialog();
            await telemetry!.Runs(); // Wait behind the abandoned request.
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            Check(read.IsCancellationRequested && historyRead==null && !loadingHistory &&
                runHistory.Length==0 && detail==null,"late request restored a dismissed run");
            Check(fittedLabels.Count<=FitCapacity && fittedOrder.Count==fittedLabels.Count,"bounded label cache");
        }
        finally
        {
            measureLogDraw=false;
            SetProcess(true);
            // Leave the actual launch log for the clean-shutdown check.
            if(fixturePath!=null) File.Delete(fixturePath);
        }
    }
}
