using Godot;

namespace TrackLab;

public partial class CircuitWorld
{
    bool _detailedLight;
    internal static readonly StringName DarknessParam=new("darkness");
    static readonly StringName SunParam=new("light_direction");
    ShaderMaterial? _canopyPaint;
    float _hour=13;
    bool _movingClock;
    Vector3 _raceTilt=new(-12.51f,-141.52f,0);
    internal Vector3 RaceSun { get; private set; }=SunDirection;
    internal float Darkness { get; private set; }
    internal float SolarGlare=>1-Darkness;

    internal static int StartHour(TrackTime time)=>time switch
    {
        TrackTime.Morning=>7, TrackTime.Sunset=>18, TrackTime.Night=>22, _=>13
    };

    // Keep the four authored light rigs as anchors. Carry the night fill
    // through midnight to the east, with the sun and its shadows faded out.
    static readonly (float Hour,float Pitch,float Yaw,float Dark)[] LightKeys=[
        (-2,-36,-116,1), (5,-1,76,1), (7,-7,76,.22f), (10,-23,147,0),
        (13,-12.51f,218.48f,0), (18,-2.58f,244,.5f), (19,-1,244,1), (22,-36,244,1)
    ];

    internal void SetTimeOfDay(TrackTime time)=>SetClockHour(StartHour(time),false);

    internal void SetClockHour(float hour,bool moving)
    {
        if(hour==_hour && moving==_movingClock) return;
        bool changed=moving!=_movingClock;
        _movingClock=moving;
        _hour=hour;
        if(hour>=22) hour-=24;
        int i=1;
        while(LightKeys[i].Hour<=hour) i++;
        var a=LightKeys[i-1];
        var b=LightKeys[i];
        float t=Mathf.InverseLerp(a.Hour,b.Hour,hour);
        _raceTilt=new(Mathf.Lerp(a.Pitch,b.Pitch,t),Mathf.Lerp(a.Yaw,b.Yaw,t),0);
        Darkness=Mathf.Lerp(a.Dark,b.Dark,Mathf.SmoothStep(0,1,t));
        RaceSun=hour==13?SunDirection:Basis.FromEuler(_raceTilt*(Mathf.Pi/180)).Z;
        if(_sun!=null && _perspective) _sun.RotationDegrees=_raceTilt;
        _finish.SetShaderParameter(DarknessParam,Darkness);
        _lawnPaint.SetShaderParameter(DarknessParam,Darkness);
        _woodlandPaint.SetShaderParameter(DarknessParam,Darkness);
        foreach(var material in _seatPaint) material.SetShaderParameter(DarknessParam,Darkness);
        _finish.SetShaderParameter(SunParam,RaceSun);
        _lawnPaint.SetShaderParameter(SunParam,RaceSun);
        _woodlandPaint.SetShaderParameter(SunParam,RaceSun);
        if(moving)
            RenderingServer.GlobalShaderParameterSet(ClockSun,new Vector4(RaceSun.X,RaceSun.Y,RaceSun.Z,Darkness));
        if(!moving || changed)
        {
            UpdateFloodlights();
            SyncFloodlights();
            _skyMaterial?.SetShaderParameter("live_clock",moving);
            _skyMaterial?.SetShaderParameter(DarknessParam,Darkness);
            _skyMaterial?.SetShaderParameter("sun_direction",RaceSun);
        }
        else FadeFloodlights();
        UpdateDaylight();
    }

    // Native and above use the same world-space lighting. Supersampling
    // changes pixel coverage, not the sun or the shadow split distances.
    public void SetLightingQuality(int quality)
    {
        bool detailed=quality>=2;
        if(_detailedLight==detailed) return;
        _detailedLight=detailed;
        _finish.SetShaderParameter("detailed_light",detailed);
        _lawnPaint.SetShaderParameter("detailed_light",detailed);
        _woodlandPaint.SetShaderParameter("detailed_light",detailed);
        _skyMaterial?.SetShaderParameter("detailed_light",detailed);
        SetShadowRange();
        UpdateDaylight();
    }

    void SetShadowRange()
    {
        if(_sun==null) return;
        // Close cascade for wheel and suspension detail. Keep the final
        // fade inside Woodland's caster radius even at the low sun angle.
        _sun.DirectionalShadowMode=_detailedLight
            ? DirectionalLight3D.ShadowMode.Parallel4Splits
            : DirectionalLight3D.ShadowMode.Parallel2Splits;
        _sun.DirectionalShadowMaxDistance=_detailedLight?184:148;
        _sun.DirectionalShadowSplit1=_detailedLight?.08f:.22f;
        _sun.DirectionalShadowSplit2=.23f;
        _sun.DirectionalShadowSplit3=.49f;
        _sun.DirectionalShadowFadeStart=.72f;
        _sun.DirectionalShadowBlendSplits=_detailedLight;
        _sun.ShadowBias=_detailedLight?.095f:.065f;
        _sun.ShadowNormalBias=_detailedLight?1.55f:1.25f;
    }

    void UpdateDaylight()
    {
        SetIndirectLighting((_previewIndirect ?? _detailedLight) && _perspective);
        if(_sun==null) return;
        float rain=_perspective?_rain:0;
        float cloud=(_detailedLight || _sunshine.HasValue) && _perspective?_overcast:0;
        float sun=_perspective?_sunshine??0:0;
        float daylight=_sunshine.HasValue?1.01f+.81f*sun:1.62f-.61f*rain;
        _sun.LightEnergy=_perspective?daylight:1.15f;
        var warmth=new Color("ffdead").Lerp(new Color("ffd298"),sun);
        _sun.LightColor=_perspective?warmth.Lerp(new Color("deebff"),cloud):new Color("fff5df");
        _sun.ShadowOpacity=1-.68f*cloud;
        float dark=_perspective?Darkness:0;
        if(dark>0)
        {
            _sun.LightEnergy*=1-.76f*dark;
            _sun.LightColor=_sun.LightColor.Lerp(new Color("ffac73"),dark*(1-cloud))
                .Lerp(new Color("baccf7"),Mathf.SmoothStep(.5f,1,dark));
            _sun.ShadowOpacity*=1-dark;
        }
        _sun.ShadowEnabled=_perspective && _shadows && _sun.ShadowOpacity>.01f;
        _air.FogLightColor=new Color("abc2d3").Lerp(new Color("94a4b4"),rain)
            .Lerp(new Color("eadac3"),.34f*sun).Lerp(new Color("192843"),dark);
        if(_canopyLight!=null)
        {
            _canopyLight.Visible=dark<.18f && _overcast<.2f;
            if(_canopyLight.Visible)
            {
                float strength=(1-Mathf.SmoothStep(0,.18f,dark))*(1-Mathf.SmoothStep(0,.2f,_overcast));
                _canopyPaint?.SetShaderParameter(SunParam,new Vector4(RaceSun.X,RaceSun.Y,RaceSun.Z,strength));
            }
        }
        _sun.ShadowBlur=_detailedLight?1.15f+cloud:1.45f;
        float scatter=(_detailedLight?.19f:.11f)*(1-cloud)+.045f*sun;
        // Godot 4.8 GLES3 switches shader variants at scatter > 0.001.
        // Keep the dry shader active through full cloud cover.
        const float minimumScatter=.0011f;
        if(_perspective && scatter<minimumScatter && _renderer=="gl_compatibility")
            scatter=minimumScatter;
        _air.FogSunScatter=scatter;
        if(_highveld || _lakeTown!=null) HighveldLighting();
    }
}
