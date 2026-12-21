using Godot;
using System;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class CircuitWorld
{
    // Original low-poly silhouettes, batched with the city. Keep these sites
    // fixed between variants, but yield to changes made in the designer.
    private void DrawAntwerpLandmarks(bool fast)
    {
        _batch.Align(default);
        bool detail = !fast && !_economy;
        bool Site(V p,float dx,float dy)=>_clearance.Fits(p,V.UnitX,dx,dy) && ClearOfProps(p,V.UnitX,dx,dy);
        if (Site(new(220,238),132,84)) Cathedral(detail);
        if (Site(V.Zero,80,80)) HetSteen(detail);
        if (Site(new(473,455),92,76)) Boerentoren(detail);
        if (Site(new(162,177),20,20)) Brabo(detail);
        GuildHouses(detail);
    }

    // Narrow independent plots on the north side of the market. Both stepped
    // ends are visible, one from the racing line and one from the square.
    private void GuildHouses(bool detail)
    {
        ReadOnlySpan<uint> facades=[0xa05e44,0xe3d1a9,0x966145,0xdac6a0,0x80584b,0xcdab80,0xe0d5b9,0x9d6450];
        const uint trim=0xf5dfb9, gilt=0xe6b946;
        for(int i=0;i<facades.Length;i++)
        {
            V centre=new(192+i*12,143);
            if(!CitySite(centre,12,22)) continue;
            uint stone=facades[i];
            int levels=4+(i*5)%3;
            float height=levels*3.6f;
            Box(centre,V.UnitX,11.85f,18,-.6f,height,stone);
            Gable(centre,V.UnitY,18,11.7f,height,height+6,stone);
            for(int sign=-1;sign<=1;sign+=2)
            {
                var end=centre+new V(0,sign*9.2f);
                for(int tier=0;tier<5;tier++)
                {
                    float width=11.8f-2.28f*tier,y=height+tier*1.35f;
                    Box(end,V.UnitX,width,.55f,y,y+1.35f,stone);
                    Box(end,V.UnitX,width+.16f,.74f,y+1.17f,y+1.35f,trim);
                    if(tier<3) Lancet(end+new V(0,sign*.31f),V.UnitX,1.05f,y+.08f,y+1.12f);
                }
                Spire(end,height+6.75f,height+8.5f,.56f,0,gilt,4);
                for(int floor=0;floor<levels;floor++)
                {
                    float y=3.6f*floor;
                    Box(end,V.UnitX,11.82f,.68f,y+3.26f,y+3.6f,trim);
                    for(int bay=-1;bay<=1;bay++)
                    {
                        var pane=end+new V(bay*3.65f,0);
                        if(floor==0)
                            Lancet(pane,V.UnitX,2.55f,-.5f,3.3f,bay==0?0x563832u:0x303e48u);
                        else
                        {
                            V l=pane-V.UnitX*1.05f,r=pane+V.UnitX*1.05f;
                            _batch.Quad(At(l,y+.43f),At(l,y+2.9f),At(r,y+2.9f),At(r,y+.43f),
                                (i+floor+bay)%7==0?0xe7bd7du:0x273c48u);
                        }
                    }
                }
                if(!detail) continue;
                for(int column=-3;column<=3;column+=2)
                    Box(end+V.UnitX*(column*1.82f),V.UnitX,.38f,.62f,.1f,height,trim);
                Box(end,V.UnitX,11.9f,1,height-.3f,height+.1f,gilt);
                if((i+sign)%3!=0) continue;
                V flag=end+new V(0,sign*1.7f);
                Box(flag,V.UnitX,.11f,.11f,height-4,height+2,0x594f4b);
                Box((end+flag)*.5f,V.UnitX,.13f,1.9f,height-4,height-3.85f,gilt);
                if(i%2==0)
                {
                    var right=flag+V.UnitX*3;
                    _batch.Quad(At(flag,height),At(flag,height+1),At(right,height+1),At(right,height),0xfff9ed);
                    _batch.Quad(At(flag,height+1),At(flag,height+2),At(right,height+2),At(right,height+1),0xd32336);
                    continue;
                }
                for(int part=0;part<3;part++)
                {
                    V a=flag+V.UnitX*part,b=a+V.UnitX;
                    _batch.Quad(At(a,height),At(a,height+2),At(b,height+2),At(b,height),
                        part==0?0x15161au:part==1?0xffd132u:0xd32336u);
                }
            }
        }
    }

    // One profile handles octagonal bell towers, round turrets and copper roofs.
    private void Spire(V p,float y,float top,float r,float end,uint ink,int sides=8)
    {
        V Rim(int i)=>new(MathF.Cos(MathF.Tau*i/sides),MathF.Sin(MathF.Tau*i/sides));
        V a=V.UnitX;
        for(int i=1;i<=sides;i++)
        {
            V b=Rim(i);
            _batch.Quad(At(p+a*r,y),At(p+b*r,y),At(p+b*end,top),At(p+a*end,top),ink,
                shade:.80f-.10f*(a.X+a.Y+b.X+b.Y));
            if(end>0 && i%2==0)
                _batch.Quad(At(p,top),At(p+Rim(i-2)*end,top),At(p+a*end,top),At(p+b*end,top),ink);
            a=b;
        }
    }

    private void Gable(V p,V f,float length,float width,float y,float top,uint stone)
    {
        V x=f*(length/2), z=Right(f)*(width/2);
        for(int side=-1;side<=1;side+=2)
        {
            V q=p+z*side, wall=p+x*side;
            _batch.Quad(At(q-x,y),At(q+x,y),At(p+x,top),At(p-x,top),side>0?0x344154u:0x505b69u);
            _batch.Quad(At(wall-z,y),At(wall,top),At(wall+z,y),At(wall,y),stone);
        }
    }

    private void Lancet(V p,V across,float width,float bottom,float top,uint ink=0x202c3b)
    {
        V l=p-across*width*.5f,r=p+across*width*.5f;
        float arch=top-width*.66f;
        _batch.Quad(At(l,bottom),At(r,bottom),At(r,arch),At(l,arch),ink);
        _batch.Quad(At(l,arch),At(p,top),At(r,arch),At(p,arch),ink);
    }

    // The west rose and belfry clocks use the same inset rim. Variations in
    // the glass keep the facade legible from a moving street-level camera.
    private void Roundel(V p,V side,float y,float radius,bool clock)
    {
        Vector3 Point(float angle,float scale)=>At(p+side*(MathF.Cos(angle)*scale*radius),
            y+MathF.Sin(angle)*scale*radius);
        for(int i=0;i<24;i++)
        {
            float a=i*MathF.PI/12,b=a+MathF.PI/12;
            uint glass=clock?0x192331u:(i%3) switch {0=>0x345775u,1=>0x81514du,_=>0x416777u};
            _batch.Quad(Point(a,0),Point(a,.88f),Point(b,.88f),Point(b,0),glass);
            _batch.Quad(Point(a,.88f),Point(a,1),Point(b,1),Point(b,.88f),clock?0xf5c556u:0xf0d9b2u);
            if(i%2!=0) continue;
            float r=clock?.68f:.2f;
            var bias=At(Right(side)*-.05f,0);
            _batch.Quad(Point(a,r)+bias,Point(a,.9f)+bias,Point(a+.07f,.9f)+bias,Point(a+.07f,r)+bias,0xffdc77);
        }
    }

    private void Cathedral(bool detail)
    {
        const uint stone=0xe6dbbb, white=0xfff0cc, slate=0x455362;
        V centre=new(220,238), transept=new(238,238);
        Box(centre,V.UnitX,122,42,-1,15,stone);
        Box(centre,V.UnitX,121,18,14,30,stone);
        Box(transept,V.UnitY,74,19,-1,30,stone);
        Gable(centre,V.UnitX,123,20,30,42,stone);
        Gable(transept,V.UnitY,75,21,30,42,stone);
        // The crossing has a small slate lantern, separate from the west towers.
        Spire(transept,37,44,10,9,slate);
        Spire(transept,44,48,9,5,0x697f83);
        Spire(transept,48,55,4,4,stone);
        Spire(transept,55,61,5,0,slate);
        for(int s=-1;s<=1;s+=2)
        {
            var gable=transept+V.UnitY*(s*37.18f);
            Lancet(gable,V.UnitX,11,1,25);
            if(detail)
            {
                for(int i=-2;i<=2;i++)
                    Box(gable+new V(i*2,s*.06f),V.UnitX,.36f,.42f,1,24-Math.Abs(i)*2,stone);
                Roundel(gable+V.UnitY*(.4f*s),-V.UnitX*s,30,4.7f,false);
            }
            var flank=centre+V.UnitY*(s*20);
            Box(flank,V.UnitX,122,3,14,16,white);
            for(int i=0;i<10;i++)
            {
                if(i==6 || i==7) continue;
                var bay=flank+V.UnitX*(i*10-40);
                Lancet(bay+V.UnitY*(1.1f*s),V.UnitX,4,3,14);
                if(!detail) continue;
                Lancet(bay-V.UnitY*(10.88f*s),V.UnitX,5,18,29);
                var pier=bay+new V(4,s*1.6f);
                Box(pier,V.UnitX,1.8f,3.8f,-.5f,19,white);
                Spire(pier,19,24,1.3f,0,stone,4);
                var inner=pier-V.UnitY*(12*s);
                _batch.Quad(At(pier,16),At(pier,19),At(inner,28),At(inner,25),stone);
            }
            V west=centre+new V(-51,s*16);
            bool north=s<0;
            float height=north ? 68 : 54;
            Box(west,V.UnitX,19,19,-1,height,stone);
            for(int stage=1;stage<=3;stage++)
                Box(west,V.UnitX,21,21,stage*17-1,stage*17,white);
            // The south tower was left unfinished. The northern belfry
            // breaks into open octagonal tiers below its 123 m finial.
            for(int face=0;face<4;face++)
            {
                V n=face switch {0=>V.UnitX,1=>V.UnitY,2=>-V.UnitX,_=>-V.UnitY};
                var wall=west+n*9.6f;
                var pier=west+(n+Right(n))*8.8f;
                Box(pier,n,4,4,-.5f,height+2,white);
                Spire(pier,height+2,height+10,2.4f,0,stone,4);
                for(int i=detail ? 0 : 2;i<3;i++)
                    for(int j=-1;j<=1;j+=2)
                    {
                        V window=wall+Right(n)*(3*j)+n*(i==0 && face==2?.5f:0);
                        Lancet(window,Right(n),4,i*17+2,i*17+15);
                        if(!detail) continue;
                        Box(window+n*.08f,Right(n),.32f,.22f,i*17+2,i*17+14,white);
                        Box(window+n*.08f,Right(n),4.4f,.24f,i*17+10,i*17+10.4f,stone);
                    }
                if(!north) continue;
                V side=Right(n);
                Roundel(wall,side,60,5,true);
                Box(wall+n*.12f,side,.4f,.12f,60,63.4f,0xffdc77);
                Box(wall+n*.12f+side*1.1f,side,2.2f,.12f,59.8f,60.2f,0xffdc77);
            }
            if(!north) continue;
            for(int i=0;i<3;i++)
            {
                float y=68+16*i,r=9-2.25f*i;
                Spire(west,y,y+2,r+2,r+2,white);
                Spire(west,y+2,y+16,r*.64f,r*.38f,slate);
                if(detail) Spire(west,y+8,y+9,r+.5f,r+.65f,white);
                for(int j=0;j<8;j++)
                {
                    var q=west+new V(MathF.Cos(j*MathF.PI/4),MathF.Sin(j*MathF.PI/4))*r;
                    Spire(q,y+2,y+16,r*.18f,r*.13f,stone,4);
                    Spire(q,y+15,y+20,r*.18f,0,white,4);
                    if(!detail) continue;
                    V neighbour=west+new V(MathF.Cos((j+1)*MathF.PI/4),MathF.Sin((j+1)*MathF.PI/4))*r;
                    V peak=(q+neighbour)*.5f;
                    _batch.Quad(At(q,y+9),At(q,y+11),At(peak,y+16),At(peak,y+14),stone);
                    _batch.Quad(At(neighbour,y+9),At(neighbour,y+11),At(peak,y+16),At(peak,y+14),white);
                }
            }
            Spire(west,115,117,6,5,stone);
            Spire(west,117,123,5,0,white);
        }
        Lancet(new(158.8f,238),V.UnitY,12,-.6f,21,0x927c66);
        Lancet(new(158.6f,238),V.UnitY,10,-.6f,19,0xeed4a9);
        Lancet(new(158.4f,238),V.UnitY,8,-.6f,17);
        Box(new(158,238),V.UnitY,.6f,.92f,-.5f,11,stone);
        Roundel(new(158.1f,238),-V.UnitY,26,5,false);
    }

    private void HetSteen(bool detail)
    {
        const uint baseStone=0x736962, stone=0xc9bca1, cap=0xe0d5b9;
        var keep=new V(-4,-7);
        Box(keep,V.UnitX,56,39,-1,7,baseStone);
        Box(keep,V.UnitX,54,38,7,15,stone);
        Gable(keep,V.UnitX,55,39,15,26,stone);
        Box(new(0,14),V.UnitX,23,9,-1,16,stone);
        Lancet(new(0,18.65f),V.UnitX,10,.95f,12,cap);
        Lancet(new(0,18.82f),V.UnitX,8,.95f,11,0x291e1a);
        Box(new(0,19),V.UnitX,12,.5f,14,14.7f,baseStone);
        Box(new(0,28),V.UnitX,11,19,-.7f,1,baseStone);
        for(int i=-4;i<=4;i++) Box(new(i*2.2f,18),V.UnitX,1.3f,1.4f,16,17.4f,cap);
        for(int s=-1;s<=1;s+=2)
        {
            Box(new(s*5,28),V.UnitX,.65f,19,1,2.3f,cap);
            var gate=new V(s*10,17);
            Spire(gate,-1,6,5.6f,5.3f,baseStone,12);
            Spire(gate,6,16,5.3f,5.3f,stone,12);
            Spire(gate,16,17,5.3f,5.7f,cap,12);
            for(int i=0;i<12;i++)
            {
                V n=new(MathF.Cos(i*MathF.PI/6),MathF.Sin(i*MathF.PI/6));
                Box(gate+n*5,Right(n),1.6f,1.1f,17,18.4f,cap);
                if(detail && i%2==1)
                {
                    Lancet(gate+n*5.36f,Right(n),.5f,8,11);
                    Lancet(gate+n*5.36f,Right(n),.7f,13,15);
                }
            }
            var turret=new V(s*25,-20);
            Spire(turret,-1,9,7.8f,7.3f,baseStone,12);
            Spire(turret,9,22,7.3f,7.3f,stone,12);
            Spire(turret,22,23,7.3f,8,cap,12);
            Spire(turret,23,38,8.5f,0,0x344353,12);
            if(detail) for(int i=0;i<12;i++)
            {
                var axis=new V(MathF.Cos(i*MathF.PI/6),MathF.Sin(i*MathF.PI/6));
                Lancet(turret+axis*7.35f,Right(axis),1.25f,16,20);
            }
            for(int i=0;i<5;i++)
                Lancet(new(23.2f,7-4*i),V.UnitY,1.4f,9,13);
        }
        Box(new(0,12),V.UnitX,.22f,.22f,16,31,0xb3985e);
        Box(new(2.8f,12),V.UnitX,5.6f,.2f,29,31,0xc81833);
        Box(new(2.8f,12),V.UnitX,5.6f,.2f,27,29,0xfff4da);
    }

    private void Boerentoren(bool detail)
    {
        const uint stone=0xe5dfcf, trim=0xeee9da, frame=0x3c5361;
        V p=new(473,455);
        void Stack(V centre,float size,float bottom,float top,int panes)
        {
            Box(centre,V.UnitX,size,size,bottom,top,stone);
            Box(centre,V.UnitX,size+1,size+1,top-1,top,trim);
            for(int face=0;face<4;face++)
            {
                V n=face switch {0=>V.UnitX,1=>V.UnitY,2=>-V.UnitX,_=>-V.UnitY};
                var wall=centre+n*(size/2+.1f);
                float step=(size-4)/panes;
                for(int i=0;i<panes;i++)
                {
                    V q=wall+Right(n)*((i-(panes-1)*.5f)*step);
                    Box(q,Right(n),step*.63f,.15f,bottom+1,top-1.6f,frame);
                }
                if(detail) for(float y=bottom+4;y<top-2;y+=3.5f)
                    _batch.Quad(At(wall+n*.2f-Right(n)*(size*.45f),y),At(wall+n*.2f+Right(n)*(size*.45f),y),
                        At(wall+n*.2f+Right(n)*(size*.45f),y+.54f),At(wall+n*.2f-Right(n)*(size*.45f),y+.54f),0xc7c5bc);
            }
        }
        Box(p,V.UnitX,80,45,-1,8,frame);
        Stack(p+V.UnitX*25,29,8,29,6);
        Stack(p-V.UnitX*25,29,8,29,6);
        Stack(p,33,8,43,9);
        Stack(p,26,43,78,7);
        Stack(p,21,78,87,5);
        Stack(p,17,87,95,5);
        Box(p,V.UnitX,18,18,95,97,0x586e73);
        Box(p,V.UnitX,.5f,.5f,97,104,frame);
    }

    private void Brabo(bool detail)
    {
        const uint bronze=0x488b79;
        V p=new(162,177);
        Spire(p,-.6f,-.25f,8,8,0x8e877d,16);
        Spire(p,-.25f,-.1f,6,6,0x54818a,16);
        Spire(p,-.1f,4.5f,4,2,0x706f62);
        Spire(p,4.5f,6.6f,2,1.1f,bronze);
        for(int i=0;i<8;i++)
        {
            V n=new(MathF.Cos(i*MathF.PI/4),MathF.Sin(i*MathF.PI/4));
            var rock=p+n*3;
            Spire(rock,0,1.3f+i%3,1.9f,.52f,0x777a6e,6);
            if(!detail || i%2!=0) continue;
            for(int j=0;j<7;j++)
            {
                Vector3 Stream(int nStep,float dx)
                {
                    float t=nStep/7f;
                    return At(p+n*(1.48f+4.1f*t)+Right(n)*dx,4.75f+3*t-7.8f*t*t);
                }
                _batch.Quad(Stream(j,-.045f),Stream(j+1,-.045f),Stream(j+1,.045f),Stream(j,.045f),0xb9ece8);
            }
        }
        // Weight on the front foot and throwing arm raised. Tapered limbs
        // retain their silhouette as the camera passes the market.
        void Limb(V a,float y,V b,float top,float radius)
        {
            Vector3 from=At(p+a,y),to=At(p+b,top);
            var f=(to-from).Normalized();
            var r=f.Cross(Vector3.Up).Normalized()*radius;
            var u=r.Cross(f);
            Vector3 Edge(int i)=>r*MathF.Cos(i*MathF.PI/3)+u*MathF.Sin(i*MathF.PI/3);
            for(int i=0;i<6;i++) _batch.Quad(from+Edge(i),from+Edge(i+1),
                to+Edge(i+1)*.8f,to+Edge(i)*.8f,bronze,shade:.8f+.17f*MathF.Sin(i));
        }
        Limb(V.Zero,8,new(.22f,-.34f),7.3f,.23f);
        Limb(new(.22f,-.34f),7.3f,new(0,-.55f),6.5f,.19f);
        Limb(V.Zero,8,new(.22f,.58f),7.2f,.2f);
        Limb(new(.22f,.58f),7.2f,new(.6f,1.32f),7.6f,.15f);
        Spire(p,7.83f,8.35f,.48f,.33f,0x33675c);
        Spire(p,8.35f,9.25f,.31f,.52f,bronze);
        Spire(p,9.2f,9.8f,.28f,.26f,bronze);
        Spire(p,9.68f,9.94f,.32f,.15f,0x33675c);
        Limb(V.Zero,9.1f,new(.61f,-.88f),9.38f,.16f);
        Limb(V.Zero,9.1f,new(-.63f,.48f),9.22f,.17f);
        Limb(new(-.63f,.48f),9.22f,new(-.43f,.98f),10.18f,.15f);
        Spire(p+new V(-.43f,.98f),10.1f,10.5f,.22f,.13f,bronze);
    }
}
