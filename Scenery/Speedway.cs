using Godot;
using System;
using System.Collections.Generic;
using V=System.Numerics.Vector2;

namespace TrackLab;

public partial class CircuitWorld
{
    static Dictionary<string,VenuePanel[]>? _speedway;

    bool SpeedwayPart(string id,V p,V axis,V front) =>
        AddPanels(_speedway??=ReadPanels("res://Assets/TrackEdge/Speedway.glb"),id,p,axis,front);

    // Both the oval and infield start at the bricks but travel in opposite
    // directions. Keep race control on the infield behind the service lane.
    void DrawPagoda(Layout layout)
    {
        var start=SampleAt(layout.Road,layout.StartDistance);
        V axis=start.Tangent, inside=Right(axis)*layout.PitSide;
        var p=start.Position+inside*(start.Width*.5f+66);
        if(!_clearance.Fits(p,axis,47,24) || !ClearOfProps(p,axis,47,24) ||
           !_clearance.BeyondRunoff(p,26)) return;
        _batch.Align(start with { Height=HeightAt(p), Grade=0, Banking=0 });
        if(!SpeedwayPart("Pagoda",p,axis,-inside)) return;
        if(!ReducedTrackside) SpeedwayPart("Mullions",p,axis,-inside);
        Box(p,axis,46,23,-2,.14f,0x939fa1);
        Box(p-inside*10,axis,32,1,6.65f,10.03f,0x152536);
        Stencil(p-inside*10.56f,inside,7.15f,2.38f,"INDIANAPOLIS",0xfff8ec);
        VenueFlag(p+inside,60.57f,6.1f,CircuitFlag.Chequer,0x141b27,Edge);
        _clearance.Grandstands.Add((p,axis*23,inside*11));
        // Keep the crossing below the gantry open and preserve the actual
        // pit merge when an edited route shortens the available frontage.
        var plaza=p-inside*20;
        if(_clearance.Fits(plaza,axis,54,18) && ClearOfProps(plaza,axis,54,18))
            _batch.Flat(plaza,axis,54,18,.07f,0x848786,1);
        for(int side=-1;side<=1;side+=2)
        {
            var wing=p+axis*(side*47);
            if(!_clearance.Fits(wing,axis,47,19) || !ClearOfProps(wing,axis,47,19) ||
               !_clearance.BeyondRunoff(wing,25) || Math.Abs(HeightAt(wing)-HeightAt(p))>1.5f) continue;
            Box(wing,axis,46,16,-2,4.8f,0x778490);
            Box(wing,axis,46,17,4.8f,5.4f,Edge);
            Box(wing,axis,45,15,5.4f,9.3f,0x335064);
            Box(wing,axis,46,17,9.3f,9.85f,Edge);
            for(int j=-3;j<=3;j++)
            {
                var bay=wing+axis*(j*6);
                Box(bay-inside*8,axis,5.4f,.35f,.2f,4.35f,0x233440);
                Box(bay-inside*7.6f,axis,.32f,.25f,5.4f,9.3f,Edge);
                if(j%2==0)
                {
                    Box(bay,axis,.12f,.12f,9.85f,15,Alloy);
                    VenueFlag(bay,15,3.8f,CircuitFlag.Slashes,0x2d416b,Edge,0xc93042);
                }
            }
            _clearance.Grandstands.Add((wing,axis*23,inside*9));
        }
        RaceControl=p;
        SetFlyoverSite("Pagoda",p,48);
    }

    // One bank of spectators per deck. The three coloured seating tiers have
    // the same pitch, height and stair gaps as the standard spectator mesh.
    bool DrawSpeedwayStands(Layout layout)
    {
        if(layout.Length<900) return false;
        bool built=false;
        for(int i=-7;i<=7;i++)
        {
            float d=(layout.StartDistance+layout.Length+i*50)%layout.Length;
            int index=SurfaceMap.Interval(layout.Road,d);
            var sample=layout.Road[index];
            if(sample.OnBridge || sample.Covered) continue;
            V axis=sample.Tangent, outside=Right(axis);
            float offset=Math.Max(_clearance.Edge(index,1).Offset,_clearance.Gravel(index,1).stop)+13;
            var p=sample.Position+outside*offset;
            V centre=p+outside*21;
            if(!_clearance.Fits(centre,axis,50,60) || !ClearOfProps(centre,axis,50,60)) continue;
            // A level tread needs a plinth where the banking runs out.
            float left=HeightAt(p-axis*24),right=HeightAt(p+axis*24);
            float ground=Math.Max(HeightAt(p),Math.Max(left,right));
            if(ground-Math.Min(left,right)>5) continue;
            _batch.Align(sample with { Height=ground, Grade=0, Banking=0 });
            if(!SpeedwayPart("Terrace",p,axis,-outside)) continue;
            Box(centre,axis,47.9f,57.7f,-7,.05f,0x566270);
            if(Math.Abs(i)<=2)
            {
                SpeedwayPart("Club",p,axis,-outside);
                if(!ReducedTrackside) SpeedwayPart("Balcony",p,axis,-outside);
            }
            if(i==0)
            {
                Box(p+outside*39,axis,32,1,32.9f,36.26f,0x1e3d6c);
                Stencil(p+outside*38.42f,outside,33.32f,2.45f,"DAYTONA",0xfffcf4);
            }
            for(int tier=0;tier<3;tier++)
            {
                var frame=new Transform3D(new Basis(At(axis,0),Vector3.Up,At(-outside,0)),
                    At(p+outside*(tier*17),ground+tier*11));
                _seats.Add(new(StandType.Main,frame,false,_seats.Count));
            }
            MainStands.Add(p);
            _clearance.Grandstands.Add((centre,axis*24,outside*30));
            if(i==0) SetFlyoverSite("Tri-oval",centre,36);
            built=true;
        }
        return built;
    }
}
