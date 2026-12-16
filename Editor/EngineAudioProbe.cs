using Godot;
using System;
using System.Threading.Tasks;

namespace TrackLab;

public partial class TrackAudio
{
    // --smoke --engine-probe isolates the motor fader. Measure after the
    // broadcast bus limiter, including both recorded and generated voices.
    internal async Task VerifyEngines()
    {
        int bus=AudioServer.GetBusIndex(RaceBus);
        int slot=AudioServer.GetBusEffectCount(bus);
        float rate=AudioServer.GetMixRate();
        using var capture=new AudioEffectCapture { BufferLength=2 };
        AudioServer.AddBusEffect(bus,capture);
        try
        {
            Mix(1,0,0,0,0);
            foreach(var type in Enum.GetValues<CarClass>())
            {
                Start(type);
                var steady=await Measure("cruise",.2f,3,.84f);
                var loaded=await Measure("loaded",1,3,.84f);
                await Measure("shift",1,4,.63f,true);
                await Measure("lift",0,4,.63f);
                if(loaded.rms<steady.rms*1.25 || loaded.bass<steady.bass*1.2 || loaded.edge<steady.edge*1.1)
                    throw new InvalidOperationException($"{type} engine lacks contrast at matched rpm");
            }
            GD.Print("Engine audio probe passed");
        }
        finally
        {
            Stop();
            AudioServer.RemoveBusEffect(bus,slot);
        }

        async Task<(double rms,double bass,double edge)> Measure(string state,float throttle,int next,float rpm,bool transient=false)
        {
            ulong start=Time.GetTicksMsec(),last=start;
            bool measuring=transient;
            capture.ClearBuffer();
            while(!measuring || capture.GetFramesAvailable()<rate*.42f)
            {
                await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                ulong now=Time.GetTicksMsec();
                if(now-start>4000) throw new InvalidOperationException("Engine probe needs an active audio mixer");
                if(now==last) continue;
                FollowMotor(next,rpm,throttle,0,35,(now-last)*.001f);
                last=now;
                if(!measuring && now-start>380)
                {
                    capture.ClearBuffer();
                    measuring=true;
                }
            }
            int n=capture.GetFramesAvailable();
            double energy=0,bass=0,edge=0,peak=0,low=0,mid=0;
            double a=1-Math.Exp(-Math.Tau*125/rate), b=1-Math.Exp(-Math.Tau*900/rate);
            foreach(var pair in capture.GetBuffer(n))
            {
                double x=(pair.X+pair.Y)*.5;
                low+=a*(x-low);
                mid+=b*(x-mid);
                energy+=x*x;
                bass+=low*low;
                edge+=(x-mid)*(x-mid);
                peak=Math.Max(peak,Math.Max(Math.Abs(pair.X),Math.Abs(pair.Y)));
            }
            double Db(double power)=>10*Math.Log10(power/n+1e-12);
            GD.Print($"{model} {state} RMS {Db(energy):F1}, bass {Db(bass):F1}, edge {Db(edge):F1} dBFS, peak {peak:F3}");
            if(!double.IsFinite(energy) || peak>.86 || Db(energy)<-38)
                throw new InvalidOperationException($"{model} {state} outside expected level");
            return (Math.Sqrt(energy/n),Math.Sqrt(bass/n),Math.Sqrt(edge/n));
        }
    }
}
