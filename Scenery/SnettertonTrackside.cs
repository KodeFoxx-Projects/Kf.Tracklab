using Godot;
using System;
using V=System.Numerics.Vector2;

namespace TrackLab;

public partial class CircuitWorld
{
    const uint WalkGreen=0x357858, LineWhite=0xf1eddd, Rail=0xacb4b4;

    // The green footway is on the left when walking out of the paddock.
    // Carry it across both abutments and the curved approach ramps.
    void BentleyWalkway(V p,V f,V r,bool low)
    {
        _batch.Flat(p-f*3.94f,r,56,1.66f,6.76f,WalkGreen);
        _batch.Flat(p-f*3.11f,r,56,.14f,6.78f,LineWhite);
        for(int i=-4;i<=4;i++) _batch.Flat(p+r*(i*6)+f*.48f,r,3,.14f,6.77f,LineWhite);
        for(int side=-1;side<=1;side+=2)
        {
            V pier=p+r*(26*side);
            Box(pier,f,11.3f,4.35f,-1,.46f,0x737572);
            Box(pier,f,11.6f,5.2f,5.63f,5.98f,0x484d51);
            Box(p+f*(5.07f*side),r,56,.42f,5.71f,5.91f,0x3e4547);
            if(low) continue;
            // Recessed casting joints on the concrete and steel bearings.
            for(int i=-2;i<=2;i++)
            {
                var axis=pier+f*(i*2);
                Box(axis-r*(1.99f*side),f,.08f,.1f,.45f,5,0x817d76);
                Box(axis,f,1.2f,5.6f,5.68f,5.92f,0x353b3b);
            }
        }
        if(low) return;
        // One set of beams shared by the two fasciae.
        for(int i=-3;i<=3;++i)
        {
            Box(p+f*i*1.35f,r,49,.24f,5.59f,5.95f,0x434443);
            Box(p+f*i*1.35f,r,49,.52f,5.54f,5.62f,0x575955);
        }
    }

    void BentleyRamp(Func<int,float,Vector3> edge,int side,bool low)
    {
        for(int i=0;i<8;i++)
        {
            Vector3 At(float t,float x,float y)=>edge(i,x).Lerp(edge(i+1,x),t)+Vector3.Up*y;
            void Paint(float x,float z,float a,float b,float y,uint colour)=>
                _batch.Quad(At(a,x,y),At(a,z,y),At(b,z,y),At(b,x,y),colour);
            Paint(-4.77f,-3.11f,0,1,.04f,WalkGreen);
            Paint(-3.18f,-3.04f,0,1,.063f,LineWhite);
            bool crossing=side<0 && i==7;
            if(crossing)
            {
                for(int stripe=0;stripe<8;stripe++)
                    Paint(stripe*.9f-3,stripe*.9f-2.52f,.34f,.78f,.05f,LineWhite);
            }
            else Paint(.41f,.55f,.15f,.57f,.04f,LineWhite);
            if(low || crossing) continue;
            for(int edgeSide=-1;edgeSide<=1;edgeSide+=2)
            {
                float x=edgeSide*4.86f;
                for(int row=0;row<2;row++)
                {
                    float h=.48f+row*.53f;
                    _batch.Quad(At(0,x,h),At(0,x,h+.11f),At(1,x,h+.11f),At(1,x,h),Rail);
                }
                for(int n=0;n<3;n++)
                {
                    float t=n/3f;
                    _batch.Quad(At(t,x,-.05f),At(t,x,1.13f),At(t+.017f,x,1.13f),At(t+.017f,x,-.05f),0x6f7776);
                }
            }
        }
    }

    void BentleyLanding(V end,V f,V r,bool low)
    {
        // The crossing links the two bank walks. Keep the public paths
        // off every playable alignment, including locally edited copies.
        Path(-1,Snetterton.Point(652,432));
        Path(1,Snetterton.Point(725,414));
        void Path(int side,V to)
        {
            V from=end+f*side*4.12f+r*4;
            V axis=V.Normalize(to-from);
            float length=V.Distance(from,to);
            if(!SnettertonSite((from+to)*.5f,axis,length,2.1f)) return;
            int steps=(int)MathF.Ceiling(length/5);
            Vector3 Edge(int i,float offset)
            {
                var p=V.Lerp(from,to,(float)i/steps)+Right(axis)*offset;
                float lift=i==0?.21f:0;
                return At(p,HeightAt(p)-.38f+lift);
            }
            for(int i=0;i<steps;i++)
                _batch.Quad(Edge(i,-1),Edge(i,1),Edge(i+1,1),Edge(i+1,-1),0xb6ab92);
        }
        var sign=end-r*3;
        if(low || !SnettertonSite(sign,f,6,1)) return;
        _batch.Align(new Sample{Height=HeightAt(sign)});
        for(int i=-1;i<=1;i+=2) Box(sign+f*(i*1.77f),f,.11f,.11f,-.58f,2.22f,0x737572);
        Box(sign,f,5.25f,.19f,.86f,2.35f,0x1b4035);
        Stencil(sign+r*.12f,-r,1.76f,.41f,"< WYATTS WALK",LineWhite);
        Stencil(sign+r*.12f,-r,1.09f,.41f,"BRUNDLE >",LineWhite);
    }

    void WyattPath(Func<int,float,Vector3> crest,int i,int count,V axis,bool low)
    {
        Vector3 Edge(int n,float x)=>crest(n,x)+Vector3.Up*.045f;
        _batch.Quad(Edge(i,-.08f),Edge(i,.018f),Edge(i+1,.018f),Edge(i+1,-.08f),0xb6ab92);
        if(low || i<2 || i>=count-2 || i%4!=2) return;
        var spot=Edge(i,.085f);
        V p=new(spot.X,spot.Z);
        _batch.Align(new Sample{Height=spot.Y});
        Box(p,axis,.6f,.63f,-.08f,1,0x244634);
        Box(p,axis,.73f,.71f,.94f,1.08f,0x355d49);
        Box(p,axis,.64f,.65f,.7f,.78f,LineWhite);
        _batch.Align(default);
    }
}
