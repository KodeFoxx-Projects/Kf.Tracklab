using TrackLab;

static class FrameTimingChecks
{
    static void Check(bool ok,string detail)
    {
        if(!ok) throw new Exception("Frame timing · "+detail);
    }

    public static void Run()
    {
        var frames=new FrameTimings();
        frames.NewSession();
        frames.First(FrameEvent.Wet);
        Check(frames.Begin(0,true)==null,"no startup gap");
        frames.End(3_000);
        frames.Current.Ui=1_000;
        var first=frames.Begin(16_000,true);
        Check(first is {Process:3_000,Ui:1_000,Between:12_000} &&
            first.Value.Events==(FrameEvent.Session|FrameEvent.Wet),"first wet frame");
        frames.End(18_000);
        frames.Mark(FrameEvent.Resume);
        Check(frames.Begin(32_000,true)==null,"resume input belongs to next frame");
        frames.End(34_000);
        Check(frames.Begin(48_000,true) is {Events:FrameEvent.Resume},"first resumed frame");
        frames.Mark(FrameEvent.Surface);
        frames.Current.Surface=103;
        frames.End(50_000);
        frames.Current.Ui=1_000;
        var slow=frames.Begin(378_000,true);
        Check(slow is {Surface:103,Process:2_000,Ui:1_000,Between:327_000} &&
            slow.Value.Describe().Contains("betweenMs=327.00"),"surface update and presentation gap");
        frames.End(379_000);
        Check(frames.Begin(539_000,true)==null,"slow-frame throttle");
        frames.Mark(FrameEvent.Crossing);
        frames.First(FrameEvent.GhostPlaying);
        frames.Current.Trace=330;
        frames.Current.Teaching=115;
        frames.Current.Guide=901;
        frames.Current.Ghost=82;
        frames.Current.Records=204;
        frames.End(540_000);
        var replay=frames.Begin(555_000,true);
        Check(replay is {Trace:330,Ghost:82,Records:204} &&
            replay.Value.Events==(FrameEvent.Crossing|FrameEvent.GhostPlaying) &&
            replay.Value.Describe().Contains("crossingTeachingMs=0.12 guideMs=0.90"),
            "first replay and record queue share a frame");
        frames.First(FrameEvent.GhostPlaying);
        frames.End(556_000);
        Check(frames.Begin(571_000,true)==null,"no duplicate playback measurement");
        frames.First(FrameEvent.GhostVisible);
        frames.End(576_000);
        Check(frames.Begin(587_000,true) is {Events:FrameEvent.GhostVisible},"overlap cleared later");
        frames.End(589_000);
        Check(frames.Begin(1_195_000,true) is {Events:FrameEvent.GhostVisible,Age:624_000,Between:606_000},
            "delayed first visibility stall");
        frames.End(1_196_000);
        frames.LoseFocus();
        Check(frames.Begin(3_000_000,true)==null,"ignore focus gap");
        frames.NewSession();
        frames.First(FrameEvent.GhostPlaying);
        frames.End(3_001_000);
        Check(frames.Begin(3_016_000,true)?.Events==(FrameEvent.Session|FrameEvent.GhostPlaying),
            "session resets first-use markers");
        long before=GC.GetAllocatedBytesForCurrentThread();
        for(ulong t=3_016_000;t<19_016_000;t+=16_000)
        {
            frames.End(t+1_000);
            Check(frames.Begin(t+16_000,true)==null,"normal frame");
        }
        Check(GC.GetAllocatedBytesForCurrentThread()==before,"no allocations on ordinary frames");
        frames.Mark(FrameEvent.Dispatch);
        frames.Current.Carrier=5_200;
        frames.Current.TowSound=610;
        frames.End(19_023_000);
        var tow=frames.Begin(19_090_000,true);
        Check(tow is {Events:FrameEvent.Dispatch,Process:7000,Between:67000} &&
            tow.Value.Describe().Contains("carrierMs=5.20 towSoundMs=0.61"),
            "dispatch frame includes nested audio without subtracting it twice");
    }
}
