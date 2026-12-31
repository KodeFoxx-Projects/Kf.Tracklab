using UnrealBuildTool;

public class TrackLabTarget : TargetRules
{
    public TrackLabTarget(TargetInfo target) : base(target)
    {
        Type = TargetType.Game;
        DefaultBuildSettings = BuildSettingsVersion.V8;
        IncludeOrderVersion = EngineIncludeOrderVersion.Unreal5_9;
        // Keep authoring bridges in the Editor target. UE 5.9 otherwise
        // re-enables several through transitive plugin dependencies.
        bDisabledPluginsOverrideDependencies = true;
        DisablePlugins.AddRange(new[] {
            "AIAssistant", "AgentCapability", "AllToolsets", "ToolsetRegistry",
            "ModelContextProtocol", "MCPClientToolset", "PythonScriptPlugin",
            "UnrealCanvasBridge", "MutableAgentSkills", "DataflowAgent"
        });
        ExtraModuleNames.Add("TrackLab");
    }
}
