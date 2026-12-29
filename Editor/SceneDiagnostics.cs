using Godot;
using System;
using static System.FormattableString;

namespace TrackLab;

public partial class Studio
{
    string lastLabMark="";

    void DrawLabTyres(float y)
    {
        Box(new(16,y,248,166),Panel,12);
        Label("Tyre grip at car   ·   estimate",30,y+18,15,Text,bold);
        Label("Load (N)",113,y+41,13,Dim,medium,1);
        Label("Available",193,y+41,13,Dim,medium,1);
        Label("Used",249,y+41,13,Dim,medium,1);
        for(int i=0;i<4;i++)
        {
            float row=y+62+19*i;
            var tyre=race.TyreAt(i);
            Label(TyreCorner(i),30,row,13,High,bold);
            if(tyre.Grip<=0)
            {
                Label(WheelLabel(race.Wheel(i)),249,row,13,Text,medium,1);
                continue;
            }
            Label($"{race.Patch(i).Load:F0}",113,row,13,Text,medium,1);
            Label($"{tyre.Grip:F2}×",193,row,13,Text,medium,1);
            Label($"{tyre.Utilisation*100:F0}%",249,row,13,Text,medium,1);
        }
        Label("1× = fresh, warm default tyre",30,y+140,12,Dim);
        Label("on dry asphalt at the same load",30,y+154,12,Dim);
    }

    void MarkLabSample()
    {
        if(sceneLab is not {Live:true} lab) return;
        if(playtest==null)
        {
            lastLabMark="Log unavailable";
            return;
        }

        // Match the gold band at the selected road station. Contact readings
        // below always follow the car, even when the cross-section is pinned.
        int gold=0;
        float cleared=0;
        for(int i=0;i<46;i++)
        {
            var cell=race.SceneSurface(track.Width*((i+.5f)/46-.5f),lab.Station);
            if(cell.Cleared>.005f) gold++;
            cleared=Math.Max(cleared,cell.Cleared);
        }
        var left=race.SceneSurface(-.34f*track.Width,lab.Station);
        var centre=race.SceneSurface(0,lab.Station);
        var right=race.SceneSurface(.34f*track.Width,lab.Station);
        float metres=lab.Station.HasValue?lab.Metres:race.Progress;
        string station=lab.Station.HasValue?"pin":"car";
        string shot=serviceView is {} pit && race.ServiceRemaining>0?PitViews[(int)pit]:CameraNames[(int)angle];
        bool lamps=lab.Lamps && lab.Time is TrackTime.Sunset or TrackTime.Night;
        static string On(bool enabled)=>enabled?"on":"off";

        // F9 shows three short lines. Keep the comparison first and put the
        // extra road and tyre measurements in the same deferred log entry.
        string summary=Invariant($"{race.Progress:F0} m · {lab.Time} {SkyNames[lab.Sky]} · {shot} · {Engine.GetFramesPerSecond():F0} FPS · {race.Speed*3.6f:F0} km/h · {race.TrackTempC:F1} °C · rain {race.Rainfall*100:F0}% wet {race.LocalWetness*100:F1}% grip {race.TyreGripFactor:F3}× · {station} {metres:F0} m line {gold}/46");
        string Contact(int i)
        {
            var tyre=race.TyreAt(i);
            return tyre.Grip>0
                ? Invariant($" {TyreCorner(i)}={race.Patch(i).Load:F0}/{tyre.Grip:F3}/{tyre.Utilisation:F3}")
                : $" {TyreCorner(i)}={WheelLabel(race.Wheel(i)).Replace(' ','-')}";
        }
        bool queued=playtest.TryLabMark(summary+
            Invariant($" · simS={runTick/120d:F3} lap={race.Lap} driver={(race.AutoDrive?"AI":"manual")} renderer={device.Method} shadows={On(lab.Shadows)} lamps={On(lamps)} indirect={(LabIndirect?On(lab.Indirect):"n/a")}")+
            Invariant($" · tyres={race.Compound} frontC={race.FrontTyreTemp:F1} rearC={race.RearTyreTemp:F1} bulkWater={race.TrackWetness:F3} contactWater={race.LocalWetness:F3}")+
            Invariant($" · stationM={metres:F1} waterLCR={left.Water:F3}/{centre.Water:F3}/{right.Water:F3} gripLCR={left.Grip:F3}/{centre.Grip:F3}/{right.Grip:F3} maxCleared={cleared:F3}")+
            " · loadN/gripX/used"+Contact(0)+Contact(1)+Contact(2)+Contact(3));
        lastLabMark=queued?Invariant($"Queued · {metres:F0} m · {centre.Water*100:F0}% wet"):"Live log only";
    }
}
