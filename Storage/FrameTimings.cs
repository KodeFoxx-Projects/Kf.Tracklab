using System;
using static System.FormattableString;

namespace TrackLab;

[Flags]
internal enum FrameEvent
{
    None=0, Startup=1, Session=2, Resume=4, Surface=8, Wet=16, Crossing=32,
    GhostLoaded=64, GhostPlaying=128, GhostVisible=256, ManualBest=512, Guide=1024,
    CarrierReady=2048, Dispatch=4096, Unload=8192, Control=16384
}

// Monotonic microseconds, supplied by the engine (or a scripted test).
// Process and UI are wall times inside Studio callbacks. The rest can include
// input dispatch, engine work, presentation, scheduling and waits. It is not
// a measure of GPU time. Named work below is nested inside Process.
internal struct FrameTiming
{
    internal FrameEvent Events;
    internal ulong Age, Total, Process, Ui, Surface, Trace, Ghost, Records, Teaching, Guide;
    internal ulong Carrier, TowSound;
    internal readonly ulong Between=>Total-Math.Min(Total,Process+Ui);

    internal readonly string Describe()=>Invariant(
        $"after={Events} ageMs={Age*.001:F1} frameMs={Total*.001:F2} processMs={Process*.001:F2} uiMs={Ui*.001:F2} betweenMs={Between*.001:F2} surfaceMs={Surface*.001:F2} crossingTraceMs={Trace*.001:F2} ghostMs={Ghost*.001:F2} recordQueueMs={Records*.001:F2} crossingTeachingMs={Teaching*.001:F2} guideMs={Guide*.001:F2} carrierMs={Carrier*.001:F2} towSoundMs={TowSound*.001:F2}");
}

internal sealed class FrameTimings
{
    internal FrameTiming Current;
    FrameEvent queued, recent, seen;
    ulong start, trigger, lastSlow;
    bool processing, active;

    internal void NewSession()
    {
        seen=FrameEvent.None;
        Mark(FrameEvent.Session);
    }

    internal void First(FrameEvent kind)
    {
        if((seen & kind)!=0) return;
        seen|=kind;
        Mark(kind);
    }

    // Input callbacks can run between frames. Attach those events to the
    // first process and draw that can show the change.
    internal void Mark(FrameEvent kind)
    {
        if(processing) Current.Events|=kind;
        else queued|=kind;
    }

    internal void LoseFocus()
    {
        active=false;
        queued=recent=FrameEvent.None;
    }

    // Return only a marked frame or a slow follow-up. No per-frame strings,
    // collections, console output or file I/O in the ordinary driving loop.
    internal FrameTiming? Begin(ulong now,bool focused)
    {
        FrameTiming? sample=null;
        if(active && focused)
        {
            Current.Total=now-start;
            bool marked=Current.Events!=FrameEvent.None;
            if(marked) { recent=Current.Events; trigger=start; lastSlow=0; }
            if(start-trigger>2_000_000) recent=FrameEvent.None;
            bool slow=Current.Total>=(recent==FrameEvent.None?150_000UL:50_000UL);
            if(marked || slow && (lastSlow==0 || now-lastSlow>=1_000_000))
            {
                if(slow) lastSlow=now;
                Current.Events=recent;
                Current.Age=recent==FrameEvent.None?0:now-trigger;
                sample=Current;
            }
        }
        start=now;
        active=focused;
        processing=true;
        Current=new FrameTiming{Events=queued};
        queued=FrameEvent.None;
        return sample;
    }

    internal void End(ulong now)
    {
        Current.Process=now-start;
        processing=false;
    }
}
