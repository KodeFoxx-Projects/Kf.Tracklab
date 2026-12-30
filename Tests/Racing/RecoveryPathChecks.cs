using TrackLab;
using V = System.Numerics.Vector2;

static class RecoveryPathChecks
{
    internal static void CheckHairpin()
    {
        var track=new Circuit
        {
            Name="Banked hairpin",Closed=true,Forest=true,Width=11,PitSegment=0,PitSide=-1,
            Points=[new(-210,0,26),new(210,0,26),new(210,68,26,Elevation:3,Banking:-8),
                new(-210,68,26,Elevation:3,Banking:-8)]
        };
        var layout=Geometry.Build(track);
        var map=CheckVenue(track,layout);
        int at=Enumerable.Range(1,layout.Road.Length-2).Where(i=>layout.Road[i].Position.X>150)
            .MaxBy(i=>V.DistanceSquared(layout.Road[i-1].Tangent,layout.Road[i+1].Tangent));
        var apex=layout.Road[at];
        foreach(int side in new[]{-1,1})
        foreach(var type in Enum.GetValues<CarClass>())
            CheckPickup(track,layout,map,apex.Position+SurfaceMap.Right(apex.Tangent)*side*5,apex.Tangent,type);
        Console.WriteLine($"Banked hairpin recovery passed · both sides × {Enum.GetValues<CarClass>().Length} classes");
    }

    internal static void CheckPickup(Circuit track,Layout layout,ClearanceMap clearance,
        V wreck,V heading,CarClass car)
    {
        float width=Vehicle.For(car).HalfWidth;
        float length=Vehicle.HalfLengthFor(car);
        var path=RecoveryPath.Plan(layout,clearance,track.Width,wreck,heading,width,length,(int)car);
        void Check(bool success,string detail)
        {
            if(!success) throw new Exception($"Carrier {track.Name} {car} at {wreck} {heading}: {detail} {path}");
        }
        Check(path.Available && path.Arrival>=2 && path.Departure>=2,"clear arrival and departure");
        V deck=path.Park-path.Forward*RecoveryPath.DeckOffset;
        Check(Math.Abs(V.Dot(deck-wreck,path.Forward))<.003f && V.Distance(wreck,deck)<6.5f,"side pickup within reach");
        // Test the corners on a finer grid than the planner, using the
        // physical road and pit boundaries independently of its wall list.
        var bay=PitBay.For(layout);
        var faces=new List<BarrierFace>(clearance.PitWalls);
        for(int i=0;i<layout.Road.Length-1;i++)
        for(int sign=-1;sign<=1;sign+=2)
        {
            var face=clearance.Face(i,sign);
            if(face.Material!=BarrierMaterial.Open && V.DistanceSquared(face.A,wreck)<45*45) faces.Add(face);
        }
        var prior=path.At(-path.Arrival);
        for(float d=-path.Arrival;d<path.Departure+.22f;d+=.22f)
        {
            var rig=path.At(Math.Min(d,path.Departure));
            Check(V.Distance(prior.Point,rig.Point)<.223f && Math.Abs(rig.Heading.LengthSquared()-1)<.001f,
                "discontinuous drive or bad heading");
            prior=rig;
            V side=SurfaceMap.Right(rig.Heading);
            // A wreck reached through an open runoff can be behind a nearby
            // rail. Test actual finite faces against the whole carrier, including
            // its deployed deck and load, instead of an infinite road offset.
            foreach(var face in faces)
            {
                float start=0,end=1;
                bool Overlap(V axis,float low,float high)
                {
                    float a=V.Dot(face.A-rig.Point,axis), v=V.Dot(face.B-face.A,axis);
                    low-=face.Radius;
                    high+=face.Radius;
                    if(Math.Abs(v)<.00001f) return a>=low && a<=high;
                    float x=(low-a)/v, y=(high-a)/v;
                    start=Math.Max(start,Math.Min(x,y));
                    end=Math.Min(end,Math.Max(x,y));
                    return start<=end;
                }
                Check(!Overlap(rig.Heading,-5.5f,5.7f) || !Overlap(side,-1.6f,1.6f),"carrier intersects barrier");
            }
            for(int i=0;i<4;i++)
            {
                V corner=rig.Point+rig.Heading*((i&1)==0?5.7f:-5.5f)+side*((i&2)==0?1.6f:-1.6f);
                if(layout.Pit.Length<2) continue;
                var axis=bay.Forward;
                float lateral=V.Dot(corner-bay.Position,SurfaceMap.Right(axis))*bay.Side+bay.Offset;
                float along=V.Dot(corner-bay.Position,axis);
                int bays=Math.Min(18,(int)(layout.Pit[^1].Distance*.46f/12));
                if(Math.Abs(along)<bays*6+8 && bays>0 && Math.Abs(lateral+6.5f)<.35f)
                {
                    var wall=bay.Position-SurfaceMap.Right(axis)*bay.Side*(6.5f+bay.Offset);
                    Check(!clearance.Fits(wall,axis,bays*12+16,.7f),"corner in pit wall");
                }
            }
        }
    }

