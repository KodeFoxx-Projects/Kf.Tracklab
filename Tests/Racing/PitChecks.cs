using TrackLab;
using V = System.Numerics.Vector2;

static class PitChecks
{
    const float Step = 1f/120;

    static void BrushEntry()
    {
        var track=Examples.All().Single(c=>c.Name=="Ardenne Park");
        var layout=Geometry.Build(track);
        var line=new RaceLine(track,layout);
        HotLap Manual()=>new(track,layout,line,CarClass.Formula,RunPlan.Push){AutoDrive=false};
        void Check(bool success,string detail)
        {
            if(!success) throw new Exception("Manual pit entry: "+detail);
        }

        // #106. A glancing path along the outside edge of the main
        // straight at 3040 m crosses the pit surface at racing speed.
        foreach(var (flying,ordered) in new[]{(false,false),(true,false),(true,true)})
        {
            var car=Manual();
            car.SetPitApproach(new(-218.35f,282.22f),V.Normalize(new V(4.74f,-.39f)),47.44f,flying);
            if(ordered) car.RequestPit();
            bool brushed=false;
            for(int i=0;i<360 && car.Position.X< -111;i++)
            {
                car.Step(Step,0,1,0);
                brushed|=car.Surface==Surface.Pit;
                Check(car.PitRequested==ordered,"a brush changed the box call");
            }
            Check(brushed && car.Surface==Surface.Asphalt && car.Damage==0 && !car.LapValid,
                "pit contact invalidates the lap even after rejoining");
            car.SetPitPosition(car.Position,V.UnitX,car.Speed);
            for(int i=0;i<600 && car.Lap==0;i++) car.Step(Step,0,1,0);
            Check(car.Lap==1 && car.LastCrossingFlying==flying && !car.LastCrossingTimed && car.LapValid && car.PitRequested==ordered &&
                (car.Phase=="IN LAP")==ordered,"request state at the next stripe");
        }

        // Driving into the actual lane without a button still allows
        // service. Aborting that turn must not leave a permanent request.
        var lane=layout.Pit.First(p=>p.Distance>80);
        var manual=Manual();
        manual.SetPitApproach(lane.Position,lane.Tangent,10);
        manual.Step(Step,0,0,0);
        Check(manual.PitRequested && manual.Phase=="IN LAP","committed manual entry");
        manual.SetPitPosition(new(-105,273),V.UnitX,15);
        manual.Step(Step,0,0,0);
        Check(!manual.PitRequested && !manual.LapValid,"aborted manual entry");
        manual.SetPitPosition(lane.Position,lane.Tangent,10);
        manual.Step(Step,0,0,0);
        manual.SetPitPosition(manual.Bay.Position,manual.Bay.Forward,0);
        manual.Step(Step,0,0,0);
        Check(manual.Phase=="SERVICE","manual stop without a button");
        Console.WriteLine("Manual pit brush, ordered stop, aborted entry and unrequested service passed.");
    }

    public static void Run()
    {
        BrushEntry();
        float worst=0;
        int stops=0;
        var custom=new Circuit
        {
            Name="Fresh study",Closed=true,Width=16,
            Points=[new(-98,180,45),new(400,180,48),new(400,-180,45),new(-98,-180,45)]
        };
        foreach (var track in Examples.All().Concat(Heathrow.Create()).Concat(Antwerp.Create()).Append(custom))
        {
            var layout = Geometry.Build(track);
            var line = new RaceLine(track,layout);
            var pit=layout.Pit;
            var bay=PitBay.For(layout);
            if (bay.Offset<5 || V.Distance(bay.Position,bay.Point(pit,bay.Distance))>.001f)
                throw new Exception($"Missing pit bay at {track.Name}: {bay}");
            foreach (var type in Enum.GetValues<CarClass>())
            {
                float routine=type switch { CarClass.Formula=>3.2f, CarClass.Truck=>13, _=>10 };
                var race = new HotLap(track, layout, line, type, RunPlan.Push);
                void Check(bool success, string label)
                {
                    if(!success) throw new Exception($"Pit bay {track.Name} {type}: {label}");
                }
                Check(race.Position==bay.Position && race.Forward==bay.Forward && race.Surface==Surface.Pit,"spawn");
                bool incoming=false, leaving=false, serviced=false, merged=false;
                int serviceTicks=0;
                for(int tick=0;tick<120*850;tick++)
                {
                    V previous=race.Position;
                    float speed=race.Speed;
                    race.Step(Step,0,0,0);
                    Check(race.ImpactCount==0,"barrier contact before pit rejoin");
                    if (race.Lap>0 && !race.PitRequested)
                    {
                        float before=race.Fuel;
                        Check(!race.QueueFuel((RunPlan)99) && race.QueueFuel(RunPlan.Qualifying)
                            && race.QueueFuel(RunPlan.LongRun) && race.FuelTarget==1 && race.Fuel==before,
                            "revise fuel for next stop without changing current load");
                        race.RequestPit();
                    }
                    if (race.Phase=="SERVICE")
                    {
                        ++serviceTicks;
                        if(!serviced)
                        {
                            Check(speed<1.2f && race.Position==bay.Position && race.Forward==bay.Forward,"stop pose");
                            Check(race.LastService is {Reason:PitWork.Routine, FuelAfter:1}
                                && race.LastService.Duration==routine && race.ServiceRemaining==routine
                                && !race.QueueFuel(RunPlan.Push) && !race.QueueTyres(TyreCompound.Wet),
                                "work frozen during service");
                            worst=Math.Max(worst,V.Distance(previous,bay.Position));
                            serviced=true; ++stops;
                        }
                        continue;
                    }
                    if(race.Surface!=Surface.Pit) continue;
                    var contact=SurfaceMap.Project(pit,race.Position);
                    float d=contact.Distance-bay.Distance;
                    if(Math.Abs(d)>bay.Reach+6) continue;
                    Check(race.Speed<=16.7f && race.Damage==0 && V.Dot(race.Forward,bay.Forward)>.85f,"smooth pit approach");
                    float offset=contact.Offset*bay.Side;
                    if(race.PitRequested && d < 0 && offset>2 && offset<4) incoming=true;
                    if(serviced && d>0 && offset>2 && offset<4) leaving=true;
                    if(serviced && d>bay.Reach+3 && Math.Abs(offset)<.3f) { merged=true; break; }
                }
                Check(incoming && serviced && leaving && merged,"arrival, service and rejoin");
                Check(Math.Abs(serviceTicks-Math.Round(routine/Step))<=1 && race.CompletedStops==1 && race.Fuel>.995f
                    && race.Wear<.002f && !race.FlyingLap && race.TyreReadiness=="Preparing tyres",
                    "fresh set, load, clear timing and prepare after release");
                race.ResetCar();
                Check(race.Position==bay.Position && race.Forward==bay.Forward,"reset in bay");
            }
        }
        Console.WriteLine($"{stops} bay stops and rejoins, maximum final alignment {worst:F3} m");
        if(worst>.16f) throw new Exception("Jump at garage apron");
    }
}

namespace TrackLab
{
    public sealed partial class HotLap
    {
        internal void SetPitApproach(V position,V forward,float speed,bool flying=false)
        {
            _state=State.Running;
            Sector=3;
            FlyingLap=flying;
            SetPitPosition(position,forward,speed);
        }
        internal void SetPitPosition(V position,V forward,float speed)
        {
            Position=position;
            Forward=forward;
            _velocity=speed;
            RefreshContacts();
        }
    }
}
