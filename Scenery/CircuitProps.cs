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
        if (circuit.Props == null) return;
        foreach (var prop in circuit.Props)
        {
            if (_placed.Count==PropPlacement.Limit) break;
            // Moving a knot across a prop hides it until the road is clear.
            if (!PropPlacement.Fits(prop,_clearance,layout)) continue;
            var p = new V(prop.X,prop.Y);
            var f = PropPlacement.Forward(prop.Angle);
            var (width,depth) = PropPlacement.Size(prop.Kind);
            if (!ClearOfProps(p,f,depth,width)) continue;
            if (PropPlacement.IsWater(prop.Kind))
            {
                if (DrawWaterBody(prop)) _placed.Add(prop);
                continue;
            }
            _placed.Add(prop);
            var r = Right(f);
            float height = _terrain.Ground(p,out _);
            if (prop.Kind == PropKind.Tree)
            {
                float yaw = Mathf.DegToRad(-prop.Angle);
                Crown(p,-.6f,8,.63f,.41f,0x795b43,0,.7f,baseHeight:height);
                Crown(p,2,6,1.2f,4.9f,Leaves[1],yaw,.68f,baseHeight:height);
                Crown(p,6,10,4.9f,4,Leaves[1],yaw,.94f,baseHeight:height);
                Crown(p,10,14,4,0,Leaves[1],yaw,1.14f,baseHeight:height);
                continue;
            }

            // A level plinth meets the terrain at the highest sampled point.
            // Keep the wheels, hangar doors and steps on the same datum.
            float low = height;
            for (int i=-1;i<=1;i++)
            for (int j=-1;j<=1;j++)
            {
                float h = _terrain.Ground(p+r*(i*width*.5f)+f*(j*depth*.5f),out _);
                height = Math.Max(height,h);
                low = Math.Min(low,h);
            }
            _batch.Align(new Sample { Height = height });
            if (height-low>.05f)
                Box(p,f,depth,width,low-height-.6f,-.39f,0x879291);
            else
                _batch.Flat(p,f,depth,width,-.39f,0x879291,1);
            switch (prop.Kind)
            {
                case PropKind.Aircraft: JetStand(p,f); break;
                case PropKind.Hangar: HangarBuilding(p,f,true); break;
                case PropKind.Tower: ControlTower(p,false,Mathf.DegToRad(-prop.Angle)); break;
                case PropKind.Grandstand: StandBlock(p,r,f,_placed.Count); break;
            }
        }
    }
}
