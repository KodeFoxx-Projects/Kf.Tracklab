using Godot;
using System;
using System.Threading.Tasks;

namespace TrackLab;
public partial class Studio
{
    // --smoke --tyre-probe measures the actual output after the tyre limiter.
    // Requires a mixing audio driver. The vehicle stays still in the simulation.
    async Task VerifyTyreAudio()
    {
        int bus=AudioServer.GetBusIndex(TrackAudio.TyreBus);
        if(bus<1) throw new InvalidOperationException("Missing tyre audio bus");
        int slot=AudioServer.GetBusEffectCount(bus);
        using var capture=new AudioEffectCapture { BufferLength=1.5f };
        AudioServer.AddBusEffect(bus,capture);
        racePaused=true;
        sound.Silence(false);
        async Task Measure(string label,TyreContact contact,bool quiet=false)
        {
            // Let the previous layer release and clear the mixer's queued buffers.
            async Task Mix(ulong duration)
            {
                ulong last=Time.GetTicksMsec(), end=last+duration;
                while(last<end)
                {
                    await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                    ulong now=Time.GetTicksMsec();
                    if(now>last) sound.Follow(race,(now-last)*.001f,0,contact);
                    last=now;
                }
            }
            await Mix(420);
            capture.ClearBuffer();
            await Mix(385);
            // Virtualised runners can stall the mixer while the main thread continues.
            ulong cutoff=Time.GetTicksMsec()+3500;
            while(capture.GetFramesAvailable()<AudioServer.GetMixRate()*.3f && Time.GetTicksMsec()<cutoff)
                await Mix(50);
            int frames=capture.GetFramesAvailable();
            if(frames<AudioServer.GetMixRate()*.2f)
                throw new InvalidOperationException("Too few audio frames. Run with an active mixer.");
            double energy=0, peak=0;
            foreach(var pair in capture.GetBuffer(frames))
            {
                energy+=pair.LengthSquared();
                peak=Math.Max(peak,Math.Max(Math.Abs(pair.X),Math.Abs(pair.Y)));
            }
            double db=10*Math.Log10(energy/(2*frames)+1e-12);
            GD.Print($"Tyre audio {label} {db:F1} dBFS RMS, peak {peak:F3}, {frames} frames");
            if(!double.IsFinite(db) || peak>.72 || (quiet ? db > -65 : db < -36))
                throw new InvalidOperationException($"Unexpected level for {label}");
        }
        try
        {
            await Measure("asphalt",new(0,0,0,0,33),true);
            await Measure("one tyre on kerb",new(.25f,0,0,0,33));
            await Measure("two tyres on gravel",new(0,0,.5f,0,33));
            await Measure("two tyres on grass",new(0,.5f,0,0,33));
            await Measure("scrub",new(0,0,0,.75f,33));
            await Measure("stopped on kerb",new(.5f,0,0,0,0),true);
            sound.Silence(true);
            await Measure("mute",new(0,0,1,1,33),true);
        }
        finally
        {
            AudioServer.RemoveBusEffect(bus,slot);
            racePaused=false;
            sound.Silence(muted);
        }
    }
}
