using System;
using V = System.Numerics.Vector2;

namespace TrackLab;

public enum TrackFlag
{
    None, Green, Yellow, DoubleYellow, Red, Striped, Blue, White,
    Warning, Mechanical, Black, Chequered
}

public enum WheelDamage { Intact, Torn, Detached }

/// <summary>Single-car control. Traffic flags are also available in the marshal guide.</summary>
public sealed partial class HotLap
{
    public TrackFlag Flag { get; private set; }
    /// <summary>Sector of the incident, held even after the car crosses the next timing gate.</summary>
    public int YellowSector { get; private set; }
    public bool FinishRequested { get; private set; }
    public int Damage { get; private set; }
    public int ImpactCount { get; private set; }
    public float ImpactSpeed { get; private set; }
    public float ImpactSide { get; private set; }
    /// <summary>FL, FR, RL, RR indexed from zero. A torn tyre leaves the rim in place.</summary>
    public WheelDamage Wheel(int index) => _wheels[index];
    /// <summary>Newly damaged wheel on the latest barrier strike, or -1.</summary>
    public int ImpactWheel { get; private set; } = -1;
    /// <summary>Struck corner even when a cosmetic dent leaves the wheel intact.</summary>
    public int ImpactCorner { get; private set; } = -1;
    public bool HasTornTyre { get; private set; }
    public bool HasLostWheel { get; private set; }
    public bool RedStop => _stoppage == TrackFlag.Red;
    public bool NeedsRecovery => RedStop;
    /// <summary>Leave an immobilised car in place until the scene completes its tow and calls ResetCar.</summary>
    public bool ExternalRecovery { get; set; }
    readonly WheelDamage[] _wheels = new WheelDamage[4];
    float _wheelPull, _redTime;
    public int RedLights => _state==State.Box ? Math.Clamp(1+(int)((2-_wait)*2.8f),1,5) : 0;
    public bool GreenLight => Flag==TrackFlag.Green;
    public float DebrisSeconds { get; private set; }
    float _hazardTime, _limitsTime, _wrongWay, _clearTime, _slowTime, _impactCooldown;
    int _debrisSector;
    TrackFlag _hazard, _stoppage;
    bool _offTrack;
    public void FinishLap()
    {
        if (!IsPractice && HasPit && _state==State.Running && !PitRequested) FinishRequested=true;
    }

    private void ResetSignals()
    {
        _hazardTime=_limitsTime=_wrongWay=_clearTime=_slowTime=_impactCooldown=0;
        DebrisSeconds=0;
        YellowSector=_debrisSector=0;
        _hazard=_stoppage=Flag=TrackFlag.None;
        _offTrack=FinishRequested=false;
        Damage=0;
        CrashSlip=0;
        RepairMechanics();
        Array.Clear(_wheels);
        ImpactCorner=ImpactWheel=-1;
        HasLostWheel=HasTornTyre=false;
        _wheelPull=_redTime=0;
        ImpactSpeed=ImpactSide=0;
    }

    private void Hazard(TrackFlag flag,float seconds)
    {
        if (_stoppage!=TrackFlag.None) return;
        if (_hazardTime>0 && _hazard==TrackFlag.DoubleYellow && flag!=_hazard) return;
        _hazard=flag;
        if(flag!=TrackFlag.Striped || DebrisSeconds==0) ShowFlag(flag);
        _hazardTime=seconds;
    }

    public void BoardHit() => Hazard(TrackFlag.Striped,2.4f);

    // Keep a separate timer. A second strike may extend the clear-up, but
    // a loose marker must never displace a stoppage or double yellow.
    public void ReportDebris(float seconds,float? roadDistance=null)
    {
        if(!float.IsFinite(seconds) || seconds<0 || IsPractice || _state!=State.Running || RedStop) return;
        if(seconds==0)
        {
            if(DebrisSeconds>0) _clearTime=1.6f;
            DebrisSeconds=0;
            return;
        }
        if(DebrisSeconds==0)
            _debrisSector=SectorAt(roadDistance is float d && float.IsFinite(d) ? d : _road.Distance);
        DebrisSeconds=Math.Max(DebrisSeconds,seconds);
        if(Flag is not (TrackFlag.DoubleYellow or TrackFlag.Chequered or TrackFlag.Black))
            ShowFlag(TrackFlag.Yellow);
    }

