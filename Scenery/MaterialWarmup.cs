using Godot;

namespace TrackLab;

// The first time a new material reaches the Compatibility renderer
// can cost a driver compile. Submit one clipped instance at scene load, before
// that draw would otherwise land on the first corner or a fast camera pan.
internal static class MaterialWarmup
{
    static bool Supported => DisplayServer.GetName()!="headless" &&
        RenderingServer.GetCurrentRenderingMethod()=="gl_compatibility";

    internal static void Submit(Node parent,MultiMesh source,Material? material=null)
    {
        if(!Supported) return;
        var copy=new MultiMesh {
            TransformFormat=source.TransformFormat, UseColors=source.UseColors,
            UseCustomData=source.UseCustomData, Mesh=source.Mesh, InstanceCount=1
        };
        // Same vertex format and material, outside all track camera clip
        // planes. The live mesh, instance count and culling stay untouched.
        copy.SetInstanceTransform(0,new Transform3D(Basis.Identity,Vector3.Down*20000));
        Submit(parent,new MultiMeshInstance3D { Multimesh=copy, MaterialOverride=material });
    }

    internal static void SubmitMesh(Node parent,MeshInstance3D source)
    {
        if(!Supported) return;
        Submit(parent,new MeshInstance3D {
            Mesh=source.Mesh, MaterialOverride=source.MaterialOverride, Position=Vector3.Down*20000
        });
    }

    static void Submit(Node parent,GeometryInstance3D proxy)
    {
        proxy.CastShadow=GeometryInstance3D.ShadowCastingSetting.Off;
        parent.AddChild(proxy);
        RenderingServer.InstanceSetIgnoreCulling(proxy.GetInstance(),true);
        RenderingServer.Singleton.Connect(RenderingServer.SignalName.FramePostDraw,
            new Callable(proxy,Node.MethodName.QueueFree),(uint)GodotObject.ConnectFlags.OneShot);
    }
}

// These materials first appear on a hairpin or a TV pan. Submit each
// once with the opening scene, including sessions that skip the flyover.
public partial class Trackside
{
    bool _clockPrepared,_flagsPrepared;

    internal void WarmVenueMaterials(bool prepareFlags=true)
    {
        terrain.WarmVenueMaterials();
        // The live MultiMesh has zero visible instances until the first
        // yellow. Compile the cloth variant without signalling a yellow or
        // changing either marshal's pose, even on a track without clocks.
        if(prepareFlags && !_flagsPrepared && flags is { InstanceCount: >0 })
        {
            MaterialWarmup.Submit(this,flags);
            _flagsPrepared=true;
        }
        if(_clockPrepared || _clockFaces is not { VisibleInstanceCount: >0 }) return;
        MaterialWarmup.Submit(this,_clockFaces);
        _clockPrepared=true;
    }
}

public partial class CircuitWorld
{
    bool _fabricPrepared,_towerPrepared;

    internal void WarmVenueMaterials()
    {
        if(!_fabricPrepared && _fabric is { Visible:true })
        {
            MaterialWarmup.SubmitMesh(this,_fabric);
            _fabricPrepared=true;
        }
        if(!_towerPrepared && _enduranceTower is { Visible:true })
        {
            foreach(var child in _enduranceTower.GetChildren())
                if(child is MeshInstance3D mesh) MaterialWarmup.SubmitMesh(this,mesh);
            _towerPrepared=true;
        }
    }
}
