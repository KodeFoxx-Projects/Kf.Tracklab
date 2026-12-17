using System.Text.Json;
using System.Security.Cryptography;
using TrackLab;

static class GhostChecks
{
    static void Check(bool success, string scenario)
    {
        if (!success) throw new Exception($"Ghost: {scenario}");
    }

    public static void Run()
    {
        var old = JsonSerializer.Deserialize<LapRecords>("""{"Best":[82,28,30,24],"Learned":[0,1]}""")!;
        Check(old.Prepare() && old.ByOwner![0][0] == 82 && old.ByOwner[2][0] == 0, "0.1 times stay unclassified");
        Check(!old.Record(2, false, 70, [10, 30, 30]) && old.ByOwner![2][0] == 0, "invalid laps are excluded");
        Check(old.Record(1, true, 80, [25, 30, 25]) && old.Record(2, true, 85, [30, 32, 23]) &&
              old.Record(1 | 2, true, 83, [27, 32, 24]), "distinct AI, manual and assisted times");
        Check(!old.Record(2, true, 86, [30, 35, 21]) && old.ByOwner![2][0] == 85 &&
              old.ByOwner[2][3] == 21 && old.ByOwner[3][0] == 83 && old.ByOwner[1][0] == 80, "sector-only improvement");
        var track = Examples.All().Single(t => t.Name == "Silver Basin");
        var layout = Geometry.Build(track);
        string key = LapRecords.Key(track, layout, CarClass.Formula);
        // Recreate the 0.1 point shape independently. Optional zero roll
        // must not change a pre-existing filename or erase a ghost.
        var points = track.Points.Select(k => new { k.X,k.Y,k.Radius,k.Kerb,k.Elevation });
        var oldBytes = JsonSerializer.SerializeToUtf8Bytes(new { version=1, track.Width, Points=points,
            track.Forest,track.AutoKerbs,layout.PitSide,layout.PitSegment,carClass=CarClass.Formula });
        Check(key==Convert.ToHexString(SHA256.HashData(oldBytes)),"flat record identity stays compatible");
        var banked = track.Copy();
        banked.Points[1] = banked.Points[1] with { Banking=-8 };
        Check(key!=LapRecords.Key(banked,Geometry.Build(banked),CarClass.Formula),"new records for banked corners");
        track.Name += " copy";
        Check(key == LapRecords.Key(track, layout, CarClass.Formula) && key != LapRecords.Key(track, layout, CarClass.GT),
            "rename keeps the ghost, class change does not");
        var edit = track.Copy();
        edit.Points[1] = edit.Points[1] with { Elevation = 3 };
        Check(key != LapRecords.Key(edit, Geometry.Build(edit), CarClass.Formula), "a geometry edit starts a new record");

        var line = new RaceLine(track, layout);
        var race = new HotLap(track, layout, line, CarClass.Formula, RunPlan.Push);
        const float dt = 1f / 120;
        var clean = new GhostRecorder();
        var assisted = new GhostRecorder();
        var automatic = new GhostRecorder();
        // Replay the same deterministic physics stream as three ownership
        // fixtures. Only the recorder sees a different driver on each step.
        for (int tick = 0; tick < 120 * 250 && race.Lap < 3; ++tick)
        {
            race.Step(dt, 0, 0, 0);
            automatic.Step(race, layout.Length, dt);
            race.AutoDrive = race.Sector == 2;
            assisted.Step(race, layout.Length, dt);
            race.AutoDrive = false;
            clean.Step(race, layout.Length, dt);
            race.AutoDrive = true;
        }
        Check(race.LastCrossingTimed && clean.Candidate != null && assisted.Candidate == null && automatic.Candidate == null,
            "only a complete manual stream yields a candidate");
        old.Ghost = clean.Candidate!.Encode();
        var reloaded = JsonSerializer.Deserialize<LapRecords>(JsonSerializer.SerializeToUtf8Bytes(old))!;
        var ghost = GhostLap.Decode(reloaded.Ghost, layout.Length, race.LastLap);
        Check(reloaded.Prepare() && ghost != null && old.Ghost.Length < 10000, "compact round trip");
        foreach (float gate in new[] { layout.Length, line.Sectors[1], 0, line.Sectors[0] })
        {
            float t = ghost!.AtDistance(gate);
            var pose = ghost.AtTime(t);
            Check(Math.Abs(pose.Metres - gate) < .002f && Math.Abs(pose.Heading.Length() - 1) < .001f, "seek across timing gates");
        }
        Check(GhostLap.Decode(old.Ghost[..^1], layout.Length, race.LastLap) == null &&
            GhostLap.Decode(old.Ghost, layout.Length, race.LastLap + 1) == null &&
            GhostLap.Decode(old.Ghost, layout.Length+100, race.LastLap)==null, "truncated and stale recordings rejected");
        var historical=new LapRecords();
        historical.Prepare();
        historical.Record(2,true,race.LastLap-.5f,[1,2,3]);
        historical.Ghost=old.Ghost[..^1];
        Check(historical.Replay(layout.Length)==null,"corruption leaves an official time without a ghost");
        historical.SaveReplay(ghost);
        Check(historical.Ghost==null && historical.Replay(layout.Length)?.Seconds==race.LastLap &&
            historical.ByOwner![2][0]<race.LastLap,"slower clean lap provides a practice reference only");
        Check(!ghost!.Append(new(float.NaN, 0, default, 0)), "reject invalid time");
        var midpoint = GhostPose.Between(new(0, 0, default, 3.1f), new(1, 1, default, -3.1f), .5f);
        Check(midpoint.Heading.X < -.99f, "heading interpolates across the angle seam");
        CheckRecordWriter();
        Console.WriteLine($"Ownership migration, handoff exclusion, ghost round trip and seeking passed ({old.Ghost.Length} bytes).");
    }

