using UnrealBuildTool;

public class TrackLab : ModuleRules
{
    public TrackLab(ReadOnlyTargetRules target) : base(target)
    {
        PCHUsage = PCHUsageMode.UseExplicitOrSharedPCHs;
        PrivateDependencyModuleNames.AddRange(new[] {
            "Core", "CoreUObject", "Engine", "InputCore", "RHI", "RenderCore", "Json", "ProceduralMeshComponent", "AudioExtensions", "SlateCore", "ApplicationCore"
        });
    }
}
