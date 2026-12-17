using TrackLab;

static class PracticeChecks
{
    const float Step = 1f / 120;

    static void Check(bool success, string scenario)
    {
        if (!success) throw new Exception($"Practice: {scenario}");
    }

    static void Complete(CornerPractice drill, LineChoice choice)
    {
        drill.Retry(choice, false);
        for (int tick = 0; tick < 120 * 121 && !drill.Finished; tick++) drill.Step(Step, 0, 0, 0);
        Check(drill.Finished && drill.Valid && !drill.Running && drill.Time > drill.ApexTime &&
            drill.ApexTime > 0 && drill.ExitSpeed >= drill.MinSpeed && drill.MinSpeed > 0 &&
            drill.Race.Lap == 0 && drill.Race.BestLap == 0 && drill.Race.Learned == 0 &&
            drill.Race.SplitCount == 0, $"knot {drill.Knot} {choice} finish without lap records or pace learning");
    }

    public static void Matrix()
    {
        foreach (var track in Examples.All())
        {
            var layout = Geometry.Build(track);
            var line = new RaceLine(track, layout);
            int count = 0;
            for (int i = 0; i < track.Points.Count; i++)
            {
                if (!CornerPractice.CanStart(layout, i)) continue;
                foreach (var car in Enum.GetValues<CarClass>())
                {
                    var d = new CornerPractice(track, layout, line, car, i);
                    Complete(d, LineChoice.Reference);
                    ++count;
                    float speed = d.EntrySpeed;
                    foreach (var choice in Enum.GetValues<LineChoice>())
                    {
                        if(choice==LineChoice.Reference || choice==LineChoice.Kerb && !d.HasInsideKerb) continue;
                        Complete(d, choice);
                        ++count;
                        Check(d.EntrySpeed == speed, $"{track.Name} {i} {car} {choice} matched approach");
                    }
                }
            }
            Console.WriteLine($"{track.Name}: {count} completed corner trials on all classes.");
        }
    }

