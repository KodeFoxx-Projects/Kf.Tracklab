using Godot;
using System;

namespace TrackLab;

public partial class Studio
{
    // Keep edits local to the three setup screens. Even a random forecast
    // must present the same opening sky on review, Back and the starting grid.
    sealed class HotlapPlan
    {
        public int Condition, Mode, Draw;
        public SessionMode Session;
        public float Fuel=.10f;
        public TrackTime Time;
        public int ClockMultiplier=1;
        public bool RubberedIn;
        public GhostEntry? Target;
        public bool? RecordGhost;
        public TyreCompound? Manual;
        public readonly Forecast Weather=new();
        public bool Variable=>Mode!=0;
        public int FirstSky=>Weather.Randomise?Draw:Weather.Slots[0];
        public float Water=>Variable?RainTargets[FirstSky]:SurfaceWater[Condition];
        public string Start=>Variable?SkyNames[FirstSky]:Conditions[Condition];
        public string Preview=>!Variable?"Fixed throughout the session":
            (Weather.Randomise?$"Random   ·   Rain {25*Weather.Rain}%   ·   Clear {25*Weather.Sun}%":
                string.Join("   →   ",Array.ConvertAll(Weather.Slots,i=>SkyNames[i])))+
            $"   /   {SlotSeconds[Weather.Duration]/60} min per slot";
        public void RedrawSky()=>Draw=Weather.Pick(0);
    }

    HotlapPlan hotlapPlan=new();
    static readonly TrackTime[] StartTimes=[TrackTime.Morning,TrackTime.Day,TrackTime.Sunset,TrackTime.Night];
    static readonly int[] ClockRates=[0,1,10,30,60];
    Rect2 weatherButton;

    float DefaultLoad(SessionMode mode)=>mode==SessionMode.PracticeDay && program==RunPlan.Qualifying
        ? .25f : HotLap.FuelFor(layout,program,mode);

    void PlanHotlap()
    {
        hotlapPlan=new HotlapPlan { Condition=conditions,Manual=selectedTyres,Session=chosenMode,
            Fuel=DefaultLoad(chosenMode) };
        Open(Dialog.StartWeather);
    }

    void StartPlannedWeather(HotlapPlan plan)
    {
        changingWeather=true;
        schedule=plan.Weather.Copy();
        if(schedule.CanRain) PrepareWetDraw();
        slot=0;
        nextSky=plan.FirstSky;
        race.SetRain(plan.Water,nextSky==0?1:0);
        NextWeatherSlot();
    }

