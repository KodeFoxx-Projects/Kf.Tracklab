using UnrealBuildTool;

public class TrackLabEditorTarget : TargetRules
{
    public TrackLabEditorTarget(TargetInfo target) : base(target)
    {
        Type = TargetType.Editor;
        DefaultBuildSettings = BuildSettingsVersion.V8;
        IncludeOrderVersion = EngineIncludeOrderVersion.Unreal5_9;
        ExtraModuleNames.Add("TrackLab");
    }
}
