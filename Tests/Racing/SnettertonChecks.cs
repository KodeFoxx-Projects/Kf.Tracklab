using TrackLab;
using V=System.Numerics.Vector2;

static class SnettertonChecks
{
    const float Step=1f/120;

    internal static void Run()
    {
        var routes=Snetterton.Create();
        Check(routes.Length==3 && routes.All(c=>c.VenueId==Snetterton.Id && c.Closed),"three closed routes");
        var stock=routes.ToDictionary(c=>c.Name,Geometry.Build);
        int stints=0,failures=0;
        foreach(var source in routes)
        {
            var template=stock[source.Name];
            int metres=source.Name switch {
                "Snetterton 300"=>4779,"Snetterton 200"=>3219,"Snetterton 100"=>1577,
                _=>throw new Exception("Unexpected layout "+source.Name)};
            Console.WriteLine(FormattableString.Invariant(
                $"{source.Name} {template.Length:F1} m delta={template.Length-metres:+0.0;-0.0;0.0} m turns={template.Corners} width={source.Width:F1} m pit={template.Pit.LastOrDefault().Distance:F1} m conflict={template.Conflict?.Kind}"));
            foreach(bool edited in new[]{false,true})
            {
                var track=source.Copy();
                // Rebuild an actual editable copy with a changed knot, leaving the shared venue and original intact.
                int k=(template.PitSegment+2)%track.Points.Count;
                if(edited)
                {
                    track.Name+=" edit";
                    track.Points[k]=track.Points[k] with{Elevation=track.Points[k].Elevation+.25f};
                }
                var layout=Geometry.Build(track);
                Check(!edited || source.Points[k]!=track.Points[k],"copy isolation");
                if(layout.Intersects || layout.Pit.Length<2)
                {
                    Console.WriteLine($"FAIL {track.Name} geometry {layout.Conflict}");
                    failures++;continue;
                }
                try
                {
                    if(!edited)
                    {
                        Check(Math.Abs(layout.Length-metres)<metres*.01f,"length differs by more than 1%");
                        CheckSharing(track,layout,stock);
                        CheckInactive(track,layout,stock);
                    }
                    CheckLayout(track,layout);
                }
                catch(Exception e) { Console.WriteLine($"FAIL {track.Name}: {e.Message}"); failures++; }
                var guide=new RaceLine(track,layout);
                foreach(var type in Enum.GetValues<CarClass>())
                foreach(float wet in new[]{0f,1f})
                {
                    try { Stint(track,layout,guide,type,wet); stints++; }
                    catch(Exception e) { Console.WriteLine($"FAIL {track.Name} {type} wet={wet}: {e.Message}"); failures++; }
                }
            }
        }
        Check(failures==0,$"{failures} failures across Snetterton, {stints} stints passed");
        Console.WriteLine($"Snetterton passed · {stints} dry/wet stints, two flying laps, service and rejoin per stint.");
    }

    static void Check(bool success,string detail)
    {
        if(!success) throw new Exception(detail);
    }

    static void CheckSharing(Circuit track,Layout layout,Dictionary<string,Layout> stock)
    {
        if(track.Name=="Snetterton 300") return;
        var full=stock["Snetterton 300"];
        bool reverse=track.Name=="Snetterton 100";
        int shared=0;
        for(float d=0;d<layout.Length;d+=10)
        {
            var sample=TrackEquipment.At(layout.Road,d);
            var projection=SurfaceMap.Project(full.Road,sample.Position);
            if(Math.Abs(projection.Offset)<1 && V.Dot(sample.Tangent,projection.Forward)*(reverse?-1:1)>.98f) shared++;
        }
        Console.WriteLine($"Shared 300 direction={(reverse?"opposite":"same")} close samples {shared} at 10 m spacing");
        Check(shared>10,"expected common tarmac or direction");
        if(!reverse) return;
        int right=0,left=0;
        // Palmer, Firmans, Oggies, Hamilton and Agostini. Each tight
        // change of heading may use two control points in the editor.
        foreach(var group in new int[][] { [1], [2,3], [4,5], [6], [7,0] })
        {
            int sign=0;
            foreach(var i in group)
            {
                var here=track.Points[i].Position;
                var approaching=here-track.Points[(i+track.Points.Count-1)%track.Points.Count].Position;
                var leaving=track.Points[(i+1)%track.Points.Count].Position-here;
                int bend=Math.Sign(V.Dot(SurfaceMap.Right(approaching),leaving));
                Check(bend!=0 && (sign==0 || sign==bend),"split bend changed direction");
                sign=bend;
            }
            if(sign>0) right++; else left++;
        }
        Check(right==4 && left==1,$"100 bends {right}R/{left}L");
    }

    // Sample the remote part of every inactive route. Even a forged jump
    // back to the last gate must leave the crossing without lap credit.
    static void CheckInactive(Circuit track,Layout layout,Dictionary<string,Layout> stock)
    {
        var line=new RaceLine(track,layout);
        foreach(var (name,other) in stock)
        {
            if(name==track.Name) continue;
            var remote=other.Road.Where((_,i)=>i%5==0).MaxBy(s=>Math.Abs(SurfaceMap.Project(layout.Road,s.Position).Offset));
            var race=new HotLap(track,layout,line,CarClass.GT,RunPlan.Push) {AutoDrive=false};
            race.SetPitApproach(remote.Position,remote.Tangent,4,true);
            race.Step(Step,0,0,0);
            Check(!race.WithinTrackLimits && !race.LapValid && race.BestLap==0,$"inactive {name} has no credit");
            int lap=race.Lap;
            var before=TrackEquipment.At(layout.Road,layout.StartDistance-1);
            race.SetPitApproach(before.Position,before.Tangent,10,true);
            for(int i=0;i<60 && race.Lap==lap;i++) race.Step(Step,0,0,0);
            Check(race.Lap>lap && !race.LastCrossingTimed && race.BestLap==0,$"shortcut from {name}");
        }
    }