    private int SectorAt(float distance)
    {
        float progress=Wrap(distance-_layout.StartDistance);
        return progress<_line.Sectors[0]?1:progress<_line.Sectors[1]?2:3;
    }

    private void ShowFlag(TrackFlag next)
    {
        if(next is TrackFlag.Yellow or TrackFlag.DoubleYellow)
        {
            if(YellowSector==0)
                YellowSector=DebrisSeconds>0?_debrisSector:SectorAt(_road.Distance);
        }
        else
        {
            // Stopping or pointing the wrong way can clear without a
            // timed hazard. Give those cases a visible green release too.
            if(YellowSector!=0 && next==TrackFlag.None && _state==State.Running)
            {
                _clearTime=1.6f;
                next=TrackFlag.Green;
            }
            YellowSector=0;
        }
        Flag=next;
    }

    float NormalSpeed(V normal) =>
        Math.Abs(V.Dot(normal,Forward*_velocity+SurfaceMap.Right(Forward)*SideSpeed));

    private void BarrierHit(V normal)
    {
        // Use the velocity into the barrier. A fast glancing rub is a different
        // event from hitting squarely at the same speed.
        float normalSpeed=NormalSpeed(normal);
        if(normalSpeed<1.6f || _impactCooldown>0 || RedStop) return;
        ++ImpactCount;
        _impactCooldown=.45f;
        ImpactSpeed=normalSpeed;
        ImpactSide=V.Dot(normal,SurfaceMap.Right(Forward));
        ImpactWheel=-1;
        // A shallow sideswipe loads the rear first when turning away.
        float front=V.Dot(normal,Forward);
        bool rear=front<0 || (front<.52f && Steering*ImpactSide<-.1f);
        int index=(rear?2:0)+(ImpactSide<0?0:1);
        ImpactCorner=index;
        var (damage, wheel, secondary, severe)=_car.Impact(normalSpeed,ImpactSide);
        if(damage==0) { Hazard(TrackFlag.Yellow,2); return; }
        Damage=Math.Min(4,Damage+damage);
        _aero=_aero.Strike(_class,normalSpeed/_car.ImpactResistance,rear);
        if(!rear && FrontPanelLost && normalSpeed>=_car.ImpactResistance*17)
            CoolingDamaged=true;
        ImpactStress(normalSpeed,index,severe);
        if(wheel!=WheelDamage.Intact)
        {
            if(wheel>_wheels[index])
            {
                ImpactWheel=index;
                _wheels[index]=wheel;
            }
            int neighbour=index^(Math.Abs(ImpactSide)>.66f?2:1);
            if(secondary>_wheels[neighbour]) _wheels[neighbour]=secondary;
            RecalculateWheels();
        }
        Hazard(TrackFlag.DoubleYellow,3);
        if(severe || Damage>=4 || SuspensionBroken) _stoppage=TrackFlag.Red;
        if(HasPit) RequestPit();
        ReportDamage(false);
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
        if(DebrisSeconds>0)
        {
            DebrisSeconds=Math.Max(0,DebrisSeconds-dt);
            if(DebrisSeconds==0) _clearTime=1.6f;
        }
        // A serious incident needs a local double yellow before a session stop
        // or a mechanical flag. Never cover that warning with a timing message.
        ShowFlag((_hazardTime>0 && _hazard==TrackFlag.DoubleYellow) ? _hazard :
            _stoppage!=TrackFlag.None ? _stoppage :
            _slowTime>2.5f ? TrackFlag.DoubleYellow :
            DebrisSeconds>0 && _hazard!=TrackFlag.Chequered ? TrackFlag.Yellow :
            _hazardTime>0 ? _hazard :
            off || _wrongWay>.4f ? TrackFlag.Yellow :
            Damage>0 && _state!=State.Arriving ? TrackFlag.Mechanical :
            _slowTime>.75f ? TrackFlag.White :
            _clearTime>0 ? TrackFlag.Green :
            _limitsTime>0 ? TrackFlag.Warning : TrackFlag.None);
    }
}
