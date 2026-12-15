using TrackLab;
using V = System.Numerics.Vector2;

static class PitChecks
{
    const float Step = 1f/120;
    public static void Run()
    {
        float worst=0;
        int stops=0;
        foreach (var track in Examples.All())
        {
            var layout = Geometry.Build(track);
            var line = new RaceLine(track,layout);
            var pit=layout.Pit;
            var bay=PitBay.For(layout);
            if (bay.Offset<5 || V.Distance(bay.Position,bay.Point(pit,bay.Distance))>.001f)
                throw new Exception($"Missing pit bay at {track.Name}: {bay}");
            foreach (var type in Enum.GetValues<CarClass>())
            {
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
                            Check(race.LastService is {Reason:PitWork.Routine, Duration:4, FuelAfter:1}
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
                Check(Math.Abs(serviceTicks*Step-4)<=Step && race.CompletedStops==1 && race.Fuel>.995f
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