    void DrawHotlapSetup()
    {
        var plan=hotlapPlan;
        var panel=new Rect2((Size-new Vector2(704,556))/2,new(704,556));
        Register(panel);
        FloatBox(panel,16);
        Box(panel,Panel,16);
        float x=panel.Position.X+32,y=panel.Position.Y,r=x+640;
        var suggested=SuggestedAt(plan.Water);
        var set=plan.Manual??suggested;
        bool weather=dialog==Dialog.StartWeather,tyres=dialog==Dialog.StartTyres;
        bool ready=Vehicle.CanLaunch(layout,carClass,program,set,plan.Water,plan.Session,plan.Fuel);
        bool warning=set!=suggested && (plan.Water>0 || set is TyreCompound.Intermediate or TyreCompound.Wet);
        Label(weather?"1   /   Weather":tyres?"2   /   Tyres":"3   /   Review",x,y+39,23,Text,bold);
        Label(track.DisplayTitle+"   ·   "+CarNames[ClassId]+"   /   "+PlanNames[(int)program],r,y+39,14,Dim,bold,1,382);
        if(weather)
        {
            Choice(new(x,y+67,640,38),["Fixed","Timed slots","Random"],plan.Mode,i=>{
                plan.Mode=i;
                plan.Weather.Randomise=i==2;
                if(i==2) plan.RedrawSky();
            });
            if(plan.Variable) ForecastControls(x,y,plan.Weather,plan.RedrawSky);
            else
            {
                Label("TRACK CONDITIONS",x,y+155,13,High,bold);
                Choice(new(x,y+178,640,43),Conditions,plan.Condition,i=>plan.Condition=i);
                Label("Fixed conditions keep lap records, ghosts and lessons available.",x,y+261,15,Text);
                Label("Choose timed slots or random weather to practise on a changing surface.",x,y+292,15,Dim);
                Label("Choose the time of day on the review screen.",x,y+328,15,Dim);
            }
            Line(x,y+405,r,y+405,Divider);
            Label($"Start   /   {plan.Start}   ·   Track water {plan.Water:P0}   ·   {suggested} recommended",x,y+430,16,Text,bold);
            Label(plan.Variable?"Changing weather   ·   Practice only. Records, ghosts and lessons pause.":plan.Preview,x,y+458,14,Dim);
        }
        else
        {
            Label($"{plan.Start}   ·   Track water {plan.Water:P0}   ·   Track {HotLap.StartingTemperature(plan.Time,plan.Water):F0} °C",x,y+(tyres?93:78),tyres?19:17,Text,bold);
            string preview=plan.Preview;
            if(!tyres)
            {
                string state=plan.Variable?"Paused":!(plan.RecordGhost??ghostEnabled)?"Off":
                    plan.Target is {} lap?TimeLabel(lap.Seconds):"Auto";
                ghostPickerButton=new(r-201,y+59,201,36);
                Button(ghostPickerButton,"Ghost laps   ·   "+state,OpenGhostPicker,hint:"Choose a lap to beat");
                if(!plan.Variable && plan.Target is {} target)
                    preview+=$"   ·   Reference lap   {target.Condition}   ·   {GhostStart(target)}";
            }
            Label(tyres?preview:$"{set}   ·   {(autopilot?"AI driver":"Manual")}   ·   {preview}",
                x,y+(tyres?124:105),15,Dim,medium,0,640);
            if(tyres)
            {
                Label(plan.Manual.HasValue?"SELECTED SET":"AUTOMATIC SET",x,y+173,12,High,bold);
                Label("Recommended    /    "+suggested,r,y+173,14,Dim,bold,1);
                DrawTyreList(x,y,set,tyre=>{plan.Manual=tyre; plan.Target=null;});
                Button(new(x+153,y+489,149,42),"Use automatic",()=>{plan.Manual=null; plan.Target=null;});
            }
            else
            {
                Line(x,y+125,r,y+125,Divider);
                Label("Session",x,y+152,15,Text,bold);
                Choice(new(x+120,y+133,520,38),["Hotlap","Practice Day"],(int)plan.Session,i=>{
                    if(i==(int)plan.Session) return;
                    plan.Session=(SessionMode)i;
                    plan.Fuel=DefaultLoad(plan.Session);
                    plan.Target=null;
                });
                bool fixedLoad=plan.Session==SessionMode.Hotlap;
                Label(fixedLoad?"Fresh tyres and fixed fuel. Damage stays until repaired or reset.":
                    $"Tyres wear. Fuel burns at about {HotLap.EstimatedLapFuel(layout):P1} per lap. Pit for service.",
                    x,y+188,14,Dim);
                Label("Starting fuel",x,y+224,15,Text,bold);
                float[] loads=[.1f,.25f,.5f,.75f,1f];
                if(!fixedLoad) loads[2]=HotLap.FuelFor(layout,RunPlan.Push);
                Choice(new(x+120,y+205,520,38),["Low 10%","25%",fixedLoad?"50%":"56%","75%","100%"],Array.IndexOf(loads,plan.Fuel),
                    i=>{plan.Fuel=loads[i]; plan.Target=null;});
                var car=Vehicle.For(carClass);
                Label($"{plan.Fuel:P0} fuel   ·   {car.Mass+plan.Fuel*car.FuelMass:F1} kg start   ·   {CurrentModel}",
                    x,y+258,14,Dim,medium,0,640);
                Label("Track surface",x,y+292,15,Text,bold);
                Choice(new(x+120,y+273,520,38),["Green","Rubbered in"],plan.RubberedIn?1:0,i=>plan.RubberedIn=i==1);
                Label(plan.RubberedIn?"The racing line starts with rubber. Rain can wash it away.":
                    "The track starts clean. Rubber builds up along the path you drive.",x,y+326,14,Dim);
                Label("Clock rate",x,y+361,15,Text,bold);
                Choice(new(x+120,y+342,520,38),["Fixed","1× real time","10×","30×","60×"],
                    Array.IndexOf(ClockRates,plan.ClockMultiplier),i=>{plan.ClockMultiplier=ClockRates[i]; plan.Target=null;});
                Label("Start time",x,y+407,15,Text,bold);
                Choice(new(x+120,y+388,520,38),["07:00 Morning","13:00 Day","18:00 Sunset","22:00 Night"],
                    Array.IndexOf(StartTimes,plan.Time),i=>plan.Time=StartTimes[i]);
                Label(plan.ClockMultiplier==0?"The sky stays at the chosen start time.":
                    "The clock controls the sky. Lap timing stays unchanged.",x,y+441,14,Dim);
            }
            Label(!ready?"Pit lane too steep to launch on this set. Choose another tyre or car.":
                warning?$"Reduced grip in these conditions. Consider {suggested} tyres.":
                tyres?"Select a set or keep the recommendation.":"You can select the next set on the pit wall.",
                x,y+(tyres?458:465),15,!ready||warning?Warning:Dim);
        }
        Button(new(x,y+489,140,42),weather?"Garage":"Back",CancelDialog);
        if(!weather && !tyres) Button(new(x+153,y+489,149,42),"Cancel",()=>Open(Dialog.Setup));
        if(weather) Button(new(x+318,y+489,322,42),"Next   ·   Tyres",()=>Open(Dialog.StartTyres),primary:true,padDefault:true);
        else if(tyres) Button(new(x+318,y+489,322,42),"Next   ·   Review",ready?()=>Open(Dialog.StartReview):null,primary:ready,padDefault:true);
        else Button(new(x+318,y+489,322,42),plan.Session==SessionMode.Hotlap?"Start hotlap":"Start practice day",ready?StartHotlap:null,"play",ready,padDefault:true);
    }
}
