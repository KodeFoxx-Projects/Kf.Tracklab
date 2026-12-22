using Godot;

namespace TrackLab;

public partial class CircuitWorld
{
    bool _detailedLight;

    // Native and above use the same world-space lighting. Supersampling
    // changes pixel coverage, not the sun or the shadow split distances.
    public void SetLightingQuality(int quality)
    {
        bool detailed=quality>=2;
        if(_detailedLight==detailed) return;
        _detailedLight=detailed;
        _finish.SetShaderParameter("detailed_light",detailed);
        if(_air.Sky.SkyMaterial is ShaderMaterial sky) sky.SetShaderParameter("detailed_light",detailed);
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
        _sun.DirectionalShadowBlendSplits=true;
        _sun.ShadowBias=_detailedLight?.095f:.065f;
        _sun.ShadowNormalBias=_detailedLight?1.55f:1.25f;
    }

    void UpdateDaylight()
    {
        SetIndirectLighting(_detailedLight && _perspective);
        if(_sun==null) return;
        float rain=_perspective?_rain:0;
        float cloud=(_detailedLight || _sunshine.HasValue) && _perspective?_overcast:0;
        float sun=_perspective?_sunshine??0:0;
        float daylight=_sunshine.HasValue?1.01f+.81f*sun:1.62f-.61f*rain;
        _sun.LightEnergy=_perspective?daylight:1.15f;
        var warmth=new Color("ffdead").Lerp(new Color("ffd298"),sun);
        _sun.LightColor=_perspective?warmth.Lerp(new Color("deebff"),cloud):new Color("fff5df");
        _sun.ShadowOpacity=1-.68f*cloud;
        _sun.ShadowBlur=_detailedLight?1.15f+cloud:1.45f;
        float scatter=(_detailedLight?.19f:.11f)*(1-cloud)+.045f*sun;
        // Godot 4.8 GLES3 switches shader variants at scatter > 0.001.
        // Keep the dry shader active through full cloud cover.
        const float minimumScatter=.0011f;
        if(_perspective && scatter<minimumScatter && RenderingServer.GetCurrentRenderingMethod()=="gl_compatibility")
            scatter=minimumScatter;
        _air.FogSunScatter=scatter;
    }
}
