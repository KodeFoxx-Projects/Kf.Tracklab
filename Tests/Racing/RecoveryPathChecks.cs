using TrackLab;
using V = System.Numerics.Vector2;

static class RecoveryPathChecks
{
    internal static void CheckPickup(Circuit track,Layout layout,ClearanceMap clearance,
        V wreck,V heading,CarClass car)
    {
        float width=Vehicle.For(car).HalfWidth;
        float length=car==CarClass.Truck?3.16f:2.63f;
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
        int[] hints=[-1,-1,-1,-1];
        var prior=path.At(-path.Arrival);
        for(float d=-path.Arrival;d<path.Departure+.22f;d+=.22f)
        {
            var rig=path.At(Math.Min(d,path.Departure));
            Check(V.Distance(prior.Point,rig.Point)<.223f && Math.Abs(rig.Heading.LengthSquared()-1)<.001f,
                "discontinuous drive or bad heading");
            prior=rig;
            V side=SurfaceMap.Right(rig.Heading);
            for(int i=0;i<4;i++)
            {
                V corner=rig.Point+rig.Heading*((i&1)==0?5.7f:-5.5f)+side*((i&2)==0?1.6f:-1.6f);
                var local=SurfaceMap.Project(layout.Road,corner,hints[i]);
                hints[i]=local.Index;
                if(clearance.Guardrail(local.Index,Math.Sign(local.Offset)))
                    Check(Math.Abs(local.Offset)<track.Width*.5f+clearance.WallGap,"corner across rail");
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
            for(int i=0;i<=120;i++)
            {
                var (deck,f)=RecoveryPath.PitStop(layout.Pit,bay,Math.Min(1,i*.01f),Math.Max(0,(i-100)*.05f));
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
