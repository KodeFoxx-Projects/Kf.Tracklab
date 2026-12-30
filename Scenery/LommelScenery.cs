using Godot;
using System;
using V=System.Numerics.Vector2;

namespace TrackLab;

public partial class CircuitWorld
{
    void BuildLommel(Circuit c,Layout layout,bool low)
    {
        if(c.VenueId!=Lommel.Id || layout.Road.Length<3) return;
        // All four lanes share the banked road surface on Track 5.
        if(c.Name==Lommel.HighSpeed)
            for(int i=0;i+2<layout.Road.Length;i+=6)
            for(int lane=-1;lane<=1;lane++)
            {
                float d=lane*c.Width*.25f;
                Strip(layout.Road[i],layout.Road[i+2],d-.075f,d-.075f,d+.075f,d+.075f,.05f,Edge);
            }

        // Both layouts overlook the appraisal centre and the 330 m vehicle
        // dynamics area. Leave room for an edited road, pits and scenery.
        V centre=new(-680,143),pad=Lommel.PadCenter;
        bool driveable=Lommel.IsTestGround(c);
        bool hall=driveable || _clearance.Fits(centre,V.UnitY,80,54) && ClearOfProps(centre,V.UnitY,80,54);
        bool circle=true;
        for(int i=-8;!driveable && i<=8 && circle;i++)
        {
            float dy=Math.Max(0,20*Math.Abs(i)-10);
            float width=MathF.Sqrt(170*170-dy*dy)*2;
            V row=pad+V.UnitY*(20*i);
            circle=_clearance.Fits(row,V.UnitX,width,20) && ClearOfProps(row,V.UnitX,width,20);
        }
        if(!hall && !circle) return;
        _landmarkCentre=circle?pad-V.UnitX*25:centre;
        _landmarkRadius=circle?230:58;
        if(circle) LommelSkidPad(pad,low,driveable);
        if(hall) LommelAppraisalCentre(centre,low);
        _batch.Align(default);
    }

    void LommelSkidPad(V p,bool low,bool driveable)
    {
        int n=driveable?256:low?64:128;
        float radius=Lommel.PadRadius;
        // On the timed layouts this distant landmark sits on the hillside.
        // In free driving the tyres and the entire deck share the zero datum.
        float deck=0;
        if(!driveable)
        {
            deck=HeightAt(p);
            for(int i=0;i<32;i++) deck=Math.Max(deck,HeightAt(p+Axis(i,32)*radius));
            deck-=.25f;
        }
        _batch.Align(new Sample {Height=deck});
        for(int i=0;i<n;i++)
        {
            V a=Axis(i,n),b=Axis(i+1,n);
            Vector3 Mark(V v,float r,float y)=>_batch.Aligned(p+v*r,y);
            void Ring(float inner,float outer,float y,uint tint,float texture=0)=>
                _batch.Quad(Mark(a,inner,y),Mark(b,inner,y),Mark(b,outer,y),Mark(a,outer,y),tint,texture);
            Ring(0,radius,0,driveable?0x353b3fu:0x535960u,driveable?1:0);
            if(driveable)
            {
                // The reset line is flush with a grass shoulder sloping to
                // the surrounding lawn, half a metre below the driving plane.
                Ring(radius-1,radius,.04f,0xfcc835);
                _batch.Quad(Mark(a,radius,0),Mark(b,radius,0),
                    Mark(b,radius+4,-.51f),Mark(a,radius+4,-.51f),0x658e61,2);
            }
            else _batch.Quad(Mark(a,radius,0),Mark(b,radius,0),Mark(b,radius,-5),Mark(a,radius,-5),0x737572);
            for(int r=20;r<=160;r+=20) Ring(r,r+.24f,.04f,Edge);
            if(i%2==0) Ring(90,90.34f,.04f,0xfcc835);
        }
        for(int i=-7;i<=7;i++)
        {
            float x=i*18;
            _batch.Flat(p+V.UnitX*x,V.UnitX,10,.3f,.05f,Edge);
            if(low || driveable) continue;
            V cone=p+new V(x,i%2==0?4:-4);
            Box(cone,V.UnitX,.65f,.65f,0,.1f,0x222832);
            Band(cone,.1f,.88f,.28f,.05f,0xf1631d,8);
            Band(cone,.45f,.6f,.19f,.15f,Edge,8);
        }
    }

    // A glazed observation floor overlooks the test apron and inspection bays.
    void LommelAppraisalCentre(V p,bool low)
    {
        const uint blue=0x143e77,white=0xf2f5ee,glass=0x31576a;
        V x=V.UnitX,z=V.UnitY;
        float baseHeight=HeightAt(p);
        for(int i=0;i<8;i++) baseHeight=Math.Max(baseHeight,HeightAt(p+Axis(i,8)*31));
        _batch.Align(new Sample {Height=baseHeight});
        SetFlyoverSite("Richard Parry-Jones Appraisal Center",p,16);
        Box(p,z,76,48,-6,0,0x818582);
        Box(p,z,60,21,0,6,white);
        Box(p,z,61,23,6,6.6f,blue);
        Box(p,z,59,21,6.6f,10.6f,glass);
        Box(p,z,61,23,10.6f,11.4f,white);
        Box(p,z,60,22,11.4f,11.7f,0xadb8ba);
        V facade=p+x*10.55f;
        for(int i=-4;i<=4;i++)
        {
            V bay=facade+z*(i*6.4f);
            Box(bay,z,5.4f,.16f,0,4.7f,i==0?glass:0x96a2a8);
            Box(bay+x*.12f,z,5.2f,.15f,2.1f,2.8f,glass);
            Box(bay,z,.18f,.45f,6.6f,10.6f,white);
            if(low) continue;
            for(int j=-1;j<=1;j++) Box(bay+x*.2f+z*(j*1.35f),z,.09f,.13f,2.1f,2.8f,Alloy);
            _batch.Flat(bay+x*7+z*2.9f,x,12,.15f,.03f,Edge);
        }
        Box(facade+x*2,z,19,5,4.8f,5.4f,blue);
        Box(facade+x*.7f,z,30,.6f,8.2f,11.7f,blue);
        Stencil(facade+x*1.04f,-x,8.9f,2.1f,"FORD LOMMEL",white);
        for(int sign=-1;sign<=1;sign+=2)
        {
            V tower=p+z*(sign*29);
            Box(tower,z,6,22,0,13,blue);
            Box(tower,z,6.6f,22.6f,12.8f,13.3f,white);
            Stencil(tower+x*11.05f,-x,1.3f,3.8f,sign<0?"7":"5",white);
            V pole=p+x*17+z*(sign*33);
            Box(pole,x,.22f,.22f,0,16,Alloy);
            VenueFlag(pole,15.9f,4.8f,CircuitFlag.Belgium);
            if(!low)
                for(int i=-1;i<=1;i++)
                    Box(p-x*3+z*(sign*17+i*4),z,3.1f,5,11.7f,12.8f,0xc0c9cc);
        }
    }
}
