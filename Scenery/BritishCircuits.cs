using V=System.Numerics.Vector2;

namespace TrackLab;

public partial class CircuitWorld
{
    static System.Collections.Generic.Dictionary<string,VenuePanel[]>? _britishParts;

    bool BritishPart(string name,V p,V axis,V front) =>
        AddPanels(_britishParts??=ReadPanels("res://Assets/TrackEdge/BritishCircuits.glb"),name,p,axis,front);

    // Keep landmarks on their original sites. A moved or edited layout
    // takes priority over spectator seating and the footbridge.
    void DrawBritishCircuit(Circuit c,bool low)
    {
        bool brands=c.VenueId==BrandsHatch.Id;
        var stripe=(brands?BrandsLinks:DoningtonLinks).Value[0][0];
        if(_clearance.Fits(stripe.Position,stripe.Tangent,3,stripe.Width+6)) return;
        bool Clear(V p,V f,float length,float width)=>
            _clearance.Fits(p,f,length,width) && ClearOfProps(p,f,length,width);
        void Stand(V p,V direction)
        {
            V f=V.Normalize(direction);
            if(!Clear(p,f,52,24)) return;
            _batch.Align(new Sample{Height=HeightAt(p)});
            Box(p,f,49,18,-6,-.4f,0x71777a);
            StandBlock(p,f,Right(f),MainStands.Count);
            MainStands.Add(p);
        }
        if(brands)
        {
            // The procedural garages are set back from the real pit lane.
            // Put race control at their east end, facing the start straight.
            V tower=new(22,43),along=V.Normalize(new V(1,-.482f));
            if(Clear(tower,along,14,14) && _clearance.BeyondRunoff(tower,7))
            {
                _batch.Align(new Sample{Height=HeightAt(tower)});
                if(BritishPart("RaceControl",tower,along,-Right(along)))
                {
                    if(!low) BritishPart("ControlFrames",tower,along,-Right(along));
                    _clearance.Grandstands.Add((tower,along*6,Right(along)*6));
                }
            }
            Stand(new(161,-98),new(1,-.28f)); // Paddock Hill
            Stand(new(353,78),new(-.2f,1));   // Hailwoods Hill
            V centre=new(296,185);
            V axis=V.Normalize(new V(1,.05f));
            if(Clear(centre-axis*24,axis,7,9) && Clear(centre+axis*24,axis,7,9) &&
                ClearOfProps(centre,axis,55,9))
            {
                _batch.Align(new Sample{Height=HeightAt(centre)});
                Box(centre,axis,51,4,6.6f,7.1f,0x667074);
                for(int sign=-1;sign<=1;sign+=2)
                {
                    var end=centre+axis*(sign*24);
                    Box(end,axis,3,4,-9,6.6f,0xb7b5ab);
                    var face=centre+Right(axis)*(sign*2);
                    Box(face,axis,51,.18f,6.45f,8.35f,0xb11c26);
                    Stencil(face+Right(axis)*(sign*.11f),Right(axis)*sign,6.73f,1.35f,"BRANDS HATCH",Edge);
                    if(!low)
                        for(int i=0;i<22;i++)
                            Box(end+axis*(sign*(1.6f+i*.36f)),axis,.37f,3.8f,-9,6.91f-i*.33f,0x929897);
                }
                SetFlyoverSite("Hailwoods Hill",centre,8);
            }
        }
        else
        {
            Stand(new(-373,-317),new(.70f,-.71f)); // Hollywood
            V hall=new(-192,47),axis=V.Normalize(new V(1,.185f));
            if(Clear(hall,axis,42,19))
            {
                _batch.Align(new Sample{Height=HeightAt(hall)});
                Box(hall,axis,39,16,-5,4.4f,0xdedfdc);
                Box(hall,axis,40,17,4.4f,5.1f,0x424a53);
                V front=hall+Right(axis)*8;
                Box(front,axis,33,.25f,.2f,3.9f,0x394857);
                Box(front,axis,19,.4f,3.8f,6.1f,0x1d3e64);
                Stencil(front+Right(axis)*.22f,Right(axis),4.15f,1.6f,"GARAGE 39",Edge);
                if(!low) for(int i=-8;i<=8;i++)
                    Box(front+axis*(2*i),axis,.16f,.32f,.2f,3.9f,0xd6d9db);
            }
            V bridge=new(385,-238),across=V.Normalize(new V(22,-20));
            // The surviving arches sit beside the modern road.
            if(Clear(bridge,across,33,6))
            {
                _batch.Align(new Sample{Height=HeightAt(bridge)});
                if(BritishPart("StarkeysBridge",bridge,across,Right(across)))
                {
                    if(!low) BritishPart("Masonry",bridge,across,Right(across));
                    SetFlyoverSite("Starkey’s Bridge",bridge,7.7f);
                }
            }
        }
        _batch.Align(default);
    }
}
