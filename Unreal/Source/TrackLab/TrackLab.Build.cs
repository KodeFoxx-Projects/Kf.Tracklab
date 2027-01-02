using UnrealBuildTool;

public class TrackLab : ModuleRules
{
    public TrackLab(ReadOnlyTargetRules target) : base(target)
    {
        PCHUsage = PCHUsageMode.UseExplicitOrSharedPCHs;
        PrivateDependencyModuleNames.AddRange(new[] {
            "Core", "CoreUObject", "Engine", "InputCore", "RHI", "RenderCore", "Json", "ProceduralMeshComponent", "AudioExtensions", "VorbisAudioDecoder", "SlateCore", "ApplicationCore"
        });
        if (target.Type == TargetType.Game)
        {
            RuntimeDependencies.Add("$(ProjectDir)/Content/CircuitCards/*.png",
                "$(ProjectDir)/../Assets/CircuitCards/*.png", StagedFileType.UFS);
            RuntimeDependencies.Add("$(ProjectDir)/Content/Fonts/BarlowCondensed-SemiBoldItalic.ttf",
                "$(ProjectDir)/../Assets/BarlowCondensed-SemiBoldItalic.ttf", StagedFileType.UFS);
            RuntimeDependencies.Add("$(ProjectDir)/Content/Inspection/Audio/GTIdle.ogg",
                "$(ProjectDir)/../Assets/Audio/GTIdle.ogg", StagedFileType.UFS);
            foreach (string cue in new[] { "focus", "click", "back", "confirm" })
                RuntimeDependencies.Add($"$(ProjectDir)/Content/Inspection/Interface/{cue}.ogg",
                    $"$(ProjectDir)/../Assets/Interface/{cue}.ogg", StagedFileType.UFS);
            RuntimeDependencies.Add("$(ProjectDir)/Content/Inspection/Radio/Recovery.pcm", StagedFileType.UFS);
        }
        if (target.Platform == UnrealTargetPlatform.Win64 && target.Type != TargetType.Server)
        {
            PrivateDependencyModuleNames.AddRange(new[] { "MoviePlayer", "Slate" });
        }
    }
}
