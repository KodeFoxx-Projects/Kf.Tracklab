using Godot;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace TrackLab;

public partial class Studio
{
    void DrawLoadingSample()
    {
        if(bootStep==-1) DrawLoadOverlay("Starting TrackLab",0,0);
        else if(bootStep==-2) DrawLoadOverlay("Building the circuit",0,0,loadingBrief?.Title);
        else DrawLoadOverlay(LoadingPasses[5],8,LoadingPasses.Length+2);
    }

    async Task VerifyLoading(Func<Task> frame,Func<string,Task> capture)
    {
        void Check(bool ok,string detail)
        {
            if(!ok) throw new InvalidOperationException("Loading screen · "+detail);
        }
        bool graphics=DisplayServer.GetName()!="headless";
        var custom=examples[0].Copy();
        custom.Name="West Ridge Club";
        var fitted=Geometry.Build(custom);
        var original=DescribeCircuit(custom,fitted);
        Check(original.Highlight!=null && original.Fact.Contains("Turn ") && original.Stats.Contains("15 turns"),"custom turn");
        custom.Points[0]=custom.Points[0] with {Radius=19};
        custom.Width=13;
        var changed=DescribeCircuit(custom,Geometry.Build(custom));
        Check(changed.Stats!=original.Stats && changed.Fact!=original.Fact,"edited layout");
        var draft=new Circuit();
        Check(DescribeCircuit(draft,Geometry.Build(draft)).Fact.Length>0,"empty draft");
        draft.Points=[new(0,0,10),new(100,0,10)];
        Check(DescribeCircuit(draft,Geometry.Build(draft)).Fact.Contains("100 m"),"straight");
        custom.PreviewTitle="Secret";
        var hidden=DescribeCircuit(custom,fitted);
        Check(hidden.Title=="Private circuit" && hidden.Outline.Length==0 && hidden.Stats=="","private circuit");
        for(int batch=0;batch<3;batch++)
        {
            var seen=new HashSet<int>();
            for(int i=0;i<LoadingReels.Length;i++)
            {
                int next=NextLoadingShot();
                Check(next!=loadingIndex && seen.Add(next),"repeated view");
                loadingIndex=next;
            }
        }
        bootStep=-1;
        BeginLoadingVisual(0,true);
        Check(loadingMovie==null && CurrentLoadingFrame()!=null,"still fallback");
        await capture("Loading-Boot");
        for(int i=0;i<LoadingReels.Length;i++)
        {
            bootStep=i==1?-2:-3;
            Check(ResourceLoader.Exists(LoadingPath+i+".ogv"),"missing clip "+i);
            BeginLoadingVisual(i);
            if(i==1) loadingBrief=changed;
            Check(loadingPoster?.GetSize()==new Vector2(1280,800),"poster size "+i);
            if(!graphics) continue;
            ulong deadline=Time.GetTicksMsec()+3500;
            while(loadingMovie?.StreamPosition<.16 && Time.GetTicksMsec()<deadline) await frame();
            Check(loadingMovie is {Loop:true,StreamPosition:>=.16} && CurrentLoadingFrame()!=loadingPoster,
                "no video frame "+i);
            await capture("Loading-"+i);
        }
        if(graphics && Array.Exists(OS.GetCmdlineUserArgs(),s=>s=="--hold-load"))
        {
            double previous=0;
            bool looped=false;
            ulong deadline=Time.GetTicksMsec()+7000;
            while(Time.GetTicksMsec()<deadline)
            {
                QueueRedraw();
                await frame();
                double now=loadingMovie!.StreamPosition;
                if(previous>4 && now<previous) { looped=true; break; }
                previous=now;
            }
            Check(looped,"no loop");
            GD.Print("Prolonged loading playback loop passed");
        }
        bootStep=0;
        StopLoadingVisual();
        int calls=0;
        BeginBoot(()=>calls++,()=>calls++);
        for(int tick=0;tick<10 && bootStep!=0;tick++) await frame();
        Check(bootStep==0 && calls==2,"staged startup");
        BeginLoadingFade();
        loadingFade=1;
        await frame();
        Check(loadingMovie==null && loadingPoster==null && loadingFade==0,"fade cleanup");
        GD.Print($"Verified {LoadingReels.Length} loading views, three shuffles, fallback and release");
    }
}