    static void CheckRecordWriter()
    {
        static LapRecords Lap(float seconds, int owner, bool recorded = false)
        {
            var data = new LapRecords { Learned = [.04f, .55f, .01f, .9f] };
            data.Prepare();
            float[] sectors = [24, 27, seconds - 51];
            data.Record(owner, true, seconds, sectors);
            data.Best = [seconds, ..sectors];
            if (recorded)
            {
                var ghost = new GhostLap();
                ghost.Append(new(0, 0, default, 0));
                ghost.Append(new(seconds, 3000, default, 0));
                data.Ghost = ghost.Encode();
            }
            return data;
        }
        var folder = Directory.CreateTempSubdirectory("tracklab-times-");
        try
        {
            string path = Path.Combine(folder.FullName, "times.json");
            var writer = new RecordWriter();
            var peer = new RecordWriter();
            var errors = new System.Collections.Concurrent.ConcurrentQueue<string>();
            void Log(string message, string kind) => errors.Enqueue(kind + " " + message);
            LapRecords Reload()
            {
                writer.Finish();
                peer.Finish();
                return RecordWriter.Read(path)!;
            }
            var lap = Lap(84, 2, true);
            var encoded = JsonSerializer.SerializeToUtf8Bytes(lap);
            using (File.Open(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            {
                writer.Queue(path, lap, Log);
                // Simulate the following lap changing every mutable field.
                lap.Best[0] = lap.ByOwner![2][0] = 62;
                lap.Learned[0] = -.12f;
                lap.Ghost![0] = 255;
                Thread.Sleep(55);
                Check(!File.Exists(path), "writer respects an in-progress transaction");
            }
            _ = Reload();
            Check(errors.IsEmpty && File.ReadAllBytes(path).SequenceEqual(encoded),
                "non-blocking private snapshot, bounded retry and unchanged JSON shape");

            var better = Lap(82, 2, true);
            better.Learned = [-.07f, .9f, .03f, .55f];
            var other = Lap(79, 1);
            other.ByOwner![1][1] = other.Best[1] = 23;
            writer.Queue(path, better, Log);
            peer.Queue(path, other, Log);
            var merged = Reload();
            Check(merged.Best[0] == 79 && merged.Best[1] == 23 && merged.ByOwner![1][0] == 79 &&
                merged.ByOwner[2][0] == 82 && merged.Learned.SequenceEqual(new[] { -.07f, .9f, .01f, .9f }),
                "concurrent owner bests, sectors and confidence pairs");
            var stale = Lap(85, 2, true);
            stale.ByOwner![2][1] = stale.Best[1] = 22;
            peer.Queue(path, stale, Log);
            writer.Queue(path, Lap(82, 2), Log);
            merged = Reload();
            Check(merged.ByOwner![2][0] == 82 && merged.ByOwner[2][1] == 22 &&
                GhostLap.Decode(merged.Ghost, 3000, 82) != null, "stale or tied autosave keeps faster manual ghost");
            writer.Queue(path, Lap(81, 2), Log);
            writer.Queue(path, Lap(83, 2, true), Log);
            merged = Reload();
            Check(merged.ByOwner![2][0] == 81 && merged.Ghost == null &&
                merged.Replay(3000)?.Seconds==82 && errors.IsEmpty,
                "faster unrecorded manual lap leaves the fastest valid practice replay");
            writer.Queue(path,Lap(80,2,true),Log);
            merged=Reload();
            Check(merged.Replay(3000)?.Seconds==80 && merged.Ghost!=null && merged.PracticeGhost==null,
                "new recorded personal best replaces the practice reference");

            using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                writer.Queue(path, Lap(78, 3), Log);
                Check(Task.Run(writer.Finish).Wait(TimeSpan.FromSeconds(5)), "locked destination must not hang shutdown");
            }
            Check(errors.TryDequeue(out var error) && error.StartsWith("error ") && Reload().Best[0] == 79,
                "persistent lock reported once and original preserved");
            writer.Queue(path, Lap(77, 3), Log);
            Check(Reload().Best[0] == 77 && errors.IsEmpty && !folder.EnumerateFiles("*.tmp").Any(),
                "writes resume after a failed transaction");

            File.WriteAllText(path, """{"Best":[75,24,26,25],"Learned":[0,1]}""");
            peer.Queue(path, Lap(80, 2, true), Log);
            merged = Reload();
            Check(merged.Best[0] == 75 && merged.ByOwner![0][0] == 75 &&
                merged.ByOwner[2][0] == 80 && errors.IsEmpty, "preserve unclassified legacy best");
        }
        finally { folder.Delete(true); }
    }
}
