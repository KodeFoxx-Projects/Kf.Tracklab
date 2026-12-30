using System;

namespace TrackLab;

public enum PitWork { Routine, Fuel, Wear, Grip, Repair, Puncture, Suspension, Recovery, TornTyre, CrackedRim }

public readonly record struct PitService(PitWork Reason, float Duration, int Damage, float FuelBefore,
    float FuelAfter, TyreCompound OldSet, TyreCompound NewSet)
{
    public static float RoutineSeconds(CarClass car) => car switch
    {
        CarClass.Formula => 3.2f,
        CarClass.GT or CarClass.ClioCup or CarClass.M2CS or CarClass.FunCup => 10,
        CarClass.Truck => 13,
        CarClass.MonsterTruck => 18,
        CarClass.StadiumTruck => 11,
        _ => throw new ArgumentOutOfRangeException(nameof(car))
    };
}

public sealed partial class HotLap
{
    /// <summary>The selected garage load for the next stop. Independent of driving pace.</summary>
    public RunPlan NextFuelPlan { get; private set; }
    public float FuelTarget => FixedConsumables ? StartingFuel : FuelFor(_layout,NextFuelPlan);
    public PitService LastService { get; private set; }
    public int CompletedStops { get; private set; }
    public bool ArrivingAtPit => _state == State.Arriving;
    public float ServiceRemaining => _state == State.Service ? _wait : 0;

    internal static float FuelFor(Layout layout, RunPlan plan, SessionMode mode = SessionMode.PracticeDay) =>
        mode == SessionMode.Hotlap ? .10f : plan switch
    {
        RunPlan.LongRun => 1,
        RunPlan.Push => .56f,
        _ => Math.Clamp(.22f + layout.Length * .000013f, .31f, .55f)
    };

    // Fraction of tank at 30 m/s and 62.5% throttle, using the same burn law as Integrate.
    public static float EstimatedLapFuel(Layout layout) => FuelBurn(layout.Length / 30, 30, .625f);
    static float FuelBurn(float seconds, float speed, float throttle) =>
        seconds * (.000012f + speed * (.0000016f + .0000032f * throttle));

    public bool QueueFuel(RunPlan plan)
    {
        if (FixedConsumables || !HasPit || IsPractice || _state == State.Service || !Enum.IsDefined(plan) ||
            !Vehicle.CanLaunch(_layout,_class,plan,NextCompound,TrackWetness)) return false;
        NextFuelPlan=plan;
        return true;
    }

    // Multiple corners can need work. Report the most severe repairable
    // wheel first, using car order to break ties across the displays.
    internal int ServiceWheel
    {
        get
        {
            if(!HasTornTyre) return -1;
            int rim=Array.IndexOf(_wheels,WheelDamage.Cracked);
            if(rim>=0) return rim;
            int torn=Array.IndexOf(_wheels,WheelDamage.Torn);
            return torn>=0?torn:Array.IndexOf(_wheels,WheelDamage.Punctured);
        }
    }

    private PitService PrepareService()
    {
        PitWork reason = RedStop ? PitWork.Recovery :
            SuspensionWheel>=0 ? PitWork.Suspension : HasTornTyre ? Wheel(ServiceWheel) switch
            {
                WheelDamage.Cracked=>PitWork.CrackedRim,
                WheelDamage.Torn=>PitWork.TornTyre,
                _=>PitWork.Puncture
            } :
            Damage>0 ? PitWork.Repair : FixedConsumables ? PitWork.Routine :
            Fuel<=.115f ? PitWork.Fuel : NeedsTyres || Wear>=.74f ? PitWork.Wear :
            Wear>=.55f && ConditionGrip<.84f ? PitWork.Grip : PitWork.Routine;
        // A normal set change runs concurrently with the fuel top-up.
        // Wheels, suspension and damaged panels add work to that stop.
        int extra = 2*Damage + (HasTornTyre?1:0) + (SuspensionWheel>=0?2:0);
        return new(reason,PitService.RoutineSeconds(_class)+Math.Min(8,extra),Damage,Fuel,FuelTarget,Compound,NextCompound);
    }
}
