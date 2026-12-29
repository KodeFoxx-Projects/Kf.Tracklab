using System;
using Godot;

namespace TrackLab;

public partial class Studio
{
    bool changingWeather, clearingSky;
    bool firstForecastUpdate;
    float surfaceClock;
    float weatherQuiet;
    bool reportedWater,reportedLine,reportedDry,hadWater,announcedRain;
    string forecastCall="";
    string SkyLabel=>changingWeather && (schedule!=null || holdSceneSky)?
        (race.Rainfall>.74f?"Heavy rain":race.Rainfall>.24f?"Rain":race.Rainfall>.01f?"Drizzle":
            race.Sunlight>.6f?ClearSky:"Cloudy"):
        !changingWeather?Conditions[practice!=null?0:conditions]:
        clearingSky?(race.Rainfall>0?"Clearing":race.TrackWetness>0?"Drying":ClearSky):
        race.Rainfall<race.Wetness?"Rain returning":Conditions[conditions];

    void StartSurface()
    {
        holdSceneSky=false;
        firstForecastUpdate=false;
        changingWeather=clearingSky=false;
        schedule=null;
        forecastOpen=false;
        tyreAdvice="";
        reportedWater=reportedLine=reportedDry=false;
        hadWater=announcedRain=race.TrackWetness>0;
        forecastCall="";
        weatherQuiet=6;
        nextSurfaceCheck=120*14;
        surfaceCalls.Clear();
        surfaceClock=0;
        ulong setupAt=Time.GetTicksUsec();
        bool firstRain=drops==null;
        SetWeather(race.Wetness);
        if(race.RubberActive && race.Wetness<=0) world.UpdateTrackWater(race);
        if(race.Wetness>0)
        {
            // Direct CLI runs retain their explicit cold / --warm-wet comparison.
            if(!tvTest || tvInteractive) PrepareWetDraw();
            frameTimings.First(FrameEvent.Wet);
            ulong uploadAt=Time.GetTicksUsec();
            world.UpdateTrackWater(race);
            playtest?.Write("frame-time",FormattableString.Invariant(
                $"wet firstRainSetup={firstRain} setupMs={(uploadAt-setupAt)*.001:F2} waterUploadMs={(Time.GetTicksUsec()-uploadAt)*.001:F2}"));
        }
    }

    // Let the driver keep the current position, tyres and water map. The
    // preceding stint keeps its original records. From here on, comparisons
    // are observations only, even when rain returns to its original level.
    const string WeatherPracticeNotice="Weather practice · Compare in All laps · Records and lessons paused";
    void BeginVariableWeather()
    {
        holdSceneSky=false;
        firstForecastUpdate=true;
        if(!changingWeather)
        {
            ulong rolloverAt=Time.GetTicksUsec();
            WriteRecords();
            CloseGhost();
            keepStint=true;
            EndTelemetry();
            ulong ended=Time.GetTicksUsec();
            changingWeather=true;
            times=new LapRecords();
            times.Prepare();
            race.ClearDemonstrations();
            race.ClearKerbLines();
            BeginTelemetry();
            runLap=race.Lap;
            Brief(WeatherPracticeNotice);
            if(runId.Length>0) comparison=new(layout.Length);
            playtest?.Write("frame-time",FormattableString.Invariant(
                $"forecast endStintMs={(ended-rolloverAt)*.001:F2} newStintMs={(Time.GetTicksUsec()-ended)*.001:F2} focused={focused}"));
        }
    }

    void ChangeSky()
    {
        if(!CanChangeWeather || weatherChoice<0 || race.Wetness<=0) return;
        bool firstChange=!changingWeather;
        BeginVariableWeather();
        schedule=null;
        clearingSky=!clearingSky;
        forecastCall=clearingSky?"raineasing":"rainreturn";
        weatherQuiet=0;
        if(!clearingSky) reportedDry=reportedLine=false;
        string note=clearingSky?"Rain easing · watch the wet patches":"Rain returning · watch standing water";
        Brief(note+" · changing weather practice");
        PreviewWeather(-1);
        Notify(firstChange?WeatherPracticeNotice:note);
    }