    public static void Run()
    {
        CornerExperimentChecks.Run();
        var track = Examples.All().Single(t => t.Name == "Circuit Zolder");
        var layout = Geometry.Build(track);
        var line = new RaceLine(track, layout);
        const CarClass car = CarClass.GT;
        Check(CornerPractice.VLineCandidate(layout,0) && !CornerPractice.VLineCandidate(layout,5) &&
            !CornerPractice.VLineCandidate(layout,3) && !CornerPractice.VLineCandidate(layout,-1),
            "V-line needs a tight corner opening into a long straight");
        var deep = new CornerPractice(track,layout,line,car,0);
        Complete(deep,LineChoice.Reference);
        float normalApex=deep.ApexSpeed, normalExit=deep.ExitSpeed;
        var legacy=deep.ExportEvidence();
        Complete(deep,LineChoice.VLine);
        Check(deep.ApexSpeed<normalApex && deep.ExitSpeed>normalExit && deep.Delta<-.04f &&
            deep.LearnedLine==LineChoice.Reference,"V-line trades apex speed for a quicker run to the next braking zone");
        Complete(deep,LineChoice.VLine);
        Check(deep.LearnedLine==LineChoice.VLine,"repeatable V-line gain");
        var saved=deep.ExportEvidence();
        deep.LoadEvidence(legacy);
        Check(deep.HasReference && deep.LearnedLine==LineChoice.Reference,"old practice evidence remains usable");
        deep.LoadEvidence(saved);
        Check(deep.LearnedLine==LineChoice.VLine && (int)LineChoice.Compromise==3,"V-line evidence roundtrip");
        Console.WriteLine($"Zolder GT V-line apex {normalApex*3.6f:F1} → {deep.ApexSpeed*3.6f:F1}, " +
            $"exit {normalExit*3.6f:F1} → {deep.ExitSpeed*3.6f:F1} km/h, delta {deep.Delta:F3}s.");
        var race = new HotLap(track, layout, line, car, RunPlan.Push);
        var original = line.Positions.ToArray();
        // Kleine Chicane. The second apex and following acceleration change the verdict.
        var drill = new CornerPractice(track, layout, line, car, 5);
        Complete(drill, LineChoice.Reference);
        float entry = drill.EntrySpeed, apex = drill.ApexSpeed, first = drill.ApexTime, exit = drill.ExitSpeed;
        Complete(drill, LineChoice.Compromise);
        Check(drill.EntrySpeed == entry && drill.ApexSpeed < apex && drill.ApexTime > first &&
            drill.ExitSpeed > exit && drill.Delta < -.04f, "slower first turn, quicker by the next braking zone");
        Check(drill.LearnedLine == LineChoice.Reference, "one improvement is not enough");
        Complete(drill, LineChoice.Compromise);
        Check(drill.LearnedLine == LineChoice.Compromise, "repeatably better exit");
        // More downforce changes the trade-off at the same chicane.
        // A better exit alone cannot justify a slower overall section.
        var formula = new CornerPractice(track, layout, line, CarClass.Formula, 5);
        Complete(formula, LineChoice.Reference);
        float referenceExit = formula.ExitSpeed;
        Complete(formula, LineChoice.Compromise);
        Complete(formula, LineChoice.Compromise);
        Check(formula.ExitSpeed > referenceExit && formula.Delta > 0 &&
            formula.LearnedLine == LineChoice.Reference, "Formula keeps the faster reference through the chicane");
        Console.WriteLine($"Zolder, Kleine Chicane, {car}, apex {apex * 3.6f:F1} → {drill.ApexSpeed * 3.6f:F1} km/h, " +
            $"exit {exit * 3.6f:F1} → {drill.ExitSpeed * 3.6f:F1} km/h, delta {drill.Delta:F3}s.");
        var copy = new CornerPractice(track, layout, line, car, 5);
        copy.LoadEvidence(drill.ExportEvidence());
        Check(copy.LearnedLine == LineChoice.Compromise && race.UseLine(5, copy.LearnedLine) &&
            race.PlannedTrajectory().Line.SequenceEqual(drill.Path), "carry the proven line to a normal race");
        Check(race.UseLine(5, LineChoice.Reference) && !race.UseLine(5, (LineChoice)99) &&
            !race.PlannedTrajectory().Line.SequenceEqual(drill.Path) && original.SequenceEqual(line.Positions),
            "revert without changing the layout or the editor line");
        var loser = new CornerPractice(track, layout, line, car, 9);
        loser.LoadEvidence(drill.ExportEvidence());
        Check(!loser.HasReference, "ignore evidence from another sequence");
        Complete(loser, LineChoice.Reference);
        foreach (var choice in new[] { LineChoice.WideEntry, LineChoice.LateApex, LineChoice.Compromise })
        {
            Complete(loser, choice);
            Complete(loser, choice);
            Check(loser.Delta > 0 && loser.LearnedLine == LineChoice.Reference, "reference wins at Villeneuve");
        }
        var records = drill.ExportEvidence();
        Check(CornerPractice.Winner(5, [records[0], records[1] with { EntrySpeed = entry + 5 }]) == LineChoice.Reference &&
              CornerPractice.Winner(5, [records[0], records[1] with { BestTime = float.NaN }]) == LineChoice.Reference,
              "mismatched and non-finite times cannot be learned");
        drill.Retry(LineChoice.WideEntry, true);
        Check(drill.Race.AutoDrive && !drill.Running, "AI rolls the car into position");
        for (int tick = 0; tick < 120 * 15 && !drill.Running; ++tick) drill.Step(Step, 1, 0, 1);
        Check(drill.Running && !drill.Race.AutoDrive && drill.EntrySpeed == entry, "manual handoff at entry");
        for (int tick = 0; tick < 120 * 20 && !drill.Finished; ++tick) drill.Step(Step, 1, 1, 0);
        Check(drill.Finished && !drill.Valid && records.SequenceEqual(drill.ExportEvidence()), "off-track attempt rejected");
        drill.Retry(LineChoice.Compromise, false);
        drill.Race.AutoDrive = false;
        drill.Step(Step, 0, 0, 0);
        Check(!drill.Valid && drill.Finished && records.SequenceEqual(drill.ExportEvidence()), "interrupted run rejected");

        // Roll through the final and first knots of a short loop. Put the
        // stripe between the apexes and require an actual wrapped gate crossing.
        var shortTrack = new Circuit
        {
            Closed = true, Width = 12,
            Points = [new(0, 0, 18), new(130, 0, 22), new(130, 110, 22), new(-70, 110, 22), new(-70, -35, 18)]
        };
        var shape = Geometry.Build(shortTrack);
        Check(CornerPractice.InsideKerb(shape,1)!=0,"custom painted apex");
        var weather=new HotLap(shortTrack,shape,new RaceLine(shortTrack,shape),CarClass.Formula,RunPlan.Push);
        var dry=weather.PlannedTrajectory();
        Check(weather.UseLine(1,LineChoice.Kerb) && !weather.PlannedTrajectory().Line.SequenceEqual(dry.Line),
            "custom circuit kerb choice took effect");
        weather.SetRain(.25f);
        Check(!weather.UseLine(1,LineChoice.Kerb) && weather.PlannedTrajectory().Line.SequenceEqual(dry.Line),
            "rain cleared the dry clip before water accumulated");
        weather.SetRain(0,1);
        Check(!weather.UseLine(1,LineChoice.Kerb),"changing conditions recalled dry clip");
        var wet=new HotLap(track,layout,line,CarClass.Formula,RunPlan.Push);
        Check(wet.UseLine(4,LineChoice.Kerb) && wet.ConfigureTyres(TyreCompound.Wet,1) &&
            !wet.UseLine(4,LineChoice.Kerb) && !wet.SnapshotForTrials().Choices.ContainsKey(4),
            "wet setup inherited a dry clip");
        var plain=shortTrack.Copy();
        plain.AutoKerbs=false;
        Check(CornerPractice.InsideKerb(Geometry.Build(plain),1)==0,"unpainted custom corner");
        var seam = new Layout { Road = shape.Road, Radii = shape.Radii, TurnNumbers=shape.TurnNumbers, StartDistance = shape.Length - 12 };
        var test = new CornerPractice(shortTrack, seam, new RaceLine(shortTrack, seam), CarClass.GT, 4);
        float begin = test.Race.Progress;
        Complete(test, LineChoice.Compromise);
        Check(test.Race.Progress < begin && test.Race.LastLap == 0, "wrapped approach across the lap seam");

        // Confirm that repeated coaching affects only the selected approach.
        var learner = new HotLap(track, layout, line, CarClass.GT, RunPlan.Push);
        Check(learner.SetPaceOrder(PaceOrder.Push), "push order");
        learner.CoachCorner(5);
        bool active = false;
        for (int i = 0; i < 120 * 200; ++i)
        {
            learner.Step(Step, 0, 0, 0);
            if (learner.CoachingActive) active = true;
            else if (active) break;
        }
        Check(active && !learner.CoachingActive && learner.Order == PaceOrder.Push, "local coaching preserves pace order");
        float confidence = learner.Learned;
        learner.ReportCoaching(5, true);
        float raised = learner.Learned;
        learner.ReportCoaching(5, true);
        Check(raised > confidence && learner.Learned == raised, "credit an improvement only once");
        learner.CoachCorner(5);
        learner.ReportCoaching(5, false);
        Check(learner.CoachedKnot == -1 && learner.Learned < raised, "revert after a regression");
    }
}
