using Godot;

namespace TrackLab;

// The first time a new MultiMesh material reaches the Compatibility renderer
// can cost a driver compile. Submit one clipped instance at scene load, before
// that draw would otherwise land on the first corner or a fast camera pan.
internal static class MaterialWarmup
{
    internal static void Submit(Node parent,MultiMesh source,Material? material=null)
    {
        if(DisplayServer.GetName()=="headless" ||
            RenderingServer.GetCurrentRenderingMethod()!="gl_compatibility") return;
        var copy=new MultiMesh {
            TransformFormat=source.TransformFormat, UseColors=source.UseColors,
            UseCustomData=source.UseCustomData, Mesh=source.Mesh, InstanceCount=1
        };
        // Same vertex format and material, outside all track camera clip
        // planes. The live mesh, instance count and culling stay untouched.
        copy.SetInstanceTransform(0,new Transform3D(Basis.Identity,Vector3.Down*20000));
        var proxy=new MultiMeshInstance3D {
            Multimesh=copy, MaterialOverride=material,
            CastShadow=GeometryInstance3D.ShadowCastingSetting.Off
        };
        parent.AddChild(proxy);
        RenderingServer.InstanceSetIgnoreCulling(proxy.GetInstance(),true);
        RenderingServer.Singleton.Connect(RenderingServer.SignalName.FramePostDraw,
            new Callable(proxy,Node.MethodName.QueueFree),(uint)GodotObject.ConnectFlags.OneShot);
    }
}
