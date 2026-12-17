using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace TrackLab;

public partial class Studio
{
    // --smoke --lighting-probe. Hold the same camera and road position
    // for comparison, including the return to a dry Performance pass.
    async Task VerifyLighting(Func<Task> frame,Func<string,Task> capture)
    {
        static void Check(bool ok,string detail)
        {
            if(!ok) throw new InvalidOperationException("Lighting: "+detail);
        }
        StartRecording();
        SetProcess(false);
        muted=hudHidden=true;
        sound.Silence(true);
        controlsTime=0;
        captionMode=0;
        SetBroadcast(0);
        CameraMode(Chase.Chase);
        var sun=world.GetChildren().OfType<DirectionalLight3D>().Single();
        var air=world.GetChildren().OfType<WorldEnvironment>().Single().Environment;
        async Task Shot(string name,int preset,float rain)
        {
            SetQuality(preset);
            SetWeather(rain);
            UpdateLensFlares();
            if(rain>0) UpdateWeather(1f/30);
            await capture("Lighting-"+name);
            bool indirect=preset>=2 && RenderingServer.GetCurrentRenderingMethod()=="forward_plus";
            Check(air.SsilEnabled==indirect && air.SsaoEnabled==indirect && !air.SdfgiEnabled,
                name+" renderer and quality lighting budget");
            Check(sun.ShadowEnabled==(preset!=0) && air.FogEnabled,name+" effects");
            Check(sun.DirectionalShadowMode==(preset>=2?DirectionalLight3D.ShadowMode.Parallel4Splits:
                DirectionalLight3D.ShadowMode.Parallel2Splits),name+" cascades");
        }
        await Shot("Balanced",1,0);
        float reach=sun.DirectionalShadowMaxDistance;
        await Shot("Native",2,0);
        Check(sun.DirectionalShadowMaxDistance>reach && sun.DirectionalShadowSplit1*sun.DirectionalShadowMaxDistance<16,
            "near and far shadow coverage");
        Check(sun.GlobalBasis.Z.Dot(CircuitWorld.SunDirection)>.999f,"sky and shadow alignment");
        float dry=sun.LightEnergy;
        await Shot("Drizzle",2,.2f);
        float damp=sun.ShadowOpacity;
        await Shot("Rain",2,1);
        Check(sun.LightEnergy<dry && sun.ShadowOpacity<damp && damp<1 && sun.LightColor.B>sun.LightColor.R,
            "overcast colour and shadow contrast");
        SetWeather(0);
        Check(sun.ShadowOpacity==1 && sun.LightEnergy==dry && sun.LightColor.R>sun.LightColor.B,"dry recovery");
        world.Shadows(false);
        foreach(int preset in new[]{1,3,4})
        {
            world.SetLightingQuality(preset);
            Check(!sun.ShadowEnabled && (sun.DirectionalShadowMaxDistance>reach)==(preset>=2),
                "quality change overrode manual shadows");
        }
        await Shot("Low",0,0);
        Check(sun.DirectionalShadowMaxDistance==reach,"shadow range reset");
        SetQuality(2);
        EndSession();
        await frame();
        Check(!air.FogEnabled && !sun.ShadowEnabled && !air.SsilEnabled && !air.SsaoEnabled,"plan lighting");
        SetProcess(true);
        GD.Print("Lighting probe passed");
    }
}
