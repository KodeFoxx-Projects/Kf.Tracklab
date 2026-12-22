using System;
using Godot;

namespace TrackLab;

public partial class RaceCar
{
    // Keep only small CPU buffers between showroom and race. Merging into
    // the existing chassis preserves its material, damage and draw count.
    private sealed record SkinMesh(Vector3[] Positions,Vector3[] Normals,int[] Indices,bool[]? AboveBeltline);
    private static SkinMesh? _hatchSkin,_coupeSkin,_mirageSkin;
    private static SkinMesh? _kesselSkin,_ironvaleSkin,_borealSkin;

    private static SkinMesh? ReadSkin(string path)
    {
        if(!ResourceLoader.Exists(path)) return null;
        var root=ResourceLoader.Load<PackedScene>(path)?.Instantiate<Node3D>();
        if(root==null) return null;
        try
        {
            var parts=root.FindChildren("*","MeshInstance3D",true,false);
            var child=root as MeshInstance3D ?? (parts.Count==1?parts[0] as MeshInstance3D:null);
            if(child?.Mesh==null || child.Mesh.GetSurfaceCount()!=1) return null;
            using var arrays=child.Mesh.SurfaceGetArrays(0);
            using var vertices=arrays[(int)Mesh.ArrayType.Vertex];
            using var normals=arrays[(int)Mesh.ArrayType.Normal];
            using var indices=arrays[(int)Mesh.ArrayType.Index];
            using var uv=arrays[(int)Mesh.ArrayType.TexUV];
            var p=vertices.AsVector3Array();
            var n=normals.AsVector3Array();
            var ids=indices.AsInt32Array();
            if(p.Length==0 || p.Length!=n.Length || ids.Length==0 || ids.Length%3!=0 ||
                Array.Exists(ids,index=>(uint)index>=p.Length)) return null;
            var transform=child.Transform;
            for(Node? node=child.GetParent();node is Node3D parent;node=parent.GetParent())
                transform=parent.Transform*transform;
            var basis=transform.Basis.Inverse().Transposed();
            for(int i=0;i<p.Length;i++)
            {
                p[i]=transform*p[i];
                n[i]=(basis*n[i]).Normalized();
            }
            // The embossed pillars overlap the shader's dark cabin mask.
            // The authoring mesh flags them as plain painted panels.
            var upper=uv.VariantType==Variant.Type.PackedVector2Array?
                Array.ConvertAll(uv.AsVector2Array(),v=>v.X>.5f):null;
            return new(p,n,ids,upper?.Length==p.Length?upper:null);
        }
        finally { root.Free(); }
    }

    internal sealed partial class Coachwork
    {
        public bool Sculpted { get; private set; }

        public bool ImportSkin(bool hatch)
        {
            var skin=hatch?(_hatchSkin??=ReadSkin("res://Assets/CupCars/ClioCup.glb"))
                :(_coupeSkin??=ReadSkin("res://Assets/CupCars/M2CS.glb"));
            Sculpted=AppendSkin(skin,new Vector2(0,hatch?9:10));
            return Sculpted;
        }

        public bool ImportMiragePods()
            =>AppendSkin(_mirageSkin??=ReadSkin("res://Assets/Mirage/MirageLM.glb"),Vector2.Down);

        public bool ImportKessel()
            =>AppendSkin(_kesselSkin??=ReadSkin("res://Assets/Trucks/Kessel.glb"),Vector2.Down);

        public bool ImportIronvale()
            =>AppendSkin(_ironvaleSkin??=ReadSkin("res://Assets/Trucks/Ironvale.glb"),Vector2.Down);

        public bool ImportBoreal()
            =>AppendSkin(_borealSkin??=ReadSkin("res://Assets/Trucks/Boreal.glb"),Vector2.Down);

        private bool AppendSkin(SkinMesh? skin,Vector2 style)
        {
            if(skin==null) return false;
            var red=new Color((Red<<8)|255u);
            int total=_xyz.Count+skin.Indices.Length;
            _xyz.EnsureCapacity(total);
            _normal.EnsureCapacity(total);
            _color.EnsureCapacity(total);
            _style.EnsureCapacity(total);
            foreach(int index in skin.Indices)
            {
                _xyz.Add(skin.Positions[index]);
                _normal.Add(skin.Normals[index]);
                _color.Add(red);
                _style.Add(skin.AboveBeltline?[index]==true?Vector2.Down:style);
            }
            return true;
        }
    }
}
