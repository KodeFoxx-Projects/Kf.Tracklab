using System;
using V = System.Numerics.Vector2;

namespace TrackLab;

public enum TrackFlag
{
    None, Green, Yellow, DoubleYellow, Red, Striped, Blue, White,
    Warning, Mechanical, Black, Chequered
}

/// <summary>Single-car control. Traffic flags are also available in the marshal guide.</summary>
public sealed partial class HotLap
{
    public TrackFlag Flag { get; private set; }
    public bool FinishRequested { get; private set; }
    public int Damage { get; private set; }
    public int ImpactCount { get; private set; }
    public float ImpactSpeed { get; private set; }
    public float ImpactSide { get; private set; }
    public int RedLights => _state==State.Box ? Math.Clamp(1+(int)((2-_wait)*2.8f),1,5) : 0;
    public bool GreenLight => Flag==TrackFlag.Green;
    float _hazardTime, _limitsTime, _wrongWay, _clearTime, _slowTime, _impactCooldown;
    TrackFlag _hazard, _stoppage;
    bool _offTrack;
    public void FinishLap()
    {
        if (HasPit && _state==State.Running && !PitRequested) FinishRequested=true;
    }

    private void ResetSignals()
    {
        _hazardTime=_limitsTime=_wrongWay=_clearTime=_slowTime=_impactCooldown=0;
        _hazard=_stoppage=Flag=TrackFlag.None;
        _offTrack=FinishRequested=false;
        Damage=0;
        ImpactSpeed=ImpactSide=0;
    }

    private void Hazard(TrackFlag flag,float seconds)
    {
        if (_stoppage!=TrackFlag.None) return;
        if (_hazardTime>0 && _hazard==TrackFlag.DoubleYellow && flag!=_hazard) return;
        _hazard=Flag=flag;
        _hazardTime=seconds;
    }

    public void BoardHit() => Hazard(TrackFlag.Striped,2.4f);

    private void BarrierHit(V normal)
    {
        // Use the velocity into the barrier. A fast glancing rub is a different
        // event from hitting squarely at the same speed.
        float normalSpeed=Speed*Math.Abs(V.Dot(normal,Forward));
        if(normalSpeed<1.6f || _impactCooldown>0) return;
        ++ImpactCount;
        _impactCooldown=.45f;
        ImpactSpeed=normalSpeed;
        ImpactSide=V.Dot(normal,SurfaceMap.Right(Forward));
        if(normalSpeed<9) { Hazard(TrackFlag.Yellow,2); return; }
        Damage=Math.Min(4,Damage+(normalSpeed>=22?2:1));
        Hazard(TrackFlag.DoubleYellow,3);
        if(normalSpeed>39 || Damage>=4) _stoppage=TrackFlag.Red;
        if(HasPit) RequestPit();
    }

    private void UpdateSignals(float dt)
    {
        _impactCooldown=Math.Max(0,_impactCooldown-dt);
        if (_state is State.Box or State.Service) { Flag=TrackFlag.None; return; }
        if(_state==State.Departing) _clearTime=2;
        _clearTime=Math.Max(0,_clearTime-dt);
        _limitsTime=Math.Max(0,_limitsTime-dt);
        _slowTime=Speed<4 && _state==State.Running?_slowTime+dt:0;
        bool wrong=_state==State.Running && Speed>4 && V.Dot(_road.Forward,Forward)*MathF.Sign(_velocity)<-.5f;
        _wrongWay=wrong?_wrongWay+dt:0;
        if(_wrongWay>6 && _stoppage==TrackFlag.None) { _stoppage=TrackFlag.Black; RequestPit(); }
        bool off=_state==State.Running && Surface is Surface.Grass or Surface.Gravel;
        if(_offTrack && !off) { _clearTime=1.6f; _limitsTime=3.8f; }
        _offTrack=off;
        if(_hazardTime>0)
        {
            _hazardTime-=dt;
            if(_hazardTime<=0) _clearTime=1.6f;
        }
        // A serious incident needs a local double yellow before a session stop
        // or a mechanical flag. Never cover that warning with a timing message.
        Flag=(_hazardTime>0 && _hazard==TrackFlag.DoubleYellow) ? _hazard :
            _stoppage!=TrackFlag.None ? _stoppage :
            _hazardTime>0 ? _hazard :
            _slowTime>2.5f ? TrackFlag.DoubleYellow :
            off || _wrongWay>.4f ? TrackFlag.Yellow :
            Damage>0 && _state!=State.Arriving ? TrackFlag.Mechanical :
            _slowTime>.75f ? TrackFlag.White :
            _clearTime>0 ? TrackFlag.Green :
            _limitsTime>0 ? TrackFlag.Warning : TrackFlag.None;
    }
}
