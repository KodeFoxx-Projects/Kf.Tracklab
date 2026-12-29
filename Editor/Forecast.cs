using System;
using Godot;

namespace TrackLab;

public partial class Studio
{
    bool forecastOpen;
    float trackTempC=>race.TrackTempC;
    string ClearSky=>world.Darkness>=.95f?"Clear":"Sunshine";
    static readonly string[] SkyNames=["Clear","Cloudy","Drizzle","Rain","Heavy rain"];
    static readonly float[] RainTargets=[0,0,.2f,.55f,1];
    static readonly int[] SlotSeconds=[60,120,300,600];
    static readonly string[] Chances=["0%","25%","50%","75%","100%"];
    sealed class Forecast
    {
        public int[] Slots=[0,4,0];
        public bool Randomise;
        public int Rain=2,Sun=1,Duration=1;
        public bool CanRain=>Randomise?Rain>0:Array.Exists(Slots,s=>RainTargets[s]>0);
        public Forecast Copy()=>new() {Slots=(int[])Slots.Clone(),Randomise=Randomise,Rain=Rain,Sun=Sun,Duration=Duration};
        public int Pick(int index)
        {
            if(!Randomise) return Slots[index%Slots.Length];
            int roll=Random.Shared.Next(4);
            return roll<Rain ? Random.Shared.Next(2,5) : roll<Rain+Sun ? 0 : 1;
        }
    }

    Forecast draft=new();
    Forecast? schedule;
    int sky,nextSky,slot;
    int slotTicks;
    bool forecastReported;
    int SecondsLeft=>(slotTicks+119)/120;
    string NextSkyLabel=>$"{SkyNames[nextSky]} in {SecondsLeft/60}:{SecondsLeft%60:00}";

    void OpenForecast(bool show)
    {
        if(show) draft=schedule?.Copy()??new();
        forecastOpen=show;
        padArea=default;
        targets.Clear();
        QueueRedraw();
    }

    void ApplyForecast()
    {
        if(!forecastOpen || !CanChangeWeather) return;
        bool firstPlan=!changingWeather;
        bool fromDryPreset=!changingWeather && race.Wetness==0;
        BeginVariableWeather();
        schedule=draft.Copy();
        if(schedule.CanRain) PrepareWetDraw();
        slot=0;
        nextSky=schedule.Pick(0);
        // The fixed dry preset has a clear sky but no simulated sunlight.
        // Keep it clear at the first forecast sample instead of going fully
        // overcast and taking a minute to recover. Live plans keep their sky.
        if(fromDryPreset && nextSky==0) race.SetRain(0,1);
        NextWeatherSlot();
        PreviewWeather(-1);
        Notify(firstPlan?WeatherPracticeNotice:$"Forecast running · {SkyNames[sky]} then {SkyNames[nextSky]}");
    }

    void NextWeatherSlot()
    {
        if(schedule==null) return;
        sky=nextSky;
        nextSky=schedule.Pick(++slot);
        slotTicks=SlotSeconds[schedule.Duration]*120;
        forecastReported=false;
        float target=RainTargets[sky];
        clearingSky=target==0;
        forecastCall=target>race.Rainfall+.1f?"rainreturn":target<race.Rainfall-.1f?"raineasing":"";
        if(target>0) reportedDry=reportedLine=false;
        Brief($"Weather · {SkyNames[sky]} · Next {NextSkyLabel}");
    }

    void ForecastPanel()
    {
        var size=new Vector2(704,512);
        var panel=new Rect2((Size-size)/2,size);
        Register(new(Vector2.Zero,Size),()=>OpenForecast(false));
        Register(panel);
        FloatBox(panel,16);
        Box(panel,Panel,16);
        float x=panel.Position.X+32,y=panel.Position.Y,r=x+640;
        Label("Weather plan",x,y+39,23,Text,bold);
        Label($"Track {trackTempC:F0} °C   /   {SkyLabel}",r,y+39,15,Dim,bold,1);
        Choice(new(x,y+67,640,38),["Timed slots","Random"],draft.Randomise?1:0,i=>draft.Randomise=i==1);
        ForecastControls(x,y,draft);
        Label("All laps stays available. Records and lessons pause until a fixed restart.",x,y+411,15,Text,medium);
        Button(new(x,y+438,188,46),"Back",()=>OpenForecast(false));
        Button(new(x+204,y+438,436,46),schedule==null?"Start weather plan":"Replace weather plan",ApplyForecast,primary:true);
    }

    void ForecastControls(float x,float y,Forecast draft,Action? probabilitiesChanged=null)
    {
        float r=x+640;
        Label("Each slot",x,y+144,15,Text,bold);
        Choice(new(x+127,y+124,513,38),["1 min","2 min","5 min","10 min"],draft.Duration,i=>draft.Duration=i);
        Line(x,y+182,r,y+182,Divider);
        if(!draft.Randomise)
        {
            for(int i=0;i<3;i++)
            {
                int index=i;
                float sy=y+201+54*i;
                Label(i==0?"Start":$"+{i*SlotSeconds[draft.Duration]/60} min",x,sy+19,15,Text,bold);
                Choice(new(x+94,sy,546,38),SkyNames,draft.Slots[i],v=>draft.Slots[index]=v);
            }
            Label("These three slots repeat. Rain and cloud cover change gradually.",x,y+382,15,Dim,medium);
        }
        else
        {
            Label("Rain chance",x,y+220,15,Text,bold);
            Choice(new(x+127,y+201,513,38),Chances,draft.Rain,i=>{
                draft.Rain=i; draft.Sun=Math.Min(4-i,draft.Sun);
                probabilitiesChanged?.Invoke();
            });
            Label("Clear sky",x,y+274,15,Text,bold);
            Choice(new(x+127,y+255,513,38),Chances,draft.Sun,i=>{
                draft.Sun=i; draft.Rain=Math.Min(4-i,draft.Rain);
                probabilitiesChanged?.Invoke();
            });
            float left=x;
            void Share(int amount,Color colour)
            {
                if(amount>0) Box(new(left,y+319,160*amount,6),colour);
                left+=amount*160;
            }
            Share(draft.Rain,AiPaint); Share(draft.Sun,CoastColor); Share(4-draft.Rain-draft.Sun,Dim);
            Label($"Rain {25*draft.Rain}%      Clear {25*draft.Sun}%      Cloudy {25*(4-draft.Rain-draft.Sun)}%",
                x,y+348,14,Text,bold);
            Label("Each rainy slot can bring drizzle, rain or heavy rain.",x,y+382,15,Dim,medium);
        }
    }
}
