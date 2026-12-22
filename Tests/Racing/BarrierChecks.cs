using System.Diagnostics;
using TrackLab;
using V=System.Numerics.Vector2;

static class BarrierChecks
{
    static void Check(bool ok,string detail)
    {
        if(!ok) throw new Exception("Protection: "+detail);
    }

    static ClearanceMap Plan(Circuit circuit,out Layout layout)
    {
        layout=Geometry.Build(circuit);
        var map=new ClearanceMap();
        map.Build(layout,circuit.Width*.5f,circuit.Forest);
        return map;
    }

    public static void Run(bool details=false)
    {
        var grid=new BarrierGrid();
        grid.Add(new(new(0,-5),V.Zero,BarrierMaterial.SteelRail));
        grid.Add(new(V.Zero,new(0,5),BarrierMaterial.SteelRail));
        Check(grid.Sweep(new(-6,0),new(2,0),1,out var join) && join.Normal==-V.UnitX &&
            Math.Abs(join.Time-.625f)<.0001f && join.Depth==3,"8 m sweep through join");
        Check(!grid.Sweep(new(-1,0),new(-2,0),1,out _) &&
            !grid.Sweep(new(-1,-1),new(-1,1),1,out _) &&
            !grid.Sweep(new(-3,6.1f),new(3,6.1f),1,out _),"departure, parallel scrape and clear gap");
        Check(grid.Sweep(new(-2,5.6f),new(2,5.6f),1,out var cap) && cap.Normal.Y>.5f &&
            grid.Sweep(new(1,0),new(-1,0),.18f,out var back) && back.Normal.X==1,"round end and reverse strike");

        int contacts=0;
        foreach(var material in Enum.GetValues<BarrierMaterial>().Skip(1))
        foreach(var group in Enum.GetValues<CarClass>())
        foreach(float wet in new[]{0f,1f})
        foreach(float speed in new[]{10f,32f,72f})
        foreach(int degrees in new[]{7,40,90})
        {
            var car=Vehicle.For(group);
            var (sin,cos)=MathF.SinCos(degrees*MathF.PI/180);
            V velocity=new(speed*sin,speed*cos);
            var hit=join with {Material=material};
            var profile=BarrierResponse.For(material);
            var strike=profile.Resolve(hit,new(-1,-.4f),velocity,.1f,car.Mass,1.4f,wet,1,out float load);
            var damage=car.Impact(load,cos);
            Check(strike.Outgoing.X<=.0001f && strike.Outgoing.LengthSquared()+1.4f*strike.Yaw*strike.Yaw<=
                velocity.LengthSquared()+1.4f*.01f+.01f,"outward response without kinetic energy gain");
            Check(strike.Compression>=0 && strike.Compression<=profile.Stroke &&
                (material==BarrierMaterial.Concrete?strike.Compression==0:strike.Compression>0) &&
                load<=strike.ClosingSpeed+.001f,"finite compression and effective load");
            Check(strike==profile.Resolve(hit,new(-1,-.4f),velocity,.1f,car.Mass,1.4f,wet,1,out _),"repeatability");
            if(degrees==90 && speed==72) Check(damage.severe,"hard square hit");
            if(details) Console.WriteLine(FormattableString.Invariant(
                $"STRIKE {material} {group} wet={wet} deg={degrees} in={velocity} n={strike.Normal} out={strike.Outgoing} loss={velocity.Length()-strike.Outgoing.Length():F2} compression={strike.Compression:F3} yaw={strike.Yaw:F2} corner={strike.Corner} damage={damage.damage} wheel={damage.wheel}"));
            contacts++;
        }

        int faces=0,joins=0,centre=0;
        var venues=Examples.All().Concat(Heathrow.Create()).Concat(Antwerp.Create()).ToArray();
        foreach(var track in venues)
        {
            var map=Plan(track,out var layout);
            var copy=Plan(track.Copy(),out _);
            var surface=new SurfaceMap(track,layout);
            var counts=new int[7];
            int[] sides=new int[2];
            for(int i=0;i<layout.Road.Length-1;i++)
            {
                Check(!surface.Barriers.Sweep(layout.Road[i].Position,layout.Road[i+1].Position,2.4f,out _),
                    $"{track.Name} centreline {i}");
                centre++;
            }
            for(int i=0;i<layout.Road.Length-1;i++)
            for(int sign=-1;sign<=1;sign+=2)
            {
                var face=map.Face(i,sign);
                Check(face==copy.Face(i,sign) && map.Edge(i,sign)==copy.Edge(i,sign),"copy determinism");
                counts[(int)face.Material]++;
                if(face.Material==BarrierMaterial.Open) continue;
                sides[sign<0?0:1]++;
                V mid=(face.A+face.B)*.5f;
                V normal=V.Normalize(SurfaceMap.Right(face.B-face.A));
                Check(surface.Barriers.Sweep(mid-normal*.32f,mid+normal*.32f,.08f,out var hit) &&
                    V.Distance(hit.Point,mid)<.012f && hit.Material==face.Material,$"{track.Name} face {i} side {sign} {face} {hit}");
                Check(surface.Barriers.Sweep(face.A-normal*.8f,face.A+normal*.8f,.2f,out _) &&
                    surface.Barriers.Sweep(face.B-normal*.8f,face.B+normal*.8f,.2f,out _),
                    $"{track.Name} endpoint {i} side {sign}");
                var next=map.Face(i+2==layout.Road.Length?0:i+1,sign);
                if(next.Material!=BarrierMaterial.Open)
                {
                    Check(face.B==next.A,$"{track.Name} open seam at {i}");
                    joins++;
                }
                faces++;
            }
            Check(sides.Sum()>0 && map.PitWalls.Length==3 && map.PitWalls[0].Material==BarrierMaterial.PitEnd,
                track.Name+" active protection");
            if(track.VenueId==Antwerp.Id) Check(counts[1]>counts[0],"street enclosure");
            if(track.VenueId==Heathrow.Id) Check(counts[0]>counts[3]*3 && counts[3]>0,"open runway with local packs");
            if(track.Name=="Highbank Oval") Check(counts[5]==sides.Sum(),"oval protection");
            Console.WriteLine($"{track.Name}: L/R {sides[0]}/{sides[1]}, open/concrete/rail/tyres/modular/foam/end {string.Join('/',counts)}, pit {map.PitWalls.Length}");
        }
        var custom=new Circuit{ Width=16,Points=[new(0,0,45),new(820,0,48),new(820,350,55)] };
        float Peak(Circuit c)
        {
            var map=Plan(c,out var route);
            return Enumerable.Range(0,route.Road.Length-1).Max(i=>map.Edge(i,-1).Residual);
        }
        float straight=Peak(custom);
        var shortRun=custom.Copy();
        shortRun.Points[0]=new(690,0,45);
        var wide=custom.Copy();
        wide.Points[1]=wide.Points[1] with {Radius=250};
        Check(straight>Peak(shortRun)+2 && straight>Peak(wide)+2,"approach length and corner radius affect risk");
        var reversed=custom.Copy();
        reversed.Points.Reverse();
        var flipped=Plan(reversed,out var backLayout);
        Check(Enumerable.Range(0,backLayout.Road.Length-1).Any(i=>flipped.Gravel(i,1).stop>0),"reversed outside");
        custom.Points[0]=custom.Points[0] with {LeftBarrier=BarrierMaterial.Open,RightBarrier=BarrierMaterial.SteelRail};
        var manual=Plan(custom,out var updated);
        Check(manual.Face(15,-1).Material==BarrierMaterial.Open && manual.Face(15,1).Material==BarrierMaterial.SteelRail,
            "manual opening and rail");
        custom.Props=[new(PropKind.Tree,updated.Road[15].Position.X,16,0)];
        var constrained=Plan(custom,out _);
        Check(constrained.Edge(15,1) is {Limited:true,Manual:true, Material:BarrierMaterial.Open} &&
            custom.Points[0].RightBarrier==BarrierMaterial.SteelRail,"preserve conflicting override");
        custom.Props=null;
        custom.Rivers=[[new(0,20,10),new(60,20,10)]];
        Check(Plan(custom,out _).Edge(15,1) is {Limited:true,Material:BarrierMaterial.Open},
            "river bank displaces rail");
        var timer=Stopwatch.StartNew();
        for(int i=0;i<50;i++) Plan(custom,out _);
        Console.WriteLine($"Barrier checks passed: {contacts} strikes, {faces} matched faces including both ends, {joins} joins, {centre} clear centreline segments on {venues.Length} layouts, rebuild {timer.Elapsed.TotalMilliseconds/50:F2} ms/edit.");
    }
}
