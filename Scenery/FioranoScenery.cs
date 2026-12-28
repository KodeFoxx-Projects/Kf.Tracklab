using Godot;
using System;
using V=System.Numerics.Vector2;

namespace TrackLab;

public partial class CircuitWorld
{
    static readonly V FioranoPad=new(283,-206);

    void BuildFiorano()
    {
        // The pad and the house are independent sites. An edited road or
        // user-placed object can displace one without removing the other.
        bool Fits(V p,float width,float depth) =>
            _clearance.Fits(p,V.UnitX,width,depth) && ClearOfProps(p,V.UnitX,width,depth);
        V yard=new(10,133);
        if(Fits(yard,74,62))
        {
            _landmarkCentre=yard;
            _landmarkRadius=59;
            float ground=HeightAt(yard);
            for(int i=0;i<8;i++) ground=Math.Max(ground,HeightAt(yard+Axis(i,8)*28));
            _batch.Align(new Sample {Height=ground-.24f});
            FioranoHouse(yard);
        }
        bool clear=true;
        for(int i=-5;i<=5 && clear;i++)
        {
            float z=Math.Max(0,Math.Abs(i)*10-5);
            clear=Fits(FioranoPad+V.UnitY*(i*10),2*MathF.Sqrt(50*50-z*z),10);
        }
        if(clear) SteeringPad();
        _batch.Align(default);
    }

    // Scale the six test lanes together to clear the Lenta exit barrier.
    void SteeringPad()
    {
        int n=_economy?48:96;
        float deck=HeightAt(FioranoPad);
        for(int i=0;i<16;i++)
            deck=Math.Max(deck,HeightAt(FioranoPad+Axis(i,16)*50));
        _batch.Align(new Sample { Height=deck-.29f });
        for(int i=0;i<n;i++)
        {
            V a=Axis(i,n),b=Axis(i+1,n);
            Vector3 AtPad(V direction,float radius,float y)=>_batch.Aligned(FioranoPad+direction*(radius*50/55),y);
            void Ring(float lo,float hi,float from,float to,uint colour)=>
                _batch.Quad(AtPad(a,lo,from),AtPad(b,lo,from),AtPad(b,hi,to),AtPad(a,hi,to),colour);
            Ring(25,55,0,0,0x53575a);
            Ring(25,25,-2,0,0x656562);
            Ring(55,55,0,-2,0x656562);
            for(int j=0;j<=5;j++) Ring(25+5*j,25.15f+5*j,.025f,.025f,0xf2eee6);
            Ring(54,54.2f,.025f,.025f,0xf2eee6);
            Ring(54.2f,55,.025f,.025f,(i*48/n)%2==0?0xcf2931u:0xf2eee6u);
        }
    }

    // White farmhouse with a tiled hip roof and red shutters. The glass
    // telemetry room faces the same courtyard, across from the active pits.
    void FioranoHouse(V yard)
    {
        const uint red=0xb51d24,cream=0xfff3d9,stone=0xbfb5a5,slate=0x304252;
        V x=V.UnitX,z=V.UnitY,p=yard-x*7+z*9;
        SetFlyoverSite("Casa di Fiorano",p,14);
        Box(yard,x,58,46,-7,0,0xb6afa4);
        // Taper the terrace down to the sloping ground near the bridge.
        for(int i=0;i<4;i++)
        {
            V side=Axis(i,4),along=Axis(i+1,4);
            float width=i%2==0?23:29;
            Vector3 Bank(float end,float apron)
            {
                V point=yard+side*(52-width+apron)+along*(end*(width+apron));
                return apron==0?_batch.Aligned(point,-.3f):At(point,HeightAt(point)-.65f);
            }
            _batch.Quad(Bank(-1,0),Bank(1,0),Bank(1,8),Bank(-1,8),0x6a8b48);
        }
        Box(p,x,31,13,0,9.3f,cream);
        Box(p,x,31.4f,13.4f,0,.62f,stone);
        Box(p,x,31.5f,13.5f,9.1f,9.46f,stone);
        for(int sign=-1;sign<=1;sign+=2)
        {
            Vector3 Roof(float dx,float dz,float h)=>_batch.Aligned(p+(x*dx+z*dz)*sign,h);
            _batch.Quad(Roof(-16.4f,7.3f,9.4f),Roof(16.4f,7.3f,9.4f),
                Roof(10,0,12.7f),Roof(-10,0,12.7f),sign<0?0xb65a35u:0x9d462au);
            _batch.Quad(Roof(16.4f,7.3f,9.4f),Roof(16.4f,-7.3f,9.4f),
                Roof(10,0,12.7f),Roof(10,0,12.7f),0x893e2d);
            V chimney=p+x*(sign*9);
            Box(chimney,x,1.3f,1.2f,11.8f,14.1f,cream);
            Box(chimney,x,1.6f,1.5f,14,14.35f,0x994832);
            V face=p+z*(sign*6.54f);
            Box(face,x,4.2f,.36f,0,4.1f,stone);
            Box(face+z*(sign*.18f),x,3.8f,.14f,0,3.88f,red);
            Box(face+z*(sign*.26f),x,.08f,.1f,0,3.88f,0x672721);
            for(int floor=0;floor<2;floor++)
            for(int i=-3;i<=3;i++)
            {
                if(floor==0 && i==0) continue;
                V window=face+x*(4.4f*i);
                float sill=1.2f+floor*4.4f;
                Box(window,x,1.68f,.18f,sill,sill+2.42f,slate);
                Box(window,x,3.3f,.4f,sill-.18f,sill,stone);
                for(int s=-1;s<=1;s+=2)
                    Box(window+x*(s*1.25f),x,.76f,.24f,sill,sill+2.4f,red);
                if(!_economy) Box(window,x,.08f,.23f,sill,sill+2.4f,cream);
            }
        }
        V lab=yard+x*21;
        Box(lab,z,35,12,0,4.6f,cream);
        Box(lab,z,35,12.25f,4.6f,8.4f,slate);
        Box(lab,z,36,13,8.4f,9.1f,red);
        for(int i=-3;i<=3;i++)
        {
            V bay=lab+z*(i*4.9f)-x*6;
            Box(bay,z,4.1f,.22f,0,3.58f,0x72818b);
            Box(bay,z,3.8f,.24f,2.4f,3.2f,slate);
            Box(bay,z,.18f,.42f,4.6f,8.4f,Alloy);
        }
        Box(lab-x*6.4f,z,17,.4f,6,8.9f,red);
        Stencil(lab-x*6.63f,x,6.42f,2,"FIORANO",cream);
        V mast=lab+z*13;
        Box(mast,x,.27f,.27f,9,21,Alloy);
        for(int i=-1;i<=1;i++) Box(mast+x*(i*.7f),x,.37f,.42f,16,19,cream);
        V pole=yard+new V(-24,-17);
        Box(pole,x,.21f,.21f,0,15,Alloy);
        VenueFlag(pole,14.9f,5,CircuitFlag.Italy);
        for(int i=-2;i<=2;i++)
        {
            V tree=yard+new V(-5+9*i,-18);
            if(i==0) continue;
            Band(tree,0,.65f,1.8f,1.8f,stone);
            Band(tree,.65f,.7f,1.8f,0,stone);
            Band(tree,.65f,3.4f,1,1.55f,0x345339);
            Band(tree,3.4f,8,1.55f,0,0x3c6744);
        }
    }
}