    internal static ClearanceMap CheckVenue(Circuit track,Layout layout)
    {
        var map=new ClearanceMap();
        map.Build(layout,track.Width*.5f,track.Forest,track.VenueId==Antwerp.Id);
        if(layout.Pit.Length>1)
        {
            var bay=PitBay.For(layout);
            V outside=SurfaceMap.Right(bay.Forward)*bay.Side;
            float run=RecoveryPath.PitApproach(layout,map,track.Width,bay);
            if(run<=0) throw new Exception($"No safe pit return for {track.Name}");
            var lane=bay.Position-outside*bay.Offset;
            void Equipment(V centre,V forward,float halfLength,float halfWidth)
            {
                var right=SurfaceMap.Right(forward);
                void Obstacle(V obstacle,float length,float width)
                {
                    var offset=centre-obstacle;
                    bool Separated(V axis)=>Math.Abs(V.Dot(offset,axis))>
                        halfLength*Math.Abs(V.Dot(forward,axis))+halfWidth*Math.Abs(V.Dot(right,axis))+
                        length*Math.Abs(V.Dot(bay.Forward,axis))+width*Math.Abs(V.Dot(outside,axis));
                    if(!Separated(forward) && !Separated(right) && !Separated(bay.Forward) && !Separated(outside))
                        throw new Exception($"Recovery intersected pit equipment at {track.Name}");
                }
                for(int sign=-1;sign<=1;sign+=2)
                {
                    Obstacle(lane+outside*10.4f+bay.Forward*(sign*4.85f),.12f,.16f);
                    Obstacle(lane+outside*16+bay.Forward*(sign*3.48f),1.415f,.86f);
                }
            }
            for(int i=0;i<=120;i++)
            {
                var (deck,f)=RecoveryPath.PitStop(layout.Pit,bay,Math.Min(1,i*.01f),Math.Max(0,(i-100)*.05f),run);
                Equipment(deck+f*RecoveryPath.DeckOffset,f,5.7f,1.6f);
                Equipment(deck-f*.22f,f,3.92f,1.48f);
                Equipment(deck,f,3.16f,Vehicle.For(CarClass.Truck).HalfWidth);
                if(i==100)
                    for(int step=0;step<=40;step++)
                        Equipment(V.Lerp(deck,bay.Position,step/40f),f,3.16f,Vehicle.For(CarClass.Truck).HalfWidth);
                for(int j=0;j<4;j++)
                {
                    var point=deck+f*((j&1)==0?7f:-4.3f)+SurfaceMap.Right(f)*((j&2)==0?1.6f:-1.6f);
                    float side=V.Dot(point-bay.Position,outside)+bay.Offset;
                    if(side<=-6.15f || side>=9.6f)
                        throw new Exception($"Carrier {track.Name} in wall or garage at {i}: {side}");
                }
                if(i==100 && (V.Distance(deck,bay.Position)<3.2f || V.Dot(f,bay.Forward)<.999f))
                    throw new Exception("Carrier blocks service square at "+track.Name);
            }
            CheckPickup(track,layout,map,bay.Position,bay.Forward,CarClass.Truck);
            CheckPickup(track,layout,map,bay.Position-SurfaceMap.Right(bay.Forward)*bay.Side*(bay.Offset+4.9f),
                bay.Forward,CarClass.GT);
        }
        if(!map.Street) return map;
        for(int sign=-1;sign<=1;sign+=2)
        {
            int bend=Enumerable.Range(1,layout.Road.Length-2).Where(i=>map.Guardrail(i,sign))
                .MaxBy(i=>V.DistanceSquared(layout.Road[i-1].Tangent,layout.Road[i+1].Tangent));
            var sample=layout.Road[bend];
            var edge=sample.Position+SurfaceMap.Right(sample.Tangent)*sign*(track.Width*.5f+map.WallGap-1.6f);
            CheckPickup(track,layout,map,edge,sample.Tangent,CarClass.Truck);
        }
        return map;
    }
}
