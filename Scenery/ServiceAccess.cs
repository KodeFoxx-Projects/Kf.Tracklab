using System;
using System.Collections.Generic;
using Godot;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class CircuitWorld
{
    internal bool ReducedTrackside=>_coarse || _economy;
    internal readonly List<Transform3D> BayInverses=new();
}

public partial class Trackside
{
    readonly Dictionary<string,Mesh> shells=new();
    readonly Dictionary<string,Group> bays=new();
    internal readonly List<(int Board,V Centre)> ServiceBays=new();
    internal bool FittedBoards { get; private set; }
    internal ulong EquipmentLoadUs { get; private set; }

    internal int BayCount(string id)=>bays.TryGetValue(id,out var group)?
        group.Parts[0].mesh.VisibleInstanceCount:0;

    // One instanced draw per module. Keep metalwork separate so reduced
    // detail retains the complete shelter and both padded rail ends.
    void ReadEquipment()
    {
        if(shells.Count>0) return;
        const string path="res://Assets/TrackEdge/References.glb";
        if(!ResourceLoader.Exists(path)) return;
        ulong start=Time.GetTicksUsec();
        var source=GD.Load<PackedScene>(path).Instantiate<Node3D>();
        try
        {
            foreach(var node in source.GetChildren())
            {
                if(node is not MeshInstance3D part || part.Mesh?.GetSurfaceCount()!=1) continue;
                string id=part.Name;
                if(id is "Equal" or "Narrow" or "Wide") shells[id]=part.Mesh;
                else if(id is "Quay" or "Ardennes" or "Hardware")
                {
                    var group=bays[id]=groups[id]=new Group();
                    group.Parts.Add((Instances(id,TracksideMesh(part.Mesh,true)),part.Transform));
                }
            }
        }
        finally {source.Free();}
        EquipmentLoadUs=Time.GetTicksUsec()-start;
    }

    void ServiceAccess(Circuit c,Layout layout)
    {
        ServiceBays.Clear();
        terrain.BayInverses.Clear();
        if(!FittedBoards || layout.Pit.Length<2) return;
        var body=bays[c.VenueId==Antwerp.Id?"Quay":"Ardennes"];
        for(int i=0;i<Boards.Length && ServiceBays.Count<8;i++)
        {
            var board=Boards[i];
            if(board.Metres!=100) continue;
            // Keep the gate closed, behind the actual protection, even
            // when the user has replaced the default wall or moved a bend.
            // The Highveld approaches have open grass at the boards.
            // Look 15 m past turn-in where the runoff has a barrier.
            float offsetAlong=c.VenueId==Kyalami.Id?board.Metres+15:-15;
            float d=(board.Distance+layout.Length+offsetAlong)%layout.Length;
            int index=SurfaceMap.Interval(layout.Road,d);
            var s=layout.Road[index];
            var edge=clear.Edge(index,board.Side);
            if(edge.Material==BarrierMaterial.Open || s.Segment==layout.PitSegment) continue;
            V outwards=SurfaceMap.Right(s.Tangent)*board.Side;
            float offset=Math.Max(edge.Offset,clear.Gravel(index,board.Side).stop)+5.6f;
            V p=s.Position+outwards*offset;
            if(!clear.Fits(p,s.Tangent,8,3) || !clear.BeyondRunoff(p,3.9f) ||
               !terrain.ClearOfProps(p,s.Tangent,8,3)) continue;
            bool reserved=false;
            foreach(var other in _postFrames)
                if(V.DistanceSquared(p,new(other.Origin.X,other.Origin.Z))<9*9) reserved=true;
            if(reserved) continue;
            V front=-outwards;
            var basis=new Basis(Point(-SurfaceMap.Right(front)),Vector3.Up,Point(front));
            var frame=new Transform3D(basis,Point(p,terrain.HeightAt(p)-.42f));
            terrain.BayInverses.Add(frame.Inverse());
            body.Instances.Add(frame);
            if(!terrain.ReducedTrackside) bays["Hardware"].Instances.Add(frame);
            ServiceBays.Add((i,p));
        }
    }
}
