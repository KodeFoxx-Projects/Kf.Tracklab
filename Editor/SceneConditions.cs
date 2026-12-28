namespace TrackLab;

public partial class Studio
{
    bool holdSceneSky;

    void ApplySceneConditions(TrackTime time,int skyIndex)
    {
        if((!CanChangeWeather && sceneLab is not {Live:true}) || (uint)skyIndex>=RainTargets.Length) return;
        // Finish the timed stint under its original conditions before moving
        // the sun. Keep the tyres and existing drainage and wheel tracks.
        if(!holdSceneSky) BeginVariableWeather();
        schedule=null;
        holdSceneSky=true;
        sky=skyIndex;
        clearingSky=RainTargets[sky]==0;
        forecastCall="";
        if(!clearingSky) reportedDry=reportedLine=false;
        if(time!=race.TimeOfDay)
        {
            race.StartClimate(time);
            StartSessionClock(SessionClockRate);
        }
        race.SetRain(RainTargets[sky],sky==0?1:0);
        world.UpdateTrackWater(race,true);
        SetRainIntensity(race.Rainfall);
        UpdateWeather(0);
    }
}
