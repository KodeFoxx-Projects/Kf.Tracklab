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
        if (Site(new(220,238),132,84))
        {
            Cathedral(detail);
            ShowAntwerpClock();
            if(FlyoverSite==null) SetFlyoverSite("Onze-Lieve-Vrouwekathedraal",new(220,238),123);
        }
        else HideAntwerpClock();
        if (Site(V.Zero,80,80)) HetSteen(detail);
        if (Site(new(473,455),92,76)) Boerentoren(detail);
        if (Site(new(162,177),20,20)) Brabo(detail);
        if (CitySite(new(62,191),33,78)) CityHall(detail);
        GuildHouses(detail);
    }

    // Keep each side as one face. Horizontal UV distance is in metres, so
    // courses meet at the corners and never stretch with the building width.
    private void Masonry(V p,float dx,float dz,float floor,float top,uint stone,int material=-8)
    {
        V x=V.UnitX*(dx*.5f),z=V.UnitY*(dz*.5f);
        void Face(V a,V b,float length,float shade)=>
            _batch.Quad(At(a,floor),At(a,top),At(b,top),At(b,floor),stone,material,shade,0,length);
        Face(p-x-z,p+x-z,dx,.88f);
        Face(p+x-z,p+x+z,dz,.68f);
        Face(p+x+z,p-x+z,dx,.77f);
        Face(p-x+z,p-x-z,dz,.96f);
        _batch.Flat(p,V.UnitX,dx,dz,top,stone);
    }

    private void Panel(V p,V side,float width,float y,float top,uint colour)
    {
        V r=side*width*.5f;
        _batch.Quad(At(p-r,y),At(p-r,top),At(p+r,top),At(p+r,y),colour);
    }

    private void Mullions(V p,V side,float width,float y,float height,uint stone)
    {
        Panel(p,side,.11f,y,y+height,stone);
        Panel(p,side,width,y+height*.62f,y+height*.62f+.12f,stone);
    }

    // Eight bays on either side of the three-bay projecting front, pink
    // rusticated arcade, sandstone orders and an open gallery under slate.
    private void CityHall(bool detail)
    {
        V p=new(62,191);
        const uint pink=0xcc907b,cream=0xe6d4ad,grey=0x6a6b69,gold=0xf2bc42;
        Masonry(p,25,76,-.55f,5.1f,pink);
        Masonry(p,25,76,5.1f,16,cream);
        Masonry(p,24,76,16,19,0x444444);
        Gable(p,V.UnitY,77,26,19,27,cream);
        var porch=p+V.UnitX*12.7f;
        Masonry(porch,2.4f,13,-.55f,23,cream);
        Masonry(porch,2.2f,9,23,28,pink);
        Masonry(porch,2,5,28,32,cream);
        Gable(porch,V.UnitX,2.4f,6,32,35,cream);
        Spire(porch,35,37,.62f,.34f,gold);
        ReadOnlySpan<CircuitFlag> flags=[CircuitFlag.Belgium,CircuitFlag.Netherlands,CircuitFlag.France,
            CircuitFlag.Germany,CircuitFlag.Ukraine,CircuitFlag.Italy,CircuitFlag.Austria,CircuitFlag.Hungary];
        for(int s=-1;s<=1;s+=2)
        {
            V n=V.UnitX*s,side=V.UnitY;
            V front=p+n*12.58f;
            V flank=p+side*(38.1f*s);
            for(int i=-2;i<=2;i++)
            {
                var axis=flank+V.UnitX*(4.4f*i);
                for(int level=0;level<4;level++)
                {
                    float y=level*5+.9f;
                    Panel(axis,V.UnitX,2.52f,y,y+2.9f,0x35444f);
                    if(detail) Mullions(axis+side*(.04f*s),V.UnitX,2.52f,y,2.9f,cream);
                }
            }
            foreach(float y in (ReadOnlySpan<float>)[5,10,15.5f,18.75f])
            {
                Box(front,side,76,.75f,y-.14f,y+.2f,grey);
                Box(front+n*.1f,side,76,.6f,y+.2f,y+.39f,cream);
                Box(flank,V.UnitX,25,.75f,y-.14f,y+.2f,grey);
            }
            for(int i=-9;i<=9;i++)
            {
                bool centre=s>0 && Math.Abs(i)<2;
                V bay=front+side*(4*i)+n*(centre?1.44f:0);
                Panel(bay,side,2.95f,-.5f,2.6f,0x403333);
                for(int j=0;j<6;j++)
                {
                    Vector3 Arch(int k)=>At(bay+side*(1.475f*MathF.Cos(k*MathF.PI/6)),2.6f+1.475f*MathF.Sin(k*MathF.PI/6));
                    _batch.Quad(At(bay,2.6f),Arch(j),Arch(j+1),At(bay,2.6f),0x403333);
                }
                Panel(bay,side,2.97f,16.3f,18.7f,0x373c40);
                for(int level=0;level<2;level++)
                {
                    float y=6+level*5;
                    Panel(bay,side,2.45f,y,y+3.33f,0x34414b);
                    if(detail) Mullions(bay+n*.07f,side,2.45f,y,3.33f,cream);
                }
                if(s>0 && (detail || Math.Abs(i)<=2))
                {
                    V pole=bay+n*2.85f;
                    Box(bay+n*1.4f,side,.12f,2.96f,12,12.14f,0x584742);
                    Box(pole,side,.1f,.1f,12,15.8f,gold);
                    // Facing the entrance from Grote Markt, +Z is on the left.
                    FlagArt art=i switch {
                        2=>new(CircuitFlag.None,Local:Emblem.AntwerpProvince),
                        1=>new(CircuitFlag.None,Local:Emblem.Flanders),
                        0=>new(CircuitFlag.Belgium),
                        -1=>new(CircuitFlag.None,Local:Emblem.Europe),
                        -2=>new(CircuitFlag.None,Local:Emblem.AntwerpCity),
                        _=>new(flags[(i+9)%flags.Length])
                    };
                    AddFlag(pole,15.7f,2.15f,art);
                }
                if(!detail) continue;
                Box(bay+side*1.72f,side,.4f,.42f,5.2f,18.84f,cream);
                if(!centre)
                {
                    var dormer=bay-n*3;
                    Box(dormer,V.UnitX,2,1.9f,20.2f,22.7f,grey);
                    Gable(dormer,V.UnitX,2.2f,2.1f,22.7f,24,cream);
                    Panel(dormer+n*1.03f,side,1.12f,20.6f,22.55f,0x24303b);
                }
                else
                {
                    Panel(bay,side,2.6f,19.5f,22.15f,0x8c3330);
                    var relief=bay+n*.08f;
                    Panel(relief,side,1.65f,20.45f,21.9f,gold);
                    _batch.Quad(At(relief-side*.825f,20.45f),At(relief,19.9f),
                        At(relief+side*.825f,20.45f),At(relief,20.45f),gold);
                    Panel(relief+n*.04f,side,.3f,20.34f,21.7f,0x94422c);
                    Panel(relief+n*.04f,side,1.25f,21,21.25f,0x94422c);
                }
            }
        }
        // The small triangular crown and the statue in the central niche.
        Lancet(porch+V.UnitX*1.15f,V.UnitY,3.2f,23.2f,27.8f);
        Spire(porch+V.UnitX*1.6f,23.2f,26,.76f,.42f,cream);
        Spire(porch+V.UnitX*1.6f,26,26.9f,.38f,.30f,gold);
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
            Masonry(centre,11.85f,18,-.6f,height,stone,i%3==1?-8:-7);
            Gable(centre,V.UnitY,18,11.7f,height,height+6,stone);
            for(int sign=-1;sign<=1;sign+=2)
            {
                var end=centre+new V(0,sign*9.2f);
                for(int tier=0;tier<5;tier++)
                {
                    float width=11.8f-2.28f*tier,y=height+tier*1.35f;
                    Masonry(end,width,.55f,y,y+1.35f,stone,i%3==1?-8:-7);
                    Box(end,V.UnitX,width+.16f,.74f,y+1.17f,y+1.35f,trim);
                    if(tier<3) Lancet(end+new V(0,sign*.31f),V.UnitX,1.05f,y+.08f,y+1.12f);
                    if(detail && i%3==1 && tier<4)
                        for(int edge=-1;edge<=1;edge+=2)
                            Spire(end+V.UnitX*(edge*(width/2-.45f)),y+1.35f,y+2.6f,.37f,0,gilt,4);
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
                        {
                            Lancet(pane,V.UnitX,2.55f,-.5f,3.3f,bay==0?0x563832u:0x303e48u);
                            if(detail && bay==0)
                            {
                                Box(pane,V.UnitX,2.95f,1.26f,2.75f,3.15f,i%2==0?0x844635u:0x355345u);
                                Box(pane,V.UnitX,2.98f,1.28f,2.69f,2.78f,gilt);
                            }
                        }
                        else
                        {
                            V l=pane-V.UnitX*1.05f,r=pane+V.UnitX*1.05f;
                            _batch.Quad(At(l,y+.43f),At(l,y+2.9f),At(r,y+2.9f),At(r,y+.43f),
                                (i+floor+bay)%7==0?0xe7bd7du:0x273c48u);
                            if(detail) Mullions(pane+V.UnitY*(sign*.05f),V.UnitX,2.1f,y+.43f,2.47f,trim);
                        }
                    }
                }
                if(!detail) continue;
                for(int column=-3;column<=3;column+=2)
                    Box(end+V.UnitX*(column*1.82f),V.UnitX,.38f,.62f,.1f,height,trim);
                Box(end,V.UnitX,11.9f,1,height-.3f,height+.1f,gilt);
                if((i+sign)%3!=0) continue;
                V flag=end+new V(0,sign*2.85f);
                Box(flag,V.UnitX,.11f,.11f,height-4,height+2,0x594f4b);
                Box((end+flag)*.5f,V.UnitX,.13f,3.05f,height-4,height-3.85f,gilt);
                AddFlag(flag,height+1.94f,2.25f,RegionalFlag((i+sign)/3,Emblem.AntwerpCity));
            }
        }
    }

    // One profile handles octagonal bell towers, round turrets and copper roofs.
    private void Spire(V p,float y,float top,float r,float end,uint ink,int sides=8,int material=0)
    {
        V Rim(int i)=>new(MathF.Cos(MathF.Tau*i/sides),MathF.Sin(MathF.Tau*i/sides));
        V a=V.UnitX;
        for(int i=1;i<=sides;i++)
        {
            V b=Rim(i);
            _batch.Quad(At(p+a*r,y),At(p+a*end,top),At(p+b*end,top),At(p+b*r,y),ink,
                material,.80f-.10f*(a.X+a.Y+b.X+b.Y),0,V.Distance(a,b)*r);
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

    // Alternate coloured glass and leaded spokes around the west rose.
    private void Roundel(V p,V side,float y,float radius)
    {
        Vector3 Point(float angle,float scale)=>At(p+side*(MathF.Cos(angle)*scale*radius),
            y+MathF.Sin(angle)*scale*radius);
        for(int i=0;i<24;i++)
        {
            float a=i*MathF.PI/12,b=a+MathF.PI/12;
            uint glass=(i%3) switch {0=>0x345775u,1=>0x81514du,_=>0x416777u};
            _batch.Quad(Point(a,0),Point(a,.88f),Point(b,.88f),Point(b,0),glass);
            _batch.Quad(Point(a,.88f),Point(a,1),Point(b,1),Point(b,.88f),0xf0d9b2);
            if(i%2!=0) continue;
            var bias=At(Right(side)*-.05f,0);
            _batch.Quad(Point(a,.2f)+bias,Point(a,.9f)+bias,Point(a+.07f,.9f)+bias,Point(a+.07f,.2f)+bias,0xffdc77);
        }
    }

    private void Cathedral(bool detail)
    {
        const uint stone=0xe6dbbb, white=0xfff0cc, slate=0x455362;
        V centre=new(220,238), transept=new(238,238);
        Masonry(centre,122,42,-1,15,stone);
        Masonry(centre,121,18,14,30,stone);
        Masonry(transept,19,74,-1,30,stone);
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
                Roundel(gable+V.UnitY*(.4f*s),-V.UnitX*s,30,4.7f);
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
            bool north=s<0;
            V west=north?Belfry:centre+new V(-51,s*16);
            float height=north ? 68 : 54;
            Masonry(west,19,19,-1,height,stone);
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
                ClockFace(n,detail);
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
        Roundel(new(158.1f,238),-V.UnitY,26,5);
    }

    private void HetSteen(bool detail)
    {
        const uint baseStone=0x736962, stone=0xc9bca1, cap=0xe0d5b9;
        var keep=new V(-4,-7);
        Masonry(keep,56,39,-1,7,baseStone);
        Masonry(keep,54,38,7,15,stone);
        Gable(keep,V.UnitX,55,39,15,26,stone);
        Masonry(new(0,14),23,9,-1,16,stone);
        // Warm brick extension and glazed river terrace on the north side.
        var terminal=new V(-1,-33);
        Masonry(terminal,66,11,-.5f,8,0xbca487,-7);
        Box(terminal,V.UnitX,64,10,8,11.8f,0x47636a);
        Masonry(terminal,66.4f,11.3f,11.8f,13.2f,0xd3c2a5,-7);
        Box(terminal-new V(0,5.75f),V.UnitX,65,.7f,5.4f,5.8f,0xa59376);
        for(int i=-2;i<=2;i++)
        {
            V door=terminal+new V(i*2.7f,-5.58f);
            Panel(door,V.UnitX,2.46f,-.5f,5.3f,0x344c55);
            Mullions(door-V.UnitY*.06f,V.UnitX,2.46f,-.5f,5.8f,0xd4c09c);
        }
        if(detail)
            for(int i=-10;i<=10;i++) Box(terminal+new V(3*i,-5),V.UnitX,.23f,.42f,8,11.8f,0xc0ad8e);
        Lancet(new(0,18.65f),V.UnitX,10,.95f,12,cap);
        Lancet(new(0,18.82f),V.UnitX,8,.95f,11,0x291e1a);
        Box(new(0,19),V.UnitX,12,.5f,14,14.7f,baseStone);
        Box(new(0,28),V.UnitX,11,19,-.7f,1,baseStone);
        for(int i=-4;i<=4;i++) Box(new(i*2.2f,18),V.UnitX,1.3f,1.4f,16,17.4f,cap);
        for(int s=-1;s<=1;s+=2)
        {
            Box(new(s*5,28),V.UnitX,.65f,19,1,2.3f,cap);
            var gate=new V(s*10,17);
            Spire(gate,-1,6,5.6f,5.3f,baseStone,12,-8);
            Spire(gate,6,16,5.3f,5.3f,stone,12,-8);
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
            Spire(turret,-1,9,7.8f,7.3f,baseStone,12,-8);
            Spire(turret,9,22,7.3f,7.3f,stone,12,-8);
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
        AddFlag(new(0,12),30.9f,5.4f,new(CircuitFlag.None,Local:Emblem.AntwerpCity));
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
