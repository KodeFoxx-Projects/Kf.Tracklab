using System;
using System.Collections.Generic;
using Godot;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class CircuitWorld
{
    internal ClearanceMap Clearance => _clearance;
    private readonly List<TrackProp> _placed = new();
    internal bool VisibleProp(TrackProp prop) => _placed.Contains(prop);

    // User placements take precedence over generated trackside buildings.
    internal bool ClearOfProps(V centre,V axis,float length,float width)
    {
        foreach (var prop in _placed)
            if (PropPlacement.Overlaps(prop,centre,axis,length,width)) return false;
        return true;
    }

    private void DrawProps(Circuit circuit,Layout layout)
    {
        DrawPlacedObjects(circuit,layout);
        // A placed object takes precedence over the decorative basin.
        _basinLake=_venue.Sign=="SILVER" && layout.Length>100 &&
            PropPlacement.Fits(BasinLake,_clearance,layout) &&
            ClearOfProps(new V(BasinLake.X,BasinLake.Y),V.UnitX,158,100) &&
            DrawWaterBody(BasinLake);
    }

    private void DrawPlacedObjects(Circuit circuit,Layout layout)
    {
        _aircraftSpots.Clear();
        _regionalSpots.Clear();
        _placed.Clear();
        foreach(var path in circuit.Rivers??[])
        {
            V? last=null;
            foreach(var sample in Watercourse.Sample(path))
            {
                V p=sample.Position;
                if(last is {} q && V.DistanceSquared(q,p)<24*24 && p!=path[^1].Position) continue;
                RegisterWater(p,ReadTerrain(p)-.5f,sample.Width*.5f+14);
                last=p;
            }
        }
        if (circuit.Props == null) return;
        foreach (var prop in circuit.Props)
        {
            if (_placed.Count==PropPlacement.Limit) break;
            if (!prop.Valid()) continue;
            var p = new V(prop.X,prop.Y);
            var f = PropPlacement.Forward(prop.Angle);
            var (width,depth) = PropPlacement.Size(prop);
            _placed.Add(prop);
            if (PropPlacement.IsWater(prop.Kind))
            {
                RegisterWater(p,ReadTerrain(p)-.5f,.5f*MathF.Sqrt(width*width+depth*depth));
                continue;
            }
            int start=_batch.Count;
            var r = Right(f);
            float height = _terrain.Ground(p,out _);
            if (prop.Kind == PropKind.Tree)
            {
                float yaw = Mathf.DegToRad(-prop.Angle);
                Crown(p,-.6f,8,.63f,.41f,0x795b43,0,.7f,baseHeight:height);
                Crown(p,2,6,1.2f,4.9f,Leaves[1],yaw,.68f,baseHeight:height);
                Crown(p,6,10,4.9f,4,Leaves[1],yaw,.94f,baseHeight:height);
                Crown(p,10,14,4,0,Leaves[1],yaw,1.14f,baseHeight:height);
                _batch.FitProp(start,prop);
                continue;
            }

            // A level plinth meets the terrain at the highest sampled point.
            // Keep the wheels, hangar doors and steps on the same datum.
            float low = height;
            int across=Math.Max(1,(int)MathF.Ceiling(width/24));
            int along=Math.Max(1,(int)MathF.Ceiling(depth/24));
            for (int i=-across;i<=across;i++)
            for (int j=-along;j<=along;j++)
            {
                float h = _terrain.Ground(p+r*(i*width*.5f/across)+f*(j*depth*.5f/along),out _);
                height = Math.Max(height,h);
                low = Math.Min(low,h);
            }
            var (defaultWidth,defaultLength)=PropPlacement.Size(prop.Kind);
            _batch.Align(new Sample { Height = height });
            if (height-low>.05f)
                Box(p,f,defaultLength,defaultWidth,low-height-.6f,-.39f,0x879291);
            else
                _batch.Flat(p,f,defaultLength,defaultWidth,-.39f,0x879291,1);
            switch (prop.Kind)
            {
                case PropKind.Aircraft: JetStand(p,f,width/defaultWidth,depth/defaultLength); break;
                case PropKind.Hangar: HangarBuilding(p,f,true); break;
                case PropKind.Tower: ControlTower(p,false,Mathf.DegToRad(-prop.Angle)); break;
                case PropKind.Grandstand:
                    MainStands.Add(p);
                    StandBlock(p,r,f,_placed.Count,StandType.Placed,width/defaultWidth,depth/defaultLength);
                    break;
            }
            _batch.FitProp(start,prop);
        }
    }
}
