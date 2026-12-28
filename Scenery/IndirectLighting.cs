using Godot;

namespace TrackLab;

public partial class CircuitWorld
{
    readonly string _renderer=RenderingServer.GetCurrentRenderingMethod();

    // The Windows Forward+ launcher opts in. Keep the compatibility renderer,
    // plan view and lower presets free of screen-space lighting passes.
    void SetIndirectLighting(bool detailed)
    {
        if(_renderer!="forward_plus") return;
        if(_air.SsilEnabled==detailed) return;
        _air.SsilRadius=2.2f;
        _air.SsilIntensity=.62f;
        _air.SsilSharpness=.87f;
        _air.SsaoRadius=.85f;
        _air.SsaoIntensity=1.35f;
        _air.SsaoLightAffect=.45f;
        _air.SsaoEnabled=detailed;
        _air.SsilEnabled=detailed;
    }
}
