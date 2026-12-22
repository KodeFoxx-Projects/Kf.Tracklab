using V=System.Numerics.Vector2;

namespace TrackLab;

public sealed partial class HotLap
{
    // One finite wall on a custom straight. Remove it with a single knot
    // edit and repeat the same glancing trajectory through the new gap.
    internal static void CheckBarrierEnds()
    {
        int cases=0;
        var trace=new (V p,V h,float speed,float side,float yaw,int count,BarrierImpact hit,TrackFlag flag,int damage)[32];
        foreach(var material in Enum.GetValues<BarrierMaterial>().Skip(1))
        {
            var c=new Circuit
            {
                Name="End study",Closed=true,Width=16,PitSegment=3,
                Points=[new(-320,0,45),new(-70,0,45),new(250,0,45),new(250,260,45),new(-320,260,45)]
            };
            for(int i=0;i<c.Points.Count;i++)
                c.Points[i]=c.Points[i] with { LeftBarrier=i==1?material:BarrierMaterial.Open,RightBarrier=BarrierMaterial.Open };
            var road=Geometry.Build(c);
            if(road.Intersects) throw new Exception("Invalid endpoint study");
            var line=new RaceLine(c,road);
            var map=new ClearanceMap();
            map.Build(road,c.Width*.5f);
            var walls=Enumerable.Range(0,road.Road.Length-1).Select(i=>map.Face(i,-1)).Where(f=>f.Material==material).ToArray();
            if(walls.Length<20) throw new Exception("Missing protection in study");
            var opened=c.Copy();
            opened.Points[1]=opened.Points[1] with {LeftBarrier=BarrierMaterial.Open};
            var empty=Geometry.Build(opened);
            var clear=new RaceLine(opened,empty);
            foreach(var group in Enum.GetValues<CarClass>())
            foreach(bool atStart in new[]{true,false})
            foreach(int travel in new[]{-1,1})
            foreach(int end in new[]{-1,1})
            {
                V tip=atStart?walls[0].A:walls[^1].B;
                V normal=V.Normalize(tip-(atStart?walls[0].B:walls[^1].A));
                V heading=SurfaceMap.Right(normal)*travel;
                var car=Vehicle.For(group);
                float body=car.Wheelbase*.5f-.25f;
                V anchor=tip+normal*car.HalfWidth+heading*(end*body*.5f);
                string label=$"{material} {group} start={atStart} travel={travel} end={end}";
                foreach(bool open in new[]{false,true})
                foreach(float closing in open?new[]{9.6f}:new[]{9.6f,0f,-9.6f})
                foreach(int rate in new[]{1,8})
                {
                    bool strike=!open && closing>0;
                    var lap=open?new HotLap(opened,empty,clear,group,RunPlan.Push):new HotLap(c,road,line,group,RunPlan.Push);
                    lap.AutoDrive=false;
                    lap._state=State.Running;
                    lap.Forward=heading;
                    lap.Position=anchor+normal*.03f-heading*.27f;
                    lap._velocity=68;
                    lap.SideSpeed=travel*closing;
                    lap._road=SurfaceMap.Project(lap._layout.Road,lap.Position);
                    lap.RefreshContacts();
                    int tick=0;
                    while(tick<trace.Length)
                    for(int i=0;i<2*rate;i++)
                    {
                        lap.Step(1f/120,0,0,0);
                        var sample=(lap.Position,lap.Forward,lap.Speed,lap.SideSpeed,lap.YawRate,lap.ImpactCount,
                            lap.LastBarrierHit,lap.Flag,lap.Damage);
                        if(rate==1) trace[tick]=sample;
                        else if(trace[tick]!=sample) throw new Exception($"Time grouping {label} tick={tick}");
                        if(strike)
                        {
                            if(lap.ImpactCount!=1 || lap.LastBarrierHit.Material!=material ||
                                V.Distance(lap.LastBarrierHit.Point,tip)>.003f || lap.Flag!=TrackFlag.Yellow)
                                throw new Exception($"Glance {label}, tick={tick} count={lap.ImpactCount} flag={lap.Flag}");
                        }
                        else if(lap.ImpactCount!=0 || lap.Damage!=0)
                            throw new Exception($"Phantom hit {label} open={open} closing={closing}");
                        var offset=tip-lap.Position;
                        float x=V.Dot(offset,lap.Forward), y=V.Dot(offset,SurfaceMap.Right(lap.Forward));
                        float gap=(offset-lap.Forward*Math.Clamp(x,-body,body)).Length()-car.HalfWidth;
                        float wheel=new V(Math.Abs(x)-car.Wheelbase*.5f,Math.Abs(y)-car.HalfWidth+.27f).Length()-.27f;
                        if(!open && Math.Min(gap,wheel)<-.001f || open && tick==0 && gap>=0)
                            throw new Exception($"Clearance {label}, tick={tick} gap={gap:F5} wheel={wheel:F5}");
                        tick++;
                    }
                }
                cases++;
            }
        }
        Console.WriteLine($"End passes: {cases} glances, {cases} parallel, {cases} departing, {cases} after opening, {4*cases*trace.Length} identical steps at 1× and 8×.");
    }
}
