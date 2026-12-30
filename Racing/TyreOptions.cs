using System;

namespace TrackLab;

public enum TyreCompound { Soft, Medium, Hard, Intermediate, Wet, Standard }

public static class TyreOptions
{
    public static TyreCompound[] For(CarClass car) => car switch
    {
        CarClass.Formula => [TyreCompound.Soft, TyreCompound.Medium, TyreCompound.Hard, TyreCompound.Intermediate, TyreCompound.Wet],
        CarClass.GT or CarClass.ClioCup or CarClass.M2CS or CarClass.FunCup => [TyreCompound.Soft, TyreCompound.Hard, TyreCompound.Wet],
        CarClass.Truck or CarClass.MonsterTruck or CarClass.StadiumTruck => [TyreCompound.Standard, TyreCompound.Wet],
        _ => throw new ArgumentOutOfRangeException(nameof(car))
    };

    public static TyreCompound Default(CarClass car) => car switch
    {
        CarClass.Formula => TyreCompound.Medium,
        CarClass.GT or CarClass.ClioCup or CarClass.M2CS or CarClass.FunCup => TyreCompound.Hard,
        CarClass.Truck or CarClass.MonsterTruck or CarClass.StadiumTruck => TyreCompound.Standard,
        _ => throw new ArgumentOutOfRangeException(nameof(car))
    };

    internal static TyreCompound DrySet(CarClass car, RunPlan plan) =>
        plan == RunPlan.Qualifying && Default(car) != TyreCompound.Standard ? TyreCompound.Soft : Default(car);

    // Use the surface across the circuit, independent of the forecast or
    // the two (often much drier) wheel tracks under the car.
    internal static TyreCompound Recommended(CarClass car, float water, TyreCompound dry) => water switch
    {
        >= .75f => TyreCompound.Wet,
        >= .18f when car == CarClass.Formula => TyreCompound.Intermediate,
        >= .4f => TyreCompound.Wet,
        _ => dry
    };
}

// Tuning curves for the game. Wetness describes water on the track, not
// precipitation. Treaded compounds evacuate water but scrub and heat up
// quickly when driven on dry asphalt. The default dry setup has unit gains.
internal readonly record struct TyreSetup(float Grip, float Heating, float Wear, float Optimum)
{
    internal static TyreSetup Select(CarClass car, TyreCompound compound, float water)
    {
        float slick = 1 - water * (.62f - .10f * water);
        return compound switch
        {
            TyreCompound.Soft => new(1.045f * slick, 1.075f, 1.56f, 86),
            TyreCompound.Hard when car == CarClass.Formula => new(.963f * slick, .94f, .72f, 92),
            TyreCompound.Intermediate => new(.95f - .31f * Math.Max(0, water - .2f) -
                .55f * Math.Max(0, .2f - water) - .15f * Math.Max(0, water - .55f),
                1.02f + .21f * Math.Max(0, .45f - water), 1.1f + 1.7f * Math.Max(0, .45f - water), 78),
            TyreCompound.Wet => new(.78f + .13f * (1 - water) - .42f * Math.Max(0, .45f - water),
                1 + .18f * Math.Max(0, .7f - water), .93f + 2.4f * Math.Max(0, .7f - water), 71),
            _ => new(slick, 1, 1, 89)
        };
    }
}

public sealed partial class HotLap
{
    private readonly CarClass _class;
    private TyreSetup _rubber;
    public TyreCompound Compound { get; private set; }
    private TyreCompound _drySet;
    private TyreCompound? _queuedSet;
    public bool ManualStopTyres => _queuedSet.HasValue;
    public TyreCompound NextCompound
    {
        get
        {
            // PrepareService snapshots the choice, even if the rain changes
            // during the stop. A manual selection is good for one stop.
            if (_state == State.Service) return LastService.NewSet;
            if (_queuedSet is {} chosen) return chosen;
            if (_state == State.Box || !HasPit || IsPractice) return Compound;
            var next = TyreOptions.Recommended(_class, TrackWetness, _drySet);
            // Match the engineer's dry threshold while a wet track drains.
            if (next == _drySet && TrackWetness > .04f && Compound is TyreCompound.Intermediate or TyreCompound.Wet)
                return Compound;
            return next == Compound || Vehicle.CanLaunch(_layout, _class, NextFuelPlan, next, TrackWetness, Mode, FuelTarget)
                ? next : Compound;
        }
    }
    /// <summary>Initial surface preset. Live values are TrackWetness and LocalWetness.</summary>
    public float Wetness { get; private set; }
    /// <summary>Temperature relative to this compound's working range, on the dry reference scale.</summary>
    internal float WindowTemp => TyreTemp + (89 - _rubber.Optimum);
    public float TyreOptimum => _rubber.Optimum;
    private float PitGripScale => MathF.Sqrt(Math.Min(1, _rubber.Grip));
    private float PitTarget => _pitLimit * PitGripScale;

    /// <summary>Set garage tyres and surface conditions before leaving the box.</summary>
    public bool ConfigureTyres(TyreCompound compound, float wetness)
    {
        if (_state != State.Box || !float.IsFinite(wetness)) return false;
        wetness=Math.Clamp(wetness,0,1);
        if(!CanFit(compound,wetness==Wetness ? TrackWetness : wetness)) return false;
        _drySet = compound is TyreCompound.Intermediate or TyreCompound.Wet ? TyreOptions.DrySet(_class, _plan) : compound;
        // Refitting in the box must preserve wheel tracks and a changing sky.
        if(Wetness!=wetness)
        {
            Wetness=wetness;
            _water=wetness>0 ? new WetTrack(_circuit,_layout,wetness) : null;
            SetRain(wetness);
        }
        FitTyres(compound);
        return true;
    }

    /// <summary>Only a stop or a garage reset fits a replacement set.</summary>
    public bool QueueTyres(TyreCompound compound, bool manual = true)
    {
        if (!manual && compound is TyreCompound.Intermediate or TyreCompound.Wet) return false;
        if (!CanFit(compound, TrackWetness)) return false;
        if (manual) _queuedSet = compound;
        else _drySet = compound;
        return true;
    }

    public void UseAutomaticTyres()
    {
        if (_state != State.Service) _queuedSet = null;
    }

    private bool CanFit(TyreCompound compound, float wetness) =>
        !IsPractice && _state != State.Service && Array.IndexOf(TyreOptions.For(_class), compound) >= 0 &&
        (!HasPit || Vehicle.CanLaunch(_layout, _class, NextFuelPlan, compound, wetness, Mode, FuelTarget) &&
            (_state != State.Box || Vehicle.CanLaunch(_layout, _class, _plan, compound, wetness, Mode, Fuel)));

    private void FitTyres(TyreCompound compound)
    {
        _queuedSet = null;
        Compound = compound;
        if(!CanClipKerbs) ClearKerbLines();
        UpdateWaterContact(0);
        FreshTreads(FixedConsumables ? TyreOptimum : 52);
        // A tyre-only fit can fix a flat on an intact wheel. Rim and
        // suspension faults require the separate workshop repair.
        if(HasTornTyre)
        {
            for(int i=0;i<4;i++)
                if(_wheels[i]==WheelDamage.Punctured) _wheels[i]=WheelDamage.Intact;
            RecalculateWheels();
        }
    }
}
