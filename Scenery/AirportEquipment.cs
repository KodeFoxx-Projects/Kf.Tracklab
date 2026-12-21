using System;
using Godot;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class CircuitWorld
{
    // West threshold faces east. The parallel runway suffixes exchange
    // sides when seen from the opposite end of the retired airfield.
    private static string RunwayCode(float y,float x) => y<0
        ? x<0 ? "09L" : "27R"
        : x<0 ? "09R" : "27L";

    private void ApproachLights(V p,V f,V r)
    {
        // Remnants of the lead-in array on low stands before the threshold.
        // The large closure cross stays the strongest mark on the deck.
        for (int n=0;n<3;n++)
        {
            V lead=p-f*(88+n*9);
            Box(lead,f,.52f,10,-.3f,.14f,0x6a726e);
            for (int j=-2;j<=2;j++)
                Box(lead+r*(j*2),f,.74f,.86f,.14f,.62f,0xffe6aa);
        }
        for(int side=-1;side<=1;side+=2)
        {
            V edge=p+r*(side*26);
            for (int i=0;i<6;i++)
            {
                V lamp=edge+f*(i*33-85);
                Box(lamp,f,1.22f,1.22f,-.39f,.35f,0x3c4652);
                Box(lamp,f,.86f,.86f,.35f,.83f,i==0?0xe5432bu:0xe9e5d6u);
            }
            for(int i=0;i<4;i++)
            {
                V unit=p-f*84+r*(side*(13+i*2.7f));
                Box(unit,f,1.4f,2,-.4f,1.2f,0x354151);
                Box(unit-f*.74f,f,.14f,1.72f,.42f,1.12f,i<2?0xef4027u:Edge);
            }
        }
    }

    private void TaxiDirection(V p,V view,string location,string runway)
    {
        var r=Right(view);
        for (int i=-1;i<=1;i+=2)
            Box(p+r*(i*3.1f),view,.38f,.46f,-.4f,1.3f,0x414951);
        Box(p,view,.51f,11.3f,.56f,3.8f,0x202c36);
        Box(p+r*1.65f-view*.28f,view,.14f,7.77f,.73f,3.63f,0xb02f29);
        Stencil(p-r*3.94f-view*.38f,view,1.1f,2.1f,location,TaxiYellow);
        Stencil(p+r*1.65f-view*.41f,view,1.1f,2.1f,runway,Edge);
    }

    private void Windsock(V p)
    {
        Box(p,V.UnitX,.35f,.35f,-.41f,12.3f,0x566370);
        Box(p,V.UnitX,.63f,.63f,12.3f,12.78f,0xd6442b);
        ClothGrid(_batch.Aligned(p,11),7.3f,0,5,_economy?5:8,true);
    }

    private static readonly string[] GateNumbers=["520","521","522","523","524","525","526","527","528","529"];
    private void DockingSign(V gate,V outwards,int number)
    {
        // High-contrast docking signs face the apron. Keep the centreline
        // under the gate number even where the bridge remains retracted.
        V mount=gate+outwards*40;
        Box(mount,outwards,.91f,12,12,18.75f,0x192331);
        Box(mount+outwards*.52f,outwards,.23f,11.48f,12.31f,12.9f,TaxiYellow);
        Stencil(mount+outwards*.72f,-outwards,13.55f,4.35f,GateNumbers[number],0xffcd38);
        Box(mount,outwards,.85f,.85f,9.35f,12,0x243042);
        Box(mount,outwards,.94f,2.85f,8.35f,10.64f,0x192331);
        Box(mount+outwards*.51f,outwards,.15f,1.94f,9.9f,10.2f,0xd94423);
        for(int side=-1;side<=1;side+=2)
            Brace(gate+outwards*33+V.UnitX*(side*4),10,mount+V.UnitX*(side*4),12,.43f,0x90999e);
    }

    private void JetBridge(V bridge,V outwards,int side)
    {
        // Telescoping panels, glass mullions, the flexible bellows at the
        // aircraft end, and a narrow two-rail inspection walk.
        V r=V.UnitX*side;
        V pivot=bridge+outwards*69;
        for(int i=0;i<7;i++)
        {
            V joint=bridge+outwards*(37+i*4.8f);
            Box(joint,outwards,.36f,5.48f,5,9.3f,0xb9c3c6);
        }
        Box(bridge+outwards*52+r*2.46f,outwards,33,.21f,9.8f,10.04f,0x555f60);
        for(int i=0;i<4;i++)
            Box(bridge+outwards*(36+i*10.6f)+r*2.46f,outwards,.15f,.2f,9,10,0x646b72);
        for (int i=0;i<4;i++)
            Box(pivot+outwards*2-r*(1.4f+i*1.5f),outwards,5.28f,.45f,4.86f,9.25f,0x1d2c37);
        Box(pivot+r*2.41f,outwards,3.21f,1.92f,9,10.15f,0xbcc5c6);
        for (int s=-1;s<=1;s+=2)
            Box(pivot+r*(2*s),outwards,2.72f,.74f,-.4f,1.19f,0x1b2532);
    }

    private void ApronSeams(V centre)
    {
        // Dark expansion joints and occasional tar repairs, under the
        // boarding paint. Stops inside the footprint of the main apron.
        for (int x=-11;x<=11;x++)
            _batch.Flat(centre+V.UnitX*(x*20),V.UnitY,274,.14f,-.375f,0x6f7776);
        for (int side=-1;side<=1;side+=2)
        for (int i=0;i<5;i++)
        {
            V joint=centre+V.UnitY*(side*(47+20*i));
            _batch.Flat(joint,V.UnitX,478,.17f,-.364f,0x777e7a);
            _batch.Flat(joint+V.UnitX*(side*(i*83-163)),V.Normalize(new V(6,side)),17,.58f,-.35f,0x6e7472);
        }
    }

    private void Refueller(V p,V f)
    {
        var r=Right(f);
        Box(p,f,14.4f,3,.44f,1.12f,0x546061);
        for (int i=-1;i<=1;i++)
        {
            var axle=p+f*(i*5.4f);
            Box(axle,f,1.35f,3.33f,-.38f,.98f,0x272d31);
        }
        var cab=p+f*5.55f;
        Box(cab,f,3.4f,3.2f,.78f,2.35f,0xe9cc75);
        Box(cab,f,3.31f,3.16f,2.35f,3.67f,0x375363);
        Box(cab,f,3.44f,3.27f,3.67f,4.05f,Edge);
        var tank=p-f*1.71f;
        Vector3 Shell(int i,float d)
        {
            float a=i*MathF.Tau/10;
            return _batch.Aligned(tank+f*d+r*(1.55f*MathF.Cos(a)),2.51f+1.49f*MathF.Sin(a));
        }
        for (int j=0;j<10;j++)
        {
            _batch.Quad(Shell(j,-5.22f),Shell(j,5.22f),Shell(j+1,5.22f),Shell(j+1,-5.22f),
                j is 0 or 4 ? 0xb4553cu : Alloy,shade:.83f+.15f*MathF.Sin(j*MathF.Tau/10));
            for (int end=-1;end<=1;end+=2)
            {
                float d=5.22f*end;
                var axis=_batch.Aligned(tank+f*d,2.51f);
                _batch.Quad(axis,Shell(j,d),Shell(j+1,d),axis,0x9ca5a6);
            }
        }
    }
}
