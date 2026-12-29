using System;

namespace TrackLab;

public enum DriveAssist { Off, Sport, Assisted }

public sealed partial class HotLap
{
    // Pin the assistance policy to the session. A transient key press or
    // reconnect can change the input source, never the driving model.
    public DriveAssist Assist { get; init; }
    internal float AssistStrength => Assist switch
    {
        DriveAssist.Assisted=>1,
        DriveAssist.Sport=>.5f,
        _=>0
    };

    float keyGas,keyBrake;

    // Ramp only binary controls, at physics frequency. A pedal is already
    // proportional and can supply a larger command on the very same tick.
    internal (float Gas,float Brake) Pedals(float dt,bool gas,bool brake,float analogueGas,float analogueBrake)
    {
        if(AutoDrive || RedStop || StagingCrash)
        {
            keyGas=keyBrake=0;
            return (0,0);
        }
        float strength=AssistStrength;
        if(strength==0) return (gas?1:analogueGas,brake?1:analogueBrake);
        keyGas=gas?Math.Min(1,keyGas+dt/(.15f*strength)):0;
        keyBrake=brake?Math.Min(1,keyBrake+dt/(.075f*strength)):0;
        return (Math.Max(keyGas,analogueGas),Math.Max(keyBrake,analogueBrake));
    }
}
