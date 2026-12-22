using Godot;
using System;
using System.Collections.Generic;

namespace TrackLab;

public partial class CircuitWorld
{
    readonly BarrierCaps _tyreCaps=new("Tyre"), _moduleCaps=new("Module");
    PackedScene? _capScene;

    // Keep the continuous belt and its collision face at both detail levels.
    // Fit the crowns behind it using the same graded, banked top as Strip().
    sealed class BarrierCaps(string family)
    {
        readonly List<(Transform3D Pose, Color Paint)> placements=new();
        MultiMeshInstance3D? node;
        MultiMesh? batch;
        Mesh? full, low;

        public void Clear()
        {
            placements.Clear();
            if(node!=null) node.Visible=false;
        }

        public void Place(Vector3 a,Vector3 b,Vector3 backA,Vector3 backB,float depth,uint paint)
        {
            var along=b-a;
            float length=new Vector2(along.X,along.Z).Length();
            if(length<.35f) return;
            // Offset transitions can be many metres long but only a few
            // centimetres deep. Omit detail where a tile would be edge-on.
            if(Math.Abs(along.Cross((backA+backB)*.5f).Y)<length*.45f) return;
            bool tyre=family=="Tyre";
            int count=Math.Max(1,(int)MathF.Round(length/(tyre?.94f:1.55f)));
            var tint=tyre?Colors.White:new Color((paint<<8)|255u);
            tint.A=.5f; // The opaque track shader uses this channel to identify cap instances.
            for(int i=0;i<count;i++)
            {
                float t=(i+.5f)/count;
                var back=backA.Lerp(backB,t)*depth;
                var axis=(along+(backB-backA)*(.5f*depth))/count;
                // Both parts are symmetric. Keep the basis right handed.
                if(axis.Cross(back).Y>0) axis=-axis;
                var basis=new Basis(axis,Vector3.Up,back);
                placements.Add((new(basis,a.Lerp(b,t)+back*.5f),tint));
            }
        }

        // Reuse the scenery refresh radius so a fast camera cut or venue
        // switch refreshes both groups without re-uploading every frame.
        public void Draw(CircuitWorld owner,Vector3 eye)
        {
            if(placements.Count==0 || !owner._perspective)
            {
                if(node!=null) node.Visible=false;
                return;
            }
            if(node==null || batch==null)
            {
                const string path="res://Assets/Barriers/Caps.glb";
                if(!ResourceLoader.Exists(path)) return;
                // Keep one importer for both families and retain the MultiMesh
                // wrapper across camera refreshes and detail changes.
                owner._capScene??=GD.Load<PackedScene>(path);
                var root=owner._capScene.Instantiate<Node3D>();
                try
                {
                    full=(root.FindChild(family,true,false) as MeshInstance3D)?.Mesh;
                    low=(root.FindChild(family+"Low",true,false) as MeshInstance3D)?.Mesh;
                }
                finally { root.Free(); }
                if(full==null || low==null) return;
                batch=new MultiMesh { TransformFormat=MultiMesh.TransformFormatEnum.Transform3D, UseColors=true };
                node=new MultiMeshInstance3D {
                    Name=family+"Caps", MaterialOverride=owner._finish,
                    CastShadow=GeometryInstance3D.ShadowCastingSetting.Off,
                    Multimesh=batch
                };
                owner.AddChild(node);
            }
            bool reduced=owner._coarse || owner._economy;
            batch.Mesh=reduced?low:full;
            float radius=MoveThreshold+(reduced?95:170);
            int count=0;
            foreach(var (pose,paint) in placements)
            {
                var delta=eye-pose.Origin;
                if(delta.X*delta.X+delta.Z*delta.Z>radius*radius) continue;
                if(count==0 && batch.InstanceCount<placements.Count) batch.InstanceCount=placements.Count;
                batch.SetInstanceTransform(count,pose);
                batch.SetInstanceColor(count++,paint);
            }
            batch.VisibleInstanceCount=count;
            node.Visible=count>0;
        }
    }
}
