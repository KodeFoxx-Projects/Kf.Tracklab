using Godot;
using System;

namespace TrackLab;

public partial class Studio
{
    bool warnedCooling,loggedCooling;

    string DamageNote()
    {
        string response=race.NeedsRecovery?"Stop and await recovery":race.PitRequested?"Box for repairs":"Check vehicle";
        string request=race.DriverRequestsHelp && race.AutoDrive?" · Assistance requested":"";
        string aero=race.DownforceLoss>0?FormattableString.Invariant($" · Downforce reduced {race.DownforceLoss*100:F0}%"):"";
        string radiator=race.CoolingDamaged?FormattableString.Invariant($" · Cooling damaged, coolant {race.CoolantTempC:F0} °C"):"";
        string controls=FormattableString.Invariant($" · steering={race.SteeringDamage:F2} brakes={race.BrakeDamage:F2} engine={race.EngineDamage:F2} cut={race.EngineCut}");
        return $"Damage · {DamageRegion()} · Severity {race.Damage}/4 · {response}{request}{aero}{radiator}{controls}";
    }

    void LogCoolant(string note)
    {
        string message=FormattableString.Invariant($"Coolant {race.CoolantTempC:F0} °C · {note}");
        if(runId.Length>0) telemetry?.Brief(runId,message);
        playtest?.Write("heat",message);
    }

    void DamageDialogue()
    {
        if(race.HasTornTyre) return; // The puncture call takes priority.
        if(race.DriverRequestsHelp) Radio("","inspectcar",true,2);
        Radio("",race.RearAeroLost?"aerorear":race.FrontAeroLost?"aerofront":"checkbody",priority:2);
    }

    void ObserveHeatWarning()
    {
        if(race.NeedsRecovery) return;
        if(!race.ThermalWarning)
        {
            if(loggedCooling && race.CoolingDamaged) LogCoolant("Temperature down · Cooling system still needs repair");
            loggedCooling=warnedCooling=false;
            return;
        }
        if(!loggedCooling)
        {
            loggedCooling=true;
            LogCoolant("Cooling warning · Lift and coast back to the pits");
        }
        if(warnedCooling || messagePriority>2) return;
        warnedCooling=true;
        Radio("","cooling",priority:2);
        Radio("","coolcopy",true,2);
    }

    string DamageRegion()
    {
        static string Side(int index)=>index switch { 0=>"FL",1=>"FR",2=>"RL",3=>"RR",_=>"" };
        if(race.ThermalFailure) return "ENGINE OVERHEATED";
        for(int i=0;i<4;i++)
        {
            if(race.Wheel(i)==WheelDamage.Hanging) return Side(i)+" WHEEL HANGING";
            if(race.Wheel(i)==WheelDamage.Detached && race.CrackedRim(i)) return Side(i)+" RIM LOST";
        }
        if(!race.HasLostWheel)
        {
            if(race.SteeringDamage>=1) return "STEERING FAILURE";
            if(race.BrakeDamage>=1) return "BRAKE FAILURE";
            if(race.EngineDamage>=1) return "ENGINE FAILURE";
            for(int i=0;i<4;i++)
            {
                if(race.Wheel(i)==WheelDamage.Cracked) return Side(i)+" CRACKED RIM";
                if(race.Wheel(i)==WheelDamage.Punctured) return Side(i)+" PUNCTURE";
            }
        }
        // A wheel may have detached along with its suspension. Check the
        // persistent wheel states, even after another corner takes a hit.
        if(race.HasLostWheel || race.HasTornTyre && !race.SuspensionBroken)
        {
            var kind=race.HasLostWheel?WheelDamage.Detached:WheelDamage.Torn;
            string sides="";
            for(int i=0;i<4;i++)
                if(race.Wheel(i)==kind) sides+=(sides==""?"":" + ")+Side(i);
            bool multiple=sides.Contains('+');
            return sides+(race.HasLostWheel ? multiple?" WHEELS LOST":" WHEEL LOST" : multiple?" TYRES":" TYRE");
        }
        if(race.SuspensionWheel>=0) return Side(race.SuspensionWheel)+" SUSPENSION";
        if(race.FrontPanelLost && race.RearPanelLost) return "FRONT + REAR";
        if(race.FrontPanelLost) return "FRONT PANEL";
        if(race.RearPanelLost) return "REAR PANEL";
        if(MechanicalWarning is { Length: >0 } warning) return warning;
        return race.ImpactCorner>=0 ? Side(race.ImpactCorner)+" BODYWORK" : "BODYWORK";
    }

    string MechanicalWarning=>race.EngineDamage>0?$"ENGINE DMG {race.EngineDamage:P0}":
        race.CoolingDamaged?"COOLING":race.BrakeDamage>0?"BRAKES":race.SteeringDamage>0?"STEERING":"";

    void DamageHud(float y)
    {
        float x=Size.X-261;
        string loss=race.DownforceLoss>0?$"Aero −{race.DownforceLoss:P0}":"";
        string temp=race.CoolingDamaged?$"Coolant {race.CoolantTempC:F0} °C":"";
        string status=loss!="" && temp!=""?loss+"   /   "+temp:loss+temp;
        if(status=="") status=race.NeedsRecovery?"Await recovery":"Box for repairs";
        var colour=race.NeedsRecovery || race.ThermalWarning?SignalRed:CoastColor;
        // Keep the G meter clear even when a teaching card is above us.
        bool shortcut=TowAvailable && sceneLab==null && !deskOpen && y+78<=(TyreDisplay==TyreHud.Off?Size.Y-259:TyreTop(Size.Y)-36);
        float height=shortcut?78:56;
        Glass(x,y,237,height,.91f,.8f);
        Box(new(x,y,3,height),colour);
        Label(DamageRegion(),x+12,y+16,12,colour,bold,0,147);
        Label(race.NeedsRecovery?"STOP":race.PitRequested?"BOX":"DAMAGE",x+224,y+16,12,White,bold,1);
        Label(status,x+12,y+38,13,White,medium,0,212);
        if(shortcut) Label(DrivingHint("Call flatbed…",5,212,"Call flatbed…   T"),x+12,y+61,13,High,bold);
    }
}
