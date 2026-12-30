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

    readonly record struct Tick(V Position,V Forward,float Speed,float Yaw,BarrierImpact Impact,int Damage,
        int Corner,TrackFlag Flag,WheelDamage FrontLeft,WheelDamage FrontRight,WheelDamage RearLeft,WheelDamage RearRight);

    // Reproduce a seeded stunt with the same 120 Hz physics in both frame groupings.
    // The impact ends accelerated playback. Check the actual stop and carrier path.
    static void CheckStunts()
    {
        int pairs=0,steps=0;
        var trace=new List<Tick>();
        foreach(var track in TestCircuits())
        {
            var layout=Geometry.Build(track);
            var line=new RaceLine(track,layout);
            var walls=RecoveryPathChecks.CheckVenue(track,layout);
            foreach(var type in Enum.GetValues<CarClass>())
            foreach(int wet in new[]{0,1})
            {
                trace.Clear();
                int seed=225+(int)type+wet*17;
                var tyres=wet==0?TyreOptions.Default(type):TyreCompound.Wet;
                string label=$"{track.Name} {type} {tyres} seed {seed}";
                foreach(int rate in new[]{1,8})
                {
                    // The garage predictor and playback must apply the same
                    // controls even with driver assists enabled before staging.
                    var race=new HotLap(track,layout,line,type,RunPlan.Push)
                        { ExternalRecovery=true, AutoDrive=false, Assist=DriveAssist.Assisted };
                    Check(race.ConfigureTyres(tyres,wet) && race.TryStageCrash(seed),label+" launch");
                    int ticks=0;
                    while(ticks<360 && race.StagingCrash)
                    for(int i=0;i<2*rate && race.StagingCrash;i++)
                    {
                        race.StepCrash(1f/120);
                        var sample=new Tick(race.Position,race.Forward,race.Speed,race.YawRate,race.LastBarrierHit,
                            race.Damage,race.ImpactCorner,race.Flag,race.Wheel(0),race.Wheel(1),race.Wheel(2),race.Wheel(3));
                        if(rate==1) trace.Add(sample);
                        else Check(ticks<trace.Count && trace[ticks]==sample,label+" 8× motion or contact changed");
                        ticks++;
                    }
                    Check(ticks==trace.Count && race.ImpactCount==1 && race.NeedsRecovery && race.EngineCut &&
                        race.LastBarrierHit.Material!=BarrierMaterial.Open && race.Damage>0 &&
                        race.Flag==TrackFlag.DoubleYellow,label+" impact");
                    if(rate==1) continue;
                    for(int i=0;i<1800 && (race.Speed>0 || race.Flag!=TrackFlag.Red);i++) race.Step(1f/120,0,0,0);
                    Check(race.Speed==0 && race.Flag==TrackFlag.Red,label+" stop");
                    RecoveryPathChecks.CheckPickup(track,layout,walls,race.Position,race.Forward,type);
                    steps+=ticks;
                    pairs++;
                }
            }
        }
        Console.WriteLine($"Seeded impacts passed: {pairs} dry/wet pairs, {steps} identical steps at 1× and 8×, red flags and carrier paths.");
    }

    internal static IEnumerable<Circuit> TestCircuits()=>Examples.All().Concat(Heathrow.Create()).Concat(Antwerp.Create()).Concat(Snetterton.Create()).Append(new Circuit
    {
        Name="Fresh study",Closed=true,Width=16,
        Points=[new(-98,180,45),new(400,180,48),new(400,-180,45),new(-98,-180,45)]
    });

    static void CheckEscapes()
    {
        // A single heading comparison misses the tight S entirely.
        foreach(int sign in new[]{-1,1})
        foreach(float leg in new[]{24f,35f,50f})
        {
            var c=new Circuit { Width=12, Points=[new(-320,0,15),new(0,0,15),
                new(leg,leg*sign,15),new(320,leg*sign,15)] };
            var map=Plan(c,out var route);
            var grip=new SurfaceMap(c,route);
            var mid=new V(leg,sign*leg)*.5f;
            int i=Enumerable.Range(0,route.Road.Length).MinBy(j=>V.DistanceSquared(route.Road[j].Position,mid));
            string label=$"S bend {leg} m sign {sign}";
            Check(!route.Intersects,label+" geometry");
            var entry=map.Edge(i,-sign);
            var exit=map.Edge(i,sign);
            Check(exit.Material==BarrierMaterial.BeltedTyres && (leg>40?
                entry.Material==BarrierMaterial.BeltedTyres && entry.Residual<12:
                entry.Material==BarrierMaterial.Modular && entry.Residual>exit.Residual+5),label+" exposure");
            var s=route.Road[i];
            foreach(int side in new[]{-1,1})
            {
                var (start,stop)=map.Gravel(i,side);
                var dir=SurfaceMap.Right(s.Tangent)*side;
                Check(stop>start && stop<map.Edge(i,side).Offset && grip.At(s.Position+dir*((start+stop)*.5f))==Surface.Gravel,
                    label+" live gravel");
                var f=map.Face(i,side);
                Check(f.Material==map.Edge(i,side).Material && grip.Barriers.Sweep(f.A-dir*.5f,f.A+dir*.5f,.05f,out _),
                    label+" missing face");
            }
        }
        // Keep the approach fixed while changing only the escape surface or slope.
        float Risk(float grade=0,float bank=0,bool street=false)
        {
            var c=new Circuit { Width=12,Points=[new(-600,0,20),new(600,0,20),new(600,300,40)] };
            var route=Geometry.Build(c);
            for(int j=0;j<route.Road.Length;j++)
                route.Road[j]=route.Road[j] with { Grade=grade,Banking=bank };
            var map=new ClearanceMap();
            map.Build(route,6,street:street);
            return map.Edge(220,1).Residual;
        }
        float flat=Risk();
        Check(Risk(grade:-.08f)>flat && Risk(grade:.08f)<flat && Risk(bank:10)>flat &&
            Risk(bank:-10)<flat && Risk(street:true)<flat,"slope, crossfall and wet paving change residual speed");
        Console.WriteLine("Escape checks passed: six mirrored chicanes and six straight profiles.");
    }

    static void CheckJumpBar()
    {
        var source=Examples.All().Single(c=>c.Name=="Porto Mare");
        var track=Geometry.JumpCopy(source,Geometry.Build(source),0,true) ?? throw new Exception("Porto Mare jump");
        var layout=Geometry.Build(track);
        var bar=layout.JumpBars.Single();
        var line=new RaceLine(track,layout);
        var centre=layout.Road.Select(s=>s.Position).ToArray();
        float crest=SurfaceMap.Project(layout.Road,track.Points.Single(p=>p.JumpBar).Position).Distance;
        foreach(var type in new[]{CarClass.MonsterTruck,CarClass.StadiumTruck})
        foreach(int speed in new[]{28,36})
        {
            var race=new HotLap(track,layout,line,type,RunPlan.Push);
            race.RollingStart(new(centre,line.Speeds),crest-14,speed);
            race.AutoDrive=false;
            float Beyond()=>V.Dot(race.Position-bar.Center,bar.Forward);
            for(int i=0;i<240 && Beyond()<4;i++) race.Step(1f/120,0,0,0);
            Check(Beyond()>=4 && (speed==28
                ? race.ImpactCount==1 && race.ImpactCorner>=2 && race.Speed>12 && Math.Abs(race.YawRate)<.02f
                : race.ImpactCount==0),$"{type} jump bar at {speed} m/s");
        }
        // A shared stunt design must stay drivable by every conventional class.
        foreach(var type in Enum.GetValues<CarClass>())
        {
            if(type is CarClass.MonsterTruck or CarClass.StadiumTruck) continue;
            var race=new HotLap(track,layout,line,type,RunPlan.Push);
            race.RollingStart(new(centre,line.Speeds),crest-14,28);
            race.AutoDrive=false;
            for(int i=0;i<240;i++)
            {
                race.Step(1f/120,0,0,0);
                Check(race.Lift==0 && race.ImpactCount==0,$"{type} encountered a truck jump");
            }
            Check(V.Dot(race.Position-bar.Center,bar.Forward)>4,$"{type} failed to cross the cleared road");
        }
    }

    public static void Run(bool details=false)
    {
        CheckJumpBar();
        CheckEscapes();
        HotLap.CheckBarrierBody(details);
        HotLap.CheckBarrierEnds();
        HotLap.CheckRunoff(details);
        CheckStunts();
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
        var venues=Examples.All().Concat(Heathrow.Create()).Concat(Antwerp.Create()).Concat(Snetterton.Create()).ToArray();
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
            var bay=TrackEquipment.At(layout.Pit,layout.Pit[^1].Distance*.5f);
            var outwards=SurfaceMap.Right(bay.Tangent)*layout.PitSide;
            V Door(float along,float depth)=>bay.Position+bay.Tangent*along+outwards*depth;
            Check(surface.Barriers.Sweep(Door(12,6),Door(12,14),.85f,out _) &&
                !surface.Barriers.Sweep(Door(0,6),Door(0,14),.85f,out _) &&
                surface.Barriers.Sweep(Door(0,14),Door(0,20),.85f,out _),
                track.Name+" closed shutter, open service door and solid back wall");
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

namespace TrackLab
{
    // Exercise the real swept body, contact solver, wheel damage and flags.
    // The test assembly sets the last 1/120 s of travel into the same wall.
    public sealed partial class HotLap
    {
        // Start the nose ten metres from an identical concrete face. The
        // street fixture supplies paving, the open straight a grass verge
        // and the outside of the bend an actual generated gravel bed.
        internal static void CheckRunoff(bool details)
        {
            int cases=0;
            var coast=new Dictionary<(CarClass,float),float>();
            foreach(var surface in new[]{Surface.Asphalt,Surface.Grass,Surface.Gravel})
            {
                var track=new Circuit
                {
                    Name="Escape",Closed=true,Width=16,PitSegment=2,VenueId=surface==Surface.Asphalt?Antwerp.Id:null,
                    Points=[new(-300,0,45),new(300,0,45),new(300,260,45),new(-300,260,45)]
                };
                for(int i=0;i<track.Points.Count;i++) track.Points[i]=track.Points[i] with {LeftBarrier=BarrierMaterial.Concrete};
                var layout=Geometry.Build(track);
                var line=new RaceLine(track,layout);
                var walls=new ClearanceMap();
                walls.Build(layout,track.Width*.5f);
                var road=Enumerable.Range(0,layout.Road.Length-1);
                int index=surface==Surface.Gravel?road.MaxBy(i=>walls.Gravel(i,-1).stop):
                    road.MinBy(i=>layout.Road[i].Position.LengthSquared());
                var face=walls.Face(index,-1);
                foreach(var group in Enum.GetValues<CarClass>())
                {
                    float dry=0;
                    foreach(float wet in new[]{0f,1f})
                    foreach(float brake in new[]{0f,1f})
                    {
                        string label=$"{group} {surface} wet={wet} brake={brake}";
                        var race=new HotLap(track,layout,line,group,RunPlan.Push) {AutoDrive=false};
                        var tyres=wet==0?TyreOptions.Default(group):TyreCompound.Wet;
                        if(!race.ConfigureTyres(tyres,wet)) throw new Exception(label+" tyres");
                        race._state=State.Running;
                        race.Forward=-V.Normalize(SurfaceMap.Right(face.B-face.A));
                        float nose=race._car.HalfWidth+race._car.Wheelbase*.5f-.25f;
                        race.Position=(face.A+face.B)*.5f-race.Forward*(10+nose);
                        race._velocity=40;
                        race._road=SurfaceMap.Project(layout.Road,race.Position);
                        race.RefreshContacts();
                        int patches=0;
                        for(int t=0;t<100 && race.ImpactCount==0;t++)
                        {
                            if(race.Surface==surface) patches++;
                            race.Step(1f/120,0,0,brake);
                        }
                        var hit=race.LastBarrierHit;
                        float speed=hit.ClosingSpeed;
                        if(patches<4 || race.ImpactCount!=1 || hit.Material!=BarrierMaterial.Concrete || !(speed is >0 and <40) ||
                            Math.Abs(speed-hit.Incoming.Length())>.005f || hit.Outgoing.Length()>hit.Incoming.Length())
                            throw new Exception(label+" runoff or energy");
                        if(brake==0)
                        {
                            if(coast.TryGetValue((group,wet),out float previous) && speed>=previous)
                                throw new Exception(label+" missing extra drag");
                            coast[(group,wet)]=speed;
                        }
                        else
                        {
                            if(speed>=coast[(group,wet)] || wet>0 && speed<=dry)
                                throw new Exception(label+" brake response");
                            dry=speed;
                        }
                        if(details) Console.WriteLine(FormattableString.Invariant(
                            $"RUNOFF {label} ticks={patches} in={speed:F3} out={hit.Outgoing.Length():F3}"));
                        if(group==CarClass.Formula && brake==0 && surface!=Surface.Gravel)
                        {
                            // A red flag disables the pedals, not the rebound.
                            var start=race.Position;
                            race.Step(1f/120,1,1,0);
                            if(!race.RedStop || race.Throttle!=0 || race.Speed<hit.Outgoing.Length()*.9f ||
                                V.Dot(race.Position-start,hit.Normal)<=0)
                                throw new Exception(label+" lost rebound");
                            for(int i=0;i<360 && race.Speed>0;i++) race.Step(1f/120,1,1,0);
                            if(race.Speed!=0 || race.ImpactCount!=1) throw new Exception(label+" failed to settle");
                        }
                        cases++;
                    }
                }
            }
            Console.WriteLine($"Runoff passed: {cases} dry/wet coasting and braking approaches.");
        }

        internal static void CheckBarrierBody(bool details)
        {
            int sweeps=0, contacts=0, severe=0, repeats=0, flanks=0;
            foreach(var material in Enum.GetValues<BarrierMaterial>().Skip(1))
            {
                var track=new Circuit
                {
                    Name="Graded test straight",Closed=true,Width=16,PitSegment=2,
                    Points=[new(-300,0,45,Elevation:0){LeftBarrier=material,RightBarrier=material},
                        new(300,0,45,Elevation:24),new(300,260,45,Elevation:24),new(-300,260,45)]
                };
                var layout=Geometry.Build(track);
                var walls=new ClearanceMap();
                walls.Build(layout,track.Width*.5f,track.Forest);
                int middle=Enumerable.Range(0,layout.Road.Length-1).MinBy(i=>layout.Road[i].Position.LengthSquared());
                var line=new RaceLine(track,layout);
                foreach(var type in Enum.GetValues<CarClass>())
                {
                    var race=new HotLap(track,layout,line,type,RunPlan.Push);
                    var car=race._car;
                    // Drive the gap between the centre and axle discs into
                    // an exposed end, on both flanks and in both directions.
                    for(int side=-1;side<=1;side+=2)
                    {
                        V tip=new(900,side*100), normal=-side*V.UnitY;
                        float radius=material==BarrierMaterial.PitEnd?.35f:0;
                        race._map.Barriers.Add(new(tip,tip-normal*4,material,radius));
                        for(int end=-1;end<=1;end+=2)
                        {
                            race.Forward=race._beforeHeading=V.UnitX;
                            var touch=tip+normal*(car.HalfWidth+radius)+V.UnitX*(end*(car.Wheelbase*.5f-.25f)*.5f);
                            race.Position=touch-normal*.04f;
                            if(!race.BodyContact(touch+normal*.04f,out var flank) || flank.Material!=material ||
                                V.Dot(flank.Normal,normal)<.999f || Math.Abs(flank.Time-.5f)>.001f ||
                                V.Distance(flank.Point,tip+normal*radius)>.001f || Math.Abs(flank.Depth-.04f)>.001f)
                                throw new Exception($"Flank at exposed end {type} {material}, side {side}, end {end}: {flank}");
                            race.Position=touch+normal*.04f;
                            if(race.BodyContact(touch-normal*.04f,out _) ||
                                race.BodyContact(race.Position+V.UnitX*.5f,out _))
                                throw new Exception("Departing or clear side hit");
                            race.Position=touch-normal*4;
                            if(!race.BodyContact(touch+normal*4,out flank) || Math.Abs(flank.Time-.5f)>.001f)
                                throw new Exception("Tunnelling at a wall tip");
                            // Yaw alone swings the flank across the tip.
                            var (s,c)=MathF.SinCos(side*end*.01f);
                            race.Position=touch;
                            race._beforeHeading=new(c,s);
                            race.Forward=new(c,-s);
                            if(!race.BodyContact(touch,out flank) || Math.Abs(flank.Time-.5f)>.002f)
                                throw new Exception($"Rotating flank {type} {material}: {flank}");
                            flanks++;
                        }
                    }
                    foreach(float wet in new[]{0f,1f})
                    foreach(float speed in new[]{10f,32f,72f})
                    foreach(int degrees in new[]{7,40,90})
                    for(int corner=0;corner<4;corner++)
                    {
                        void Check(bool ok,string reason)
                        {
                            if(!ok) throw new Exception($"Body sweep {material} {type} wet={wet} {speed} m/s {degrees} deg corner {corner}: {reason}");
                        }
                        int side=corner%2==0?-1:1, end=corner<2?1:-1;
                        var face=walls.Face(middle,side);
                        Check(face.Material==material && walls.Face(middle+1,side).A==face.B,"straight wall join");
                        var normal=-side*V.UnitY;
                        var heading=new V(.96f,.28f*side*end);
                        float shoulder=type switch { CarClass.MonsterTruck=>.545f, CarClass.StadiumTruck=>.159f, _=>.27f };
                        V Patch(V h)=>h*(end*car.Wheelbase*.5f)+SurfaceMap.Right(h)*(side*(car.HalfWidth-shoulder));
                        var (sin,cos)=MathF.SinCos(degrees*MathF.PI/180);
                        V motion=speed*new V(cos,side*sin);
                        float yaw=.1f*side*end;
                        race.ResetCar();
                        race._state=State.Running;
                        race._beforeHeading=V.Normalize(heading-SurfaceMap.Right(heading)*(yaw/120));
                        // Place the wheel patch exactly at the join halfway through the step.
                        race.Position=face.B+normal*shoulder-(Patch(heading)+Patch(race._beforeHeading))*.5f+motion/240;
                        race.Forward=heading;
                        race.RefreshContacts();
                        race.LocalWetness=wet;
                        race._velocity=V.Dot(motion,heading)*MathF.Sqrt(1+race.Grade*race.Grade);
                        race.SideSpeed=V.Dot(motion,SurfaceMap.Right(heading));
                        race.YawRate=yaw;
                        var previous=race.Position-motion/120;
                        Check(race.BodyContact(previous,out var hit) && hit.Material==material &&
                            V.Dot(hit.Normal,normal)>.999f && V.Distance(hit.Point,face.B)<.004f &&
                            hit.Time is >.4f and <.6f,"corner contact "+hit);
                        var response=race.Response(hit,out float load);
                        int before=race.ImpactCount;
                        var position=race.Position;
                        var incoming=(race._velocity,race.SideSpeed,race.YawRate,race._beforeHeading);
                        race.ResolveImpact(previous);
                        Check(response.Corner==corner && V.Distance(response.Incoming,motion)<.001f &&
                            Math.Abs(race.Grade)>.02f && Math.Abs(response.ClosingSpeed+
                            V.Dot(motion+yaw*SurfaceMap.Right(hit.Point-position),normal))<.005f,"orientation and yaw");
                        float inertia=(car.Wheelbase*car.Wheelbase+4*car.HalfWidth*car.HalfWidth)/12;
                        Check(V.Dot(response.Outgoing,normal)>=-.005f && response.Outgoing.LengthSquared()+
                            inertia*response.Yaw*response.Yaw<=motion.LengthSquared()+inertia*yaw*yaw+.01f,"impact energy");
                        race._beforeHeading=heading;
                        Check(!race.BodyContact(race.Position+normal,out _),"separation after contact");
                        int count=response.ClosingSpeed>=1.6f?1:0;
                        Check(race.ImpactCount==before+count && !race.LapValid,"impact threshold");
                        if(count==1)
                        {
                            Check(race.LastBarrierHit==response && race.ImpactCorner==corner,"damage corner");
                            Check(race.Damage==car.Impact(load,side*.96f).damage,"damage");
                        }
                        if(degrees==90 && speed==72) { Check(race.NeedsRecovery,"high speed"); severe++; }
                        if(details) Console.WriteLine(FormattableString.Invariant(
                            $"BODY {material} {type} wet={wet} deg={degrees} in={response.Incoming} n={hit.Normal} out={response.Outgoing} loss={speed-response.Outgoing.Length():F2} grade={race.Grade:F3} compression={response.Compression:F3} yaw={response.Yaw:F2} corner={response.Corner} damage={race.Damage} wheel={race.Wheel(corner)}"));
                        // Replaying the same overlap within the cooldown must not add damage.
                        var state=(race.Damage,race.DamageEvent,race.LastBarrierHit,race.ImpactCount);
                        race.Position=position;
                        (race._velocity,race.SideSpeed,race.YawRate,race._beforeHeading)=incoming;
                        race.ResolveImpact(previous);
                        Check(state==(race.Damage,race.DamageEvent,race.LastBarrierHit,race.ImpactCount),"duplicate contact");
                        if(degrees==40 && speed==10)
                        {
                            // A scrape should not suppress a new, damaging strike
                            // at the same corner once the incident timer expires.
                            Check(race.Damage==0 && race.Flag==TrackFlag.Yellow,"warning after scrape");
                            for(int i=0;i<55;i++) race.UpdateSignals(1f/120);
                            race.Position=position+motion/120;
                            (race._velocity,race.SideSpeed,race.YawRate,race._beforeHeading)=incoming;
                            race._velocity*=3;
                            race.SideSpeed*=3;
                            race.ResolveImpact(previous-motion/120);
                            Check(race.ImpactCount==before+2 && race.ImpactCorner==corner && race.Damage>0 &&
                                race.Flag==TrackFlag.DoubleYellow && race.LastBarrierHit.ClosingSpeed>2*response.ClosingSpeed,
                                "distinct second strike");
                            repeats++;
                        }
                        sweeps++;
                        contacts+=count;
                    }
                }
            }
            Console.WriteLine($"Body checks passed: {sweeps} graded sweeps, {contacts} recorded impacts, {severe} severe direct hits, {repeats} follow-up strikes, {flanks} exposed ends.");
        }
    }
}
