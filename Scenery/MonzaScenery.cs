using Godot;
using System;
using System.Collections.Generic;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class CircuitWorld
{
    static readonly Lazy<Sample[]> OldOval = new(() => Geometry.Build(Monza.Oval()).Road);
    readonly List<V> _monzaGlades = new();

    void ClearMonzaTrees()
    {
        foreach (var p in _monzaGlades) Reserve(_cleared,p,19);
    }

    void BuildMonza(Circuit c, Layout layout, bool low)
    {
        _monzaGlades.Clear();
        if (c.VenueId!=Monza.Id || layout.Road.Length<3) return;
        // The GP passes under the surviving north curve. The other routes
        // drive on the banking itself, so their road mesh already supplies it.
        bool modern = !layout.HasBridge && Array.Exists(layout.Road,s=>s.Covered);
        if (modern) OldBanking(layout,c.Width*.5f,low);
        var pit = layout.Pit;
        if (pit.Length<2) return;
        var centre = SampleAt(pit,pit[^1].Distance*.5f);
        V f=centre.Tangent, r=Right(f)*layout.PitSide;
        int bays=_clearance.GarageBays(centre.Position,f,r);
        if (bays<8) return;
        _batch.Align(centre,pit);
        V straight=centre.Position-r*V.Dot(centre.Position-pit[0].Position,r);
        for (int i=-2;i<=2;i++)
        {
            V pole=centre.Position+r*13+f*(i*16);
            Box(pole,f,.18f,.18f,8,18,Alloy);
            VenueFlag(pole,18,4.2f,CircuitFlag.Italy);
        }
        // The paired scoring towers flank the central grandstand.
        for (int side=-1;side<=1;side+=2)
        {
            V tower=straight-r*(c.Width*.5f+19)+f*(side*117);
            if (!_clearance.Fits(tower,f,12,10) || !ClearOfProps(tower,f,12,10)) continue;
            MonzaTower(tower,f,r,low);
            _monzaGlades.Add(tower);
            if (!modern) SetFlyoverSite("Torri di Monza",tower,25);
        }
        if (modern)
        {
            // The round podium is cantilevered over the pit wall, linked
            // to the garage gallery by a walkway above the service lane.
            V podium=straight+r*(c.Width*.5f+6)-f*(bays*6-30);
            if (_clearance.Fits(podium,f,8,7) && ClearOfProps(podium,f,8,7))
            {
                V gallery=centre.Position+r*10-f*(bays*6-30);
                MonzaPodium(podium,gallery,f,r,low);
                SetFlyoverSite("Podio di Monza",podium,11);
            }
        }
        _batch.Align(default);
    }

    void MonzaPodium(V p,V gallery,V f,V r,bool low)
    {
        const uint red=0xcd202e, green=0x00875c, ivory=0xfff9ef;
        int sides=low?16:32;
        float reach=V.Distance(p,gallery);
        V centre=(p+gallery)*.5f;
        Box(centre,r,reach,3.8f,6.42f,7,Alloy);
        for(int s=-1;s<=1;s+=2)
        {
            V rail=centre+f*(s*1.9f);
            Box(rail,r,reach,.12f,7,8.24f,red);
            Box(rail,r,reach,.16f,8.24f,8.34f,ivory);
            Stencil(rail+f*(s*.08f),-f*s,7.19f,.86f,"MONZA",ivory);
        }
        Band(p,-1,5.1f,1.3f,.97f,Alloy,sides);
        Band(p,5.1f,6.3f,.97f,4.6f,Alloy,sides);
        Band(p,6.3f,7,4.6f,4.6f,red,sides);
        Band(p,7,7,4.6f,0,ivory,sides);
        for(int i=0;i<sides;i++)
        {
            V a=Axis(i,sides)*4.55f,b=Axis(i+1,sides)*4.55f;
            if(V.Dot(a+b,r)>8.4f) continue;
            float offset=V.Dot(a+b,f);
            _batch.Quad(_batch.Aligned(p+a,7),_batch.Aligned(p+b,7),
                _batch.Aligned(p+b,8.25f),_batch.Aligned(p+a,8.25f),offset<-3?green:offset>3?red:ivory);
        }
        Band(p,8.25f,8.37f,4.61f,4.61f,Alloy,sides);
        for(int i=-1;i<=1;i++)
        {
            V pole=p+r*2+f*i*2.7f;
            Box(pole,f,.11f,.11f,7,12.6f,Alloy);
            VenueFlag(pole,12.5f,2.4f,CircuitFlag.Italy);
        }
    }

    void MonzaTower(V p,V f,V r,bool low)
    {
        const uint concrete=0xdedbc8, panel=0x182529;
        Box(p,f,5,4,-4,23,concrete);
        Box(p,f,7.4f,5.4f,10,23,panel);
        Box(p,f,8,6,23,23.5f,0xc83535);
        Box(p,f,.18f,.18f,23,30,Alloy);
        VenueFlag(p,29.9f,4.6f,CircuitFlag.Italy);
        if(low) return;
        for(int i=0;i<5;i++)
        {
            float y=11+i*2.3f;
            Box(p,f,7.6f,5.6f,y-.35f,y-.24f,concrete);
            string label=i==4?"GIRO":(4-i).ToString("00",System.Globalization.CultureInfo.InvariantCulture);
            Stencil(p+r*2.75f,-r,y,1.36f,label,0xffdc83);
            Stencil(p-f*3.75f,f,y,1.36f,label,0xffdc83);
        }
    }

    // Only the disused concrete curves are scenery. Stop their outer
    // shoulders before the live road, leaving the Serraglio span intact.
    void OldBanking(Layout layout,float half,bool low)
    {
        var ring=OldOval.Value;
        // Clear the highest edge of the edited road. Allow another 4 m
        // for the 1 m slab and 2.6 m drop across the 18 degree banking.
        float highest=float.NegativeInfinity;
        foreach(var s in layout.Road)
            if(V.DistanceSquared(s.Position,Monza.Underpass)<=24*24)
                highest=Math.Max(highest,s.Height+(half+Geometry.BridgeShoulder)*Math.Abs(BankGrade(s)));
        float minimum=highest+Geometry.BridgeClearance+4;
        float crest=Math.Clamp(11,minimum,minimum+2);
        const int stride=5;
        int step=low?2*stride:stride;
        Sample Deck(Sample s)
        {
            float distance=V.Distance(s.Position,Monza.Underpass);
            float rise=Mathf.SmoothStep(24,128,distance);
            return s with {Height=Mathf.Lerp(crest,HeightAt(s.Position)+1.2f,rise)};
        }
        for(int i=0;i<ring.Length-1;i+=stride)
        {
            var a=ring[i];
            if (a.Banking<5) continue;
            // Reserve the same glade along the old banking even when
            // neighbouring deck panels are merged for economy scenery.
            _monzaGlades.Add((a.Position+ring[Math.Min(i+stride,ring.Length-1)].Position)*.5f);
            if(i%step!=0) continue;
            var b=ring[Math.Min(i+step,ring.Length-1)];
            V mid=(a.Position+b.Position)*.5f;
            bool span=V.DistanceSquared(mid,Monza.Underpass)<42*42;
            if((!span && !_clearance.Fits(mid,a.Tangent,24,42)) || !ClearOfProps(mid,a.Tangent,24,18)) continue;
            a=Deck(a); b=Deck(b);
            Ribbon(a,b,-8,8,0,0x3b403eu,4,paving:(int)RoadFinish.Concrete);
            Ribbon(a,b,8,-8,-.64f,0x645f56);
            // Serraglio's ribs stay inside the 1 m slab clearance allowance.
            if(span)
            {
                for(int bay=-1;bay<=1;bay++)
                {
                    float edge=4*bay;
                    Ribbon(a,b,edge+.25f,edge-.25f,-.99f,0x443f34);
                    void BeamFace(float d)=>
                        _batch.Quad(At(a.Position+Right(a.Tangent)*d,EdgeHeight(a,d)-.64f),
                            At(a.Position+Right(a.Tangent)*d,EdgeHeight(a,d)-.99f),
                            At(b.Position+Right(b.Tangent)*d,EdgeHeight(b,d)-.99f),
                            At(b.Position+Right(b.Tangent)*d,EdgeHeight(b,d)-.64f),0x777368);
                    BeamFace(edge+.25f);
                    BeamFace(edge-.25f);
                }
            }
            for(int sign=-1;sign<=1;sign+=2)
            {
                float edge=sign*8;
                V x=a.Position+Right(a.Tangent)*edge,y=b.Position+Right(b.Tangent)*edge;
                float ax=EdgeHeight(a,edge), by=EdgeHeight(b,edge);
                void Side(float bottom,float top,uint paint) =>
                    _batch.Quad(At(x,ax+bottom),At(x,ax+top),At(y,by+top),At(y,by+bottom),paint);
                Side(-1,.11f,i/step%3==0?0x777669u:0x837f70u);
                Side(.11f,.28f,0xc0bcae);
                _batch.Align(new Sample {Height=ax});
                if(span && !low)
                {
                    Box(x,a.Tangent,.19f,.32f,-1,.27f,0x57534a);
                    Box(x,a.Tangent,.49f,.36f,-.2f,.15f,0x969184);
                }
                if(sign<0)
                {
                    Side(.72f,.96f,0x727975);
                    Box(x,a.Tangent,.21f,.21f,0,.98f,Alloy);
                }
                if(_clearance.Fits(a.Position,a.Tangent,6,20))
                {
                    var inward=-sign*Right(a.Tangent);
                    float seat=EdgeHeight(a,edge-sign)-ax;
                    Box(x+inward,a.Tangent,.86f,1.1f,-18,seat-.38f,0xa7a397);
                    if(!low) Brace(x+inward,-6,a.Position,a.Height-ax-.53f,.56f,0x979586);
                }
            }
        }
        _batch.Align(default);
    }
}
