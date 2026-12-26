using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;
using static System.FormattableString;

namespace TrackLab;

public partial class Studio
{
    // --smoke --library-idle-probe in a new process per input and size.
    // Time a real home menu, first and repeated library opening, then idle
    // separately. Do not write console output during the observation.
    async Task VerifyLibraryIdle(Func<Task> frame)
    {
        void Check(bool success,string label)
        {
            if(!success) throw new InvalidOperationException("Library idle · "+label);
        }
        Check(isolated && DisplayServer.GetName()!="headless","rendered isolated profile required");
        bool pad=OS.GetCmdlineUserArgs().Contains("--library-pad");
        SetProcessInput(false);
        var win=GetWindow();
        bool soak=OS.GetCmdlineUserArgs().Contains("--library-soak");
        selectedPad=pad?3:-1;
        usingPad=pad;
        void Press(Key key,JoyButton button)
        {
            if(pad)
            {
                using var ev=new InputEventJoypadButton{Device=3,ButtonIndex=button,Pressed=true};
                Check(HandlePad(ev),"button "+button);
                ev.Pressed=false;
                HandlePad(ev);
            }
            else
            {
                using var ev=new InputEventKey{Keycode=key,Pressed=true};
                _Input(ev);
                ev.Pressed=false;
                _Input(ev);
            }
        }
        var copy=ProjectStore.NewLayout(airfield[1]);
        copy.Name="Apron sprint";
        copy.Width+=2;
        copy.Points[1]=copy.Points[1] with { Elevation=copy.Points[1].Elevation+3 };
        var results=new List<string>();
        var spans=new ulong[32768];

        ulong pre=0,post=0;
        void Pre()=>pre=Time.GetTicksUsec();
        void Post()=>post=Time.GetTicksUsec();
        Welcome();
        for(int i=0;i<15;i++) await frame();
        Check(stockCards.Count==examples.Length+airfield.Length+city.Length+snetterton.Length+1,"stock previews");
        RenderingServer.Singleton.FramePreDraw+=Pre;
        RenderingServer.Singleton.FramePostDraw+=Post;
        results.Add($"LIBRARY_TIMING input={(pad?"pad":"keys")} window={win.Size} viewport={GetViewportRect().Size} mode={win.Mode} stock={stockCards.Count}");
        async Task Sample(string label,int millis,bool open=false)
        {
            int n=0,slow=0,gc=GC.CollectionCount(0),start=Engine.GetFramesDrawn();
            bool active=true;
            ulong peak=0,process=0,ui=0,draw=0,gap=0,other=0,action=0,ready=0;

            ulong begin=Time.GetTicksUsec(),prev=begin;
            if(open)
            {
                Press(Key.Enter,JoyButton.A);
                action=Time.GetTicksUsec()-begin;
                Check(dialog==Dialog.Library && FrameScene=="Library","opened");
            }
            do
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                ulong now=Time.GetTicksUsec(),dt=now-prev;
                if(libraryOpened==0 && ready==0) ready=now-begin;
                if(dt>=50_000) slow++;
                if(dt>peak)
                {
                    peak=dt;
                    process=frameTimings.Current.Process;
                    ui=frameTimings.Current.Ui;
                    draw=post>pre && pre>=prev?post-pre:0;
                    gap=now>=post && post>prev?now-post:0;
                    other=dt-Math.Min(dt,ui+process);
                }
                spans[n++]=dt;
                prev=now;
                active&=win.HasFocus()&&focused;
                Check(n<spans.Length && now-begin<82_000_000,"observation timed out");
            } while((prev-begin)<(ulong)millis*1000 || libraryOpened!=0);
            Array.Sort(spans,0,n);
            // The intervals and engine boundaries are wall times, not GPU timings.
            results.Add(Invariant($"LIBRARY_TIMING {label} n={n} renders={Engine.GetFramesDrawn()-start} active={active}")+
                Invariant($" action={action*.001:F2} ready={(open?ready:0)*.001:F2} p95={spans[(n*95+99)/100-1]*.001:F2}")+
                Invariant($" max={peak*.001:F2} slow={slow} gc={GC.CollectionCount(0)-gc}")+
                Invariant($" process={process*.001:F2} ui={ui*.001:F2} between={other*.001:F2} draw={draw*.001:F2} gap={gap*.001:F2}"));
        }
        try
        {
            await Sample("menu",1400);
            for(int pass=0;pass<4;pass++)
            {
                if(pass==2) store.Save(copy);
                await frame();
                Check(home && dialog==Dialog.None,"at menu");
                Rect2 target=new(72,Size.Y/2+183,336,52);
                for(int n=0;n<12 && (!pad && !keyboardFocus || FocusedTarget().Area!=target);n++)
                {
                    Press(Key.Tab,JoyButton.DpadDown);
                    await frame();
                }
                Check(FocusedTarget().Area==target,"library focus");
                string phase=pass switch { 0=>"stock",1=>"warm",2=>"custom",_=>"cached" };
                await Sample(phase+"-open",250,true);
                Check(PostcardsReady && failedCards.Count==0 && PostcardRenders==(pass<=1?0:1),"card readiness");
                Check(targets.Count(t=>t.Hint.StartsWith("Open circuit  ·  ",StringComparison.Ordinal) ||
                     t.Hint.StartsWith("Explore ",StringComparison.Ordinal))==12,"twelve visible venue cards");
                await Sample(phase+"-idle",pass==1?(soak?65500:10400):2400);
                Check(dialog==Dialog.Library && PostcardRenders==(pass<=1?0:1),"stable idle");
                Press(Key.Escape,JoyButton.B);
                await frame();
                Check(home && dialog==Dialog.None && FrameScene=="Menu","back");
            }
        }
        finally
        {
            RenderingServer.Singleton.FramePreDraw-=Pre;
            RenderingServer.Singleton.FramePostDraw-=Post;
        }
        GD.Print(string.Join("\n",results));
        GD.Print("Library idle passed");
    }
}