    static void CheckLayout(Circuit track,Layout layout)
    {
        var map=RecoveryPathChecks.CheckVenue(track,layout);
        var surface=new SurfaceMap(track,layout);
        Check(map.PitWalls.Length==3 && surface.At(surface.Bay.Position)==Surface.Pit,"pit entry and protection");
        var first=map.PitWalls[0];
        var last=map.PitWalls[^1];
        V midpoint=(first.A+last.B)*.5f,axis=layout.Pit[0].Tangent;
        int maximum=Math.Min(18,(int)(layout.Pit[^1].Distance*.46f/12));
        Check(map.ProtectedBays>=1 && map.ProtectedBays<=maximum &&
            Math.Abs(V.Distance(first.A,last.B)-(map.ProtectedBays*12+16))<.01f &&
            map.Fits(midpoint,axis,map.ProtectedBays*12+16,.7f),"protected bay span");
        if(Snetterton.IsInfield(track))
            Check(map.ProtectedBays<maximum && !map.Fits(midpoint,axis,(map.ProtectedBays+1)*12+16,.7f),
                "shorter protected wall required at the 100 merge");
        int faces=0;
        foreach(var path in new[]{layout.Road,layout.Pit})
        for(int i=0;i<path.Length-1;i++)
        {
            Check(!surface.Barriers.Sweep(path[i].Position,path[i+1].Position,2.4f,out _),
                $"barrier across {(path==layout.Pit?"pit":"road")} at {path[i].Distance:F1} m");
            if(path==layout.Pit) continue;
            for(int side=-1;side<=1;side+=2)
            {
                var face=map.Face(i,side);
                if(face.Material==BarrierMaterial.Open) continue;
                V centre=(face.A+face.B)*.5f, normal=V.Normalize(SurfaceMap.Right(face.B-face.A));
                if(!surface.Barriers.Sweep(centre-normal*.32f,centre+normal*.32f,.08f,out var hit)
                    || V.Distance(hit.Point,centre)>.012f || hit.Material!=face.Material)
                    throw new Exception($"barrier mismatch at {path[i].Distance:F1} m");
                faces++;
            }
        }
        Check(faces>0,"missing barriers");
        Console.WriteLine($"{track.Name} protected bays {map.ProtectedBays} barrier faces {faces} road+pit spans {layout.Road.Length+layout.Pit.Length-2}");
    }

    static void Stint(Circuit track,Layout layout,RaceLine guide,CarClass type,float wet)
    {
        var set=wet>0?TyreCompound.Wet:TyreOptions.Default(type);
        Check(Vehicle.CanLaunch(layout,type,RunPlan.Push,set,wet),"launch");
        var race=new HotLap(track,layout,guide,type,RunPlan.Push);
        Check(race.ConfigureTyres(set,wet) && race.Compound==set && race.Position==race.Bay.Position,"initial setup");
        var setup=race.SnapshotForHardPush();
        int laps=0,errors=0;
        float peak=0,first=0,second=0;
        bool arrival=false,service=false;
        for(int tick=0;tick<120*1200;tick++)
        {
            int before=race.Lap;
            race.Step(Step,0,0,0);
            errors=Math.Max(errors,race.DriverMistakes);
            peak=Math.Max(peak,Math.Abs(race.DriverError));
            if(!race.AutoDrive || race.ImpactCount!=0 || race.Damage!=0 || race.Surface is Surface.Grass or Surface.Gravel ||
                laps<2 && (!race.LapValid || race.PitRequested || race.FlyingLap && !race.WithinTrackLimits))
                throw new Exception($"lap={race.Lap} at {race.Progress:F1} m {race.Phase} {race.Surface} valid={race.LapValid} impacts={race.ImpactCount} pit={race.PitRequested}");
            if(before!=race.Lap && race.LastCrossingFlying && laps<2)
            {
                Check(race.LastCrossingTimed && race.LastLap>0 && race.LastSectors.All(v=>v>0) &&
                    Math.Abs(race.LastSectors.Sum()-race.LastLap)<.002f,"timing and sectors");
                if(++laps==1) first=race.LastLap;
                else {second=race.LastLap;race.RequestPit();}
            }
            if(laps<2) continue;
            arrival|=race.ArrivingAtPit;
            if(race.Phase=="SERVICE")
            {
                service=true;
                Check(race.Position==race.Bay.Position && race.Speed==0,"stationary service");
            }
            if(!service || race.CompletedStops==0 || race.Surface!=Surface.Asphalt) continue;
            Check(float.IsFinite(peak),"non-finite AI correction");
            Check(arrival && race.CompletedStops==1 && race.Compound==set && race.BestLap==Math.Min(first,second),"service and rejoin");
            var pair=HardPush.RunPair(track,layout,guide,setup with{Automatic=true},default,new());
            Check(pair.Clean && pair.First==first && pair.Second==second,$"private pair {pair.First:F3}/{pair.Second:F3} vs {first:F3}/{second:F3}");
            Console.WriteLine(FormattableString.Invariant($"{track.Name} {type} {set} pair={first:F3}/{second:F3} errors={errors} peak={peak:F3}m"));
            return;
        }
        throw new Exception($"timeout lap={race.Lap} at {race.Progress:F1} m {race.Phase}");
    }
}
