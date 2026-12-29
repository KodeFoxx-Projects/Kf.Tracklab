using System;
using static System.FormattableString;

namespace TrackLab;
public partial class Studio
{
    readonly record struct Attempt(int Lap,int Knot,float Slip,float EntryC,float Heat,float Speed,float EntrySpeed,
        int Ticks,PaceOrder Order,float Grip,int Owner,bool MissedBraking);
    Attempt[] previousBends=[];
    float[] apexDistance=[];
    Attempt? challenge;
    int bend=-1,entryTick,nextAdviceTick,missedCorrections,entryLap;
    int coachingAttempts,coachingReviews,coachingWins;
    float peakSlip,entryC,entrySpeed;
    PaceOrder entryOrder;
    bool warmCall,missedBraking;
    void ResetCoaching()
    {
        previousBends=new Attempt[layout.Radii.Length];
        apexDistance=new float[layout.Radii.Length];
        // The first sample of each segment is its apex. Work back from
        // the end to retain the first occurrence of each knot.
        for(int i=layout.Road.Length-1;i>=0;i--)
            apexDistance[layout.Road[i].Segment]=layout.Road[i].Distance;
        challenge=null;
        bend=-1;
        missedCorrections=nextAdviceTick=coachingAttempts=coachingReviews=coachingWins=0;
        warmCall=false;
        nextTechniqueTick=120*16;
        techniqueNote="";
        discussed.Clear();
        sectionEnds.Clear();
        foreach(var group in CornerGroups.Find(layout)) sectionEnds[group[0]]=group[^1];
        vTurns.Clear();
        for(int i=0;i<apexDistance.Length;i++)
            if(CornerPractice.VLineCandidate(layout,i)) vTurns.Add(i);
    }

    int NearestBend(float d)
    {
        int k=layout.Road[SurfaceMap.Interval(layout.Road,d)].Segment;
        int next=(k+1)%apexDistance.Length;
        float behind=(d-apexDistance[k]+layout.Length)%layout.Length;
        float ahead=(apexDistance[next]-d+layout.Length)%layout.Length;
        if(ahead<behind && ahead<=65) return next;
        return behind<=70?k:-1;
    }

    void SampleCoaching()
    {
        if(practice!=null || race.Damage>0 || race.PitRequested || race.StagingCrash || race.NeedsRecovery) return;
        if(race.FlyingLap && !race.FinishRequested && !race.FixedConsumables && ServiceReason(race.Fuel,race.Wear,race.ConditionGrip,race.NeedsTyres)!=null)
        {
            Box(); // Flags the stop only. A manual driver still owns the car.
            return;
        }
        if(!race.LapValid || race.Flag is not (TrackFlag.None or TrackFlag.Green) || race.Speed<9 || owners==3)
        {
            bend=-1;
            return;
        }
        if(!warmCall && race.Lap==0 && race.WarmingTyres && ClearRadio && multiplier==1)
        {
            warmCall=true;
            Radio("","prepare"); Radio("","prepdriver",true);
        }
        if(!race.FlyingLap) return;
        int k=NearestBend((layout.StartDistance+race.Progress)%layout.Length);
        if(k!=bend)
        {
            if(bend>=0 && runTick-entryTick>=36 && entryLap==race.Lap && entryOrder==race.Order && layout.TurnNumber(bend)>0)
                ReviewBend(new(race.Lap,bend,peakSlip,entryC,race.TyreTemp-entryC,race.Speed,entrySpeed,
                    runTick-entryTick,race.Order,race.TyreGripFactor,owners,missedBraking));
            entryTick=runTick; entryC=race.TyreTemp; entrySpeed=race.Speed; entryOrder=race.Order; entryLap=race.Lap;
            bend=k; peakSlip=0; missedBraking=false;
        }
        peakSlip=Math.Max(peakSlip,race.Slip);
        missedBraking|=race.Correction==LineAdvice.BrakeEntry && race.Brake>.18f;
    }

    void ReviewBend(Attempt pass)
    {
        int knot=pass.Knot, number=layout.TurnNumber(knot);
        var last=previousBends[knot];
        previousBends[knot]=pass;
        if(challenge is Attempt baseline && baseline.Knot==knot && baseline.Lap<pass.Lap)
        {
            challenge=null;
            if(!race.AutoDrive || pass.Order!=baseline.Order || Math.Abs(pass.EntrySpeed-baseline.EntrySpeed)>5 ||
               Math.Abs(pass.EntryC-baseline.EntryC)>12 || owners!=1 || Math.Abs(pass.Grip-baseline.Grip)>.05f)
            {
                race.CancelCoaching();
                Brief($"Turn {number} · changed conditions, no comparison");
                return;
            }
            bool improved=(pass.Slip<baseline.Slip-.025f || pass.Heat<baseline.Heat-.35f) &&
                pass.Speed>=baseline.Speed*.975f && pass.Ticks<=baseline.Ticks*1.04f+12 && pass.Grip>=baseline.Grip-.025f;
            race.ReportCoaching(knot,improved);
            ++coachingReviews;
            if(improved) ++coachingWins;
            missedCorrections=improved?0:missedCorrections+1;
            Brief(Invariant($"Turn {number} · {(improved?"kept":"released")} · slip {baseline.Slip:F2} → {pass.Slip:F2} · heat {baseline.Heat:F1} → {pass.Heat:F1}° · grip {baseline.Grip:P1} → {pass.Grip:P1} · {baseline.Ticks/120f:F1} → {pass.Ticks/120f:F1} s · exit {baseline.Speed*3.6:F0} → {pass.Speed*3.6:F0} km/h"));
            if(improved && ClearRadio && multiplier==1) { Radio("","better"); Radio("","thanks",true); }
            return;
        }
        if(challenge!=null || last.Ticks==0 || last.Lap+1!=pass.Lap || pass.Order!=last.Order || pass.Owner!=last.Owner ||
            !ClearRadio || runTick<nextAdviceTick || multiplier!=1 || race.ManagingHeat || race.CoachedKnot==knot ||
            race.Order==PaceOrder.Conserve || race.Lap!=pass.Lap || owners==3) return;
        bool slide=pass.Slip>.22f && last.Slip>.19f;
        bool heating=pass.Heat>.8f && last.Heat>.5f && race.WindowTemp>101;
        if(!slide && !heating) return;
        string reason=slide?"slip":"tyre heat";
        Brief(Invariant($"Turn {number} · {reason} · ease into the power · {pass.Speed*3.6:F0} km/h · {race.TyreTemp:F1}°"));
        string cue=slide?"slipcorner":"hotcorner";
        string digits=number<60?number.ToString():string.Join(" ",number.ToString().ToCharArray());
        Radio(number.ToString(),cue,reading:digits);
        bool pushing=race.Order is PaceOrder.Push or PaceOrder.Qualifying ||
            race.Order==PaceOrder.Plan && program is RunPlan.Push or RunPlan.Qualifying;
        // A slide or a hot exit alone is not evidence of late braking.
        bool entry=pass.MissedBraking && last.MissedBraking;
        if(entry) Radio("","linecoach");
        else if(pushing) Radio("","softpush");
        bool unsure=missedCorrections>0 || race.Learned<.55f && Random.Shared.Next(3)==0;
        if(entry && unsure && DriverOnRadio) { Radio("","unsure",true); Radio("","rephrase"); }
        Radio("","tryline",true);
        nextAdviceTick=runTick+120*28;
        if(race.AutoDrive && owners==1)
        {
            race.CoachCorner(knot);
            challenge=pass;
            ++coachingAttempts;
        }
    }
}