    // Let safety, live flags and queued exchanges finish first. A locally
    // drier strip must exceed the maximum variation from drainage alone.
    bool WeatherAdvice()
    {
        if(weatherQuiet>0 || !ClearRadio || race.Surface!=Surface.Asphalt || racePaused) return false;
        // Re-arm the call after service or a sustained change in the surface.
        // Use wider thresholds than the pit trigger to avoid chatter.
        bool resetAdvice=tyreAdvice switch {
            "boxwet"=>race.Compound==TyreCompound.Wet || race.TrackWetness<.3f,
            "boxinter"=>race.Compound==TyreCompound.Intermediate || race.TrackWetness<.1f || race.TrackWetness>.75f,
            "boxdry"=>race.Compound is not (TyreCompound.Wet or TyreCompound.Intermediate) || race.TrackWetness>.18f,
            _=>false
        };
        if(resetAdvice) tyreAdvice="";
        string cue;
        if(schedule!=null && !forecastReported && SecondsLeft<=30 && RainTargets[nextSky]>=.2f &&
            RainTargets[nextSky]>RainTargets[sky] && race.Compound!=TyreCompound.Wet)
        {
            forecastReported=true;
            cue=nextSky==4?"stormsoon":"rainsoon";
        }
        else if(forecastCall.Length>0)
        {
            cue=forecastCall;
            forecastCall="";
            if(cue=="raineasing" && race.Rainfall<=0 ||
               cue=="rainreturn" && race.Rainfall>=(schedule==null?race.Wetness:RainTargets[sky])) return false;
        }
        else if(TyreAdvice() is {Length:>0} pit && pit!=tyreAdvice)
        {
            tyreAdvice=pit;
            cue=pit;
        }
        else if(!reportedDry && clearingSky && race.TrackWetness<=0 && hadWater)
        {
            reportedDry=true;
            hadWater=false;
            cue="drysurface";
        }
        else if(!reportedLine && race.TrackWetness>.12f && race.LocalWetness<race.TrackWetness*.82f)
        {
            reportedLine=true;
            cue="dryingline";
        }
        else if(!reportedWater && race.LocalWetness>.88f)
        {
            reportedWater=true;
            cue="standingwater";
        }
        else return false;
        weatherQuiet=24;
        Radio("",cue);
        if(cue=="rainreturn") announcedRain=true;
        Brief("Weather · "+transmission);
        return true;
    }

    string tyreAdvice="";
    string TyreAdvice()
    {
        // A brief shower or one puddle should not trigger a stop. Wait for
        // sustained surface water and account for the next weather slot.
        float water=race.TrackWetness;
        bool wet=race.Compound==TyreCompound.Wet;
        bool inter=race.Compound==TyreCompound.Intermediate;
        bool soon=schedule!=null && SecondsLeft<=30 && RainTargets[nextSky]>.1f;
        if(water>=.75f || carClass!=CarClass.Formula && water>=.4f)
            return wet?"":"boxwet";
        if(carClass==CarClass.Formula && water>=.18f && water<.64f &&
            race.Rainfall<.75f && !(soon && nextSky==4) && !inter)
            return "boxinter";
        if(water<=.04f && race.Rainfall<.01f && !soon && (wet || inter)) return "boxdry";
        return "";
    }

    void AdvanceSky()
    {
        // A shower can start and end while flags or a pit stop own the radio.
        // Remember actual water independently of any standing-water warning.
        if(race.TrackWetness>0) hadWater=true;
        if(race.TrackWetness<.7f) reportedWater=false;
        if(holdSceneSky)
        {
            race.AdvanceTemperature(StepTime);
            return;
        }
        // Simulation time, including fast forward. Reversing the forecast
        // picks up at the current intensity instead of resetting the road.
        if(schedule!=null && --slotTicks<=0) NextWeatherSlot();
        float target=schedule==null?(clearingSky?0:race.Wetness):RainTargets[sky];
        float range=schedule==null?race.Wetness:1;
        float change=Math.Clamp(target-race.Rainfall,-range*StepTime/45f,range*StepTime/30f);
        bool bright=schedule==null?clearingSky:sky==0;
        float sunlight=Math.Clamp(race.Sunlight+(bright?1:-1)*StepTime/60f,0,1);
        race.SetRain(race.Rainfall+change,sunlight);
        race.AdvanceTemperature(StepTime);
    }

    void RefreshSurface(float dt)
    {
        if(race.Wetness<=0 && !changingWeather && !race.RubberActive) return;
        bool firstRain=changingWeather && rainLevel==0 && race.Rainfall>0;
        ulong rainAt=firstRain?Time.GetTicksUsec():0;
        if(changingWeather) SetRainIntensity(race.Rainfall);
        if(firstRain)
        {
            frameTimings.First(FrameEvent.Wet);
            frameTimings.Current.Surface+=Time.GetTicksUsec()-rainAt;
        }
        surfaceClock+=dt;
        if(surfaceClock<.125f) return;
        surfaceClock%=.125f;
        if(firstForecastUpdate)
        {
            frameTimings.Mark(FrameEvent.Surface);
            firstForecastUpdate=false;
        }
        ulong updateAt=Time.GetTicksUsec();
        world.UpdateTrackWater(race,changingWeather);
        frameTimings.Current.Surface+=Time.GetTicksUsec()-updateAt;
    }
}
