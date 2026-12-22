using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace TrackLab;

public partial class TrackAudio
{
    internal void VerifyTakeCycles(Action<bool,string> check)
    {
        takeCycles.Clear();
        var seen=new HashSet<string>();
        foreach(var (cue,captions) in dialogue!)
        {
            var expected=Enumerable.Range(0,captions.Length).ToDictionary(i=>TakeId(cue,i),i=>captions[i]);
            string previous="";
            for(int cycle=0;cycle<10;cycle++)
            {
                seen.Clear();
                for(int i=0;i<captions.Length;i++)
                {
                    var (key,caption)=ChooseDialogue(cue);
                    check(key!=previous && seen.Add(key),"repeated take "+key);
                    previous=key;
                    check(expected.TryGetValue(key,out var expectedCaption) && caption==expectedCaption,"take and caption "+key);
                }
            }
        }
        string lastSection="";
        for(int i=0;i<30;i++)
        {
            if(i%3==0) seen.Clear();
            var (key,caption)=ChooseDialogue("linkgain",linked:true);
            check(key!=lastSection && seen.Add(key) && !caption.Contains("both"),"linked section take "+key);
            lastSection=key;
        }
        GD.Print($"Radio variation · ten full cycles per cue across {dialogue.Count} cues");
    }
}

public partial class Studio
{
    async Task VerifyEngineer()
    {
        if(!isolated) throw new InvalidOperationException("Use an isolated test profile");
        void Check(bool success,string label)
        {
            if(!success) throw new InvalidOperationException("Pit wall · "+label+" · "+DrivingContext());
        }
        var history=telemetry??throw new InvalidOperationException("Engineer probe needs telemetry");
        async Task DriveUntil(Func<bool> done,int frames=3600)
        {
            // This probe simulates entire stints in seconds. A queued read lets
            // the SQLite writer catch up without advancing the simulation.
            int checkpoint=runTick;
            for(int i=0;i<frames && !done();i++)
            {
                TickSession(.1);
                if(runTick-checkpoint<120*120) continue;
                var runs=await history.Runs();
                Check(history.Available && runs.Any(r=>r.Id==runId),"telemetry drain");
                checkpoint=runTick;
            }
            Check(done(),"timed out");
        }
        async Task CheckRecording(string id,int ticks)
        {
            var runs=await history.Runs();
            Check(history.Available && runs.Any(r=>r.Id==id),"coaching run saved");
            var samples=(await history.Load(runs.Single(r=>r.Id==id))).Samples;
            int expected=ticks/12;
            Check(expected>0 && samples.Length==expected && samples[^1].Tick==expected*12,
                $"{carClass} telemetry saved {samples.Length} of {expected} samples");
            GD.Print($"{carClass} coaching telemetry passed · {expected} samples");
        }
        async Task CheckCoaching()
        {
            await DriveUntil(()=>race.Lap>=8,24000);
            GD.Print($"{track.Name} {carClass} {race.Compound} · coach attempts={coachingAttempts} comparisons={coachingReviews} kept={coachingWins}");
            Check(coachingAttempts>0 && coachingReviews>0 && race.Order==PaceOrder.Push,"natural corner coaching");
        }
        Switch(examples.Single(t=>t.Name=="Circuit Zolder").Copy());
        carClass=CarClass.Formula; autopilot=true; program=RunPlan.Push;
        mechanicalTrouble=true; muted=true;
        StartSession();
        Radio("","go");
        RadioFrame(2);
        Check(activeCue=="readback","pit release waits for driver readback");
        RadioFrame(2);
        Check(activeCue=="" && transmission=="" && radioQueue.Single().Cue=="go","quiet beat before pit release");
        RadioFrame(.34f);
        Check(activeCue=="go" && speaker=="PIT WALL","pit release follows opening exchange");
        ResetRadio();
        float startFuel=race.Fuel;
        planType=0; planLaps=2; ScheduleStint();
        Check(race.Order==PaceOrder.Qualifying && race.QualifyingQueued && remainingLaps==2,"preparation");
        Check(race.Compound==TyreCompound.Soft,"qualifying set in the box");
        Check(radioQueue.Any(c=>c.Cue=="stintlaps" && c.Reading=="2"),"spoken count");
        planType=1; planLaps=3; ScheduleStint();
        Check(remainingLaps==3 && race.Order==PaceOrder.Push && race.Fuel==startFuel,"live revision preserves fuel");
        SwitchDriver(); TickSession(.1);
        Check(remainingLaps==0 && !race.AutoDrive && race.Order==PaceOrder.Plan,"manual cancels schedule");
        Check(radioQueue.All(c=>!c.Driver) && speaker!="DRIVER","handoff clears queued replies");
        ResetRadio();
        RadioCheck();
        Radio("","go");
        RadioFrame(2);
        Check(activeCue=="" && radioQueue.Single().Cue=="go","manual pit release waits without a driver reply");
        Radio("","red",priority:3);
        Check(activeCue=="red" && radioQueue.Count==0,"urgent call supersedes delayed release");
        ResetRadio();
        Radio("","linecoach"); Radio("","linecopy",true,3);
        Check(activeCue=="linecoach" && speaker=="PIT WALL" && radioQueue.Count==0,"manual receives advice without a reply");
        ResetRadio();
        Radio("","startlap");
        Check(activeCue!="startlap","no start call while preparing");
        int first=Array.IndexOf(layout.TurnNumbers,layout.Corners),last=Array.IndexOf(layout.TurnNumbers,1);
        var link=new LinkedResult(first,last,35,5,.31f,.18f);
        LessonRadio(first,"linesaved");
        LinkedLessonRadio(first,link);
        LinkedLessonRadio(last,link with {ReplayGain=0});
        Check(lessonCue=="linesaved" && lessonSection=="","no early or unverified section praise");
        LinkedLessonRadio(last,link);
        Check(lessonCue=="linkgain" && lessonTurn==0 && lessonSection==$"T{layout.Corners}–T1",
            "one verified section with real turn numbers across the stripe");
        RadioFrame(9);
        Check(lessonExpiry==0,"stale praise expires");
        foreach(var cue in new[]{"linesaved","linegain","lineadopt"})
        {
            var phrases=new HashSet<string>();
            for(int i=0;i<4;i++)
            {
                ResetRadio();
                Radio("",cue,turn:9);
                Check(transmission.StartsWith("Turn 9 · ",StringComparison.Ordinal) && phrases.Add(transmission),
                    "post-exit feedback uses a neutral turn prefix and distinct takes for "+cue);
            }
        }
        ResetRadio();
        var group=CornerGroups.Find(layout).First();
        int start=group[0];
        int savedTick=nextTechniqueTick;
        ApproachAdvice(apexDistance[start]-100,19);
        Check(activeCue=="compromise" && activeSection==LinkedSection.TurnLabel(layout,start,group[^1]) &&
            transmission.Contains($" {layout.TurnNumber(start)} · ") && radioQueue.Count==0 &&
            techniqueNote.StartsWith(activeSection) && !techniqueNote.Contains("gained"),
            "connected approach names the first turn and shows the range without claiming a gain");
        Radio("","red",priority:3);
        Check(activeCue=="red" && activeSection=="","urgent call clears the linked header");
        ResetRadio();
        discussed.Clear();
        nextTechniqueTick=savedTick;
        techniqueNote="";
        var quick=new CornerPass(2.8f,30,39,new float[21],Enumerable.Repeat(35f,21).ToArray());
        var slow=quick with { Seconds=3,Exit=35 };
        var measured=new CornerLesson(Reference:quick,ManualBest:slow);
        var lesson=new CornerLesson(Reference:slow,Human:quick,Active:true);
        var linked=lesson with {Linked=link,Human=slow,Reference=quick};
        var earned=AdviceFor(linked,false,false,false,false);
        Check(earned.cue=="pastdrive" && earned.evidence.Contains("0.310") && earned.evidence.Contains("0.180") &&
            AdviceFor(linked,true,false,false,false).cue=="sendline",
            "verified approach cites the full human and AI gains despite a slower apex");
        Check(AdviceFor(measured,false,false,false,false).cue=="aiexit" &&
            AdviceFor(measured with {Simulated=true},false,false,false,false).cue=="" &&
            AdviceFor(lesson,true,false,false,false).cue=="sendexit" &&
            AdviceFor(lesson,false,false,false,false).cue=="pastexit" &&
            AdviceFor(null,false,false,true,false).cue=="vline" &&
            AdviceFor(null,true,true,true,false).cue=="vproved","match instruction to actual source");
        ResetRadio();
        discussed[(8,false)]=2;
        Check(!NewAdvice(8,false,2) && NewAdvice(8,true,2) && NewAdvice(8,false,3),
            "advice follows the driver and improves with new evidence");
        discussed.Clear();
        Radio("","aiexit",turn:9);
        Check(speaker=="PIT WALL" && transmission.Contains("9 · ") && radioQueue.Count==0,
            "numbered coaching call without driver reply");
        ReadClock("sector1",20,false);
        Check(activeCue=="aiexit" && radioQueue.Single().Cue=="sector1","routine split waits for technique");
        Radio("","red",priority:3);
        Check(activeCue=="red" && radioQueue.Count==0,"safety preempts technique");
        for(int i=0;i<RadioNames.Length;i++)
        {
            using var call=sound.RenderSpeech("turnname 9 vline",i);
            Check(call.GetLength() is >1 and <8,"number and technique audio");
            foreach(var cue in new[]{"raineasing","rainreturn","dryingline","standingwater","drysurface",
                "rainsoon","stormsoon","boxwet","boxinter","boxdry","linesaved","linegain","linkgain","lineadopt",
                "turnname 2 compromise","turnname 2 pastdrive","turnname 2 sendline"})
            {
                using var weather=sound.RenderSpeech(cue,i);
                Check(weather.GetLength()>.5,"engineer audio "+RadioNames[i]+" "+cue);
            }
        }
        sound.VerifyTakeCycles(Check);
        GD.Print("Measured AI and human lessons, V-line and weather radio and six speaker banks passed");
        if(DisplayServer.GetName()!="headless")
        {
            using var preview=sound.RenderSpeech("turnname 3 pastexit turnname 9 aiexit turnname 1 vline",2);
            Check(preview.SaveToWav(ProbePath("Builds/Technique-preview.wav"))==Error.Ok,"voice preview");
        }
        ResetRadio();
        SwitchDriver();
        ResetRadio();
        Radio("","fuelask",true,2); Radio("","fuelbox",priority:2); Radio("","copy",true,2);
        Check(speaker=="DRIVER" && radioQueue.Count==2,"AI conversation resumed");
        SwitchDriver();
        Check(speaker=="PIT WALL" && activeCue=="fuelbox" && radioQueue.Count==0,"mid-reply takeover preserves engineer");
        SwitchDriver();
        ResetRadio();
        GD.Print("Manual radio handoff and engineer-only advice passed");
        GiveOrder(PaceOrder.Push);
        await CheckCoaching();
        GiveOrder(PaceOrder.Conserve);
        Check(challenge==null && race.CoachedKnot<0 && !radioQueue.Any(c=>c.Cue=="softpush"),"release advice");
        multiplier=8;
        await DriveUntil(()=>race.Progress>layout.Length-80);
        float currentFuel=race.Fuel;
        PickStopFuel(RunPlan.LongRun);
        Check(race.FuelTarget==1 && race.Fuel==currentFuel,"fuel changed only for next stop");
        PickStopTyres(TyreCompound.Hard);
        Check(race.NextCompound==TyreCompound.Hard && race.Compound!=TyreCompound.Hard,"no hot-swap");
        planType=0; planLaps=1; ScheduleStint();
        int lap=race.Lap;
        Check(preparingLap && race.Order==PaceOrder.Conserve,"prepare from mid lap");
        await DriveUntil(()=>race.Lap>lap);
        Check(remainingLaps==1 && race.Order==PaceOrder.Qualifying,"partial lap excluded");
        float board=(layout.StartDistance+(guide!.Sectors[1]+layout.Length)*.5f)%layout.Length;
        ResetRadio(); ReadClock("firsttime",90,true,2);
        race.ReportDebris(4,board); TickSession(.1);
        Check(interruptedLap && race.Sector==1 && race.YellowSector==3 && activeCue=="yellow3",
            "sector of marker preempts time, independent of the current driver sector");
        await DriveUntil(()=>race.DebrisSeconds==0,10);
        Check(pendingMarshal=="clearagain" && !underCaution,"release survives a busy channel");
        await DriveUntil(()=>activeCue=="clearagain",30);
        await DriveUntil(()=>activeCue!="clearagain",30);
        Check(pendingMarshal=="" && !radioQueue.Any(call=>call.Cue=="clearagain"),"single all-clear");
        await DriveUntil(()=>race.Lap>lap+1);
        Check(remainingLaps==1,"interrupted lap excluded");
        await DriveUntil(()=>race.Phase=="SERVICE");
        Check(remainingLaps==0 && race.BestLap>0 && race.LastService.FuelAfter==1 &&
            race.LastService.Duration==PitService.RoutineSeconds(carClass),"full attempt then box");
        await DriveUntil(()=>race.Phase!="SERVICE");
        Check(race.Order==PaceOrder.Plan && race.Wear<.01f && race.Fuel>=.995f && notedStops==1,"pit service");
        Check(race.Compound==TyreCompound.Hard,"explicit choice respected at service");
        Check(ServiceReason(.1f,.9f,.75f)=="fuel" && ServiceReason(.5f,.8f,.8f)=="wear" &&
            ServiceReason(.5f,.6f,.81f)=="grip" && ServiceReason(.5f,.05f,.82f)==null,"fuel, wear and grip priorities");
        ResetRadio(); ReadClock("firsttime",90,true,2); Radio("","fuelask",true,2); Radio("","fuelbox",priority:2);
        Check(speaker=="DRIVER" && radioQueue.Single().Cue=="fuelbox","service request preempts time");
        Radio("","red",priority:3);
        Check(speaker=="PIT WALL" && radioQueue.Count==0 && messagePriority==3,"red preempts service");
        multiplier=1;
        await DriveUntil(()=>race.LapTime>1 && race.Speed<50 && Math.Abs(race.LateralG)<1 && race.Slip<.4f);
        race.AddKerbStress(2,1);
        TickSession(.1);
        Check(race.KerbFailure && !race.NeedsRecovery && race.SuspensionWheel==1 && race.PitRequested,"driveable fault");
        ParkCar();
        Check(race.ParkedByEngineer && race.NeedsRecovery && messagePriority==3,"park request");
        Check(FlagInstruction(TrackFlag.Red)=="Stop safely and wait for recovery",
            "terminal red flag tells the driver to stop on either HUD");
        previewTime=1;
        Check(FlagInstruction(TrackFlag.Red)==Signals[(int)TrackFlag.Red].Instruction,
            "flag guide retains the standard red flag instruction");
        previewTime=0;
        await DriveUntil(()=>inRecovery,100);
        await DriveUntil(()=>backInPit,160);
        var (formulaId,formulaTicks)=(runId,runTick);
        RaceInput(new InputEventKey{Keycode=Key.Enter});
        Check(!inRecovery && race.Damage==0 && !race.KerbFailure && race.SuspensionWheel<0,"recovery restart");
        EndSession();
        await CheckRecording(formulaId,formulaTicks);
        foreach(var type in new[]{CarClass.GT,CarClass.Truck})
        {
            carClass=type; autopilot=true;
            StartSession();
            GiveOrder(PaceOrder.Push);
            await CheckCoaching();
            if(type==CarClass.GT)
            {
                SwitchDriver();
                ResetRadio(); Radio("","fuelbox",priority:2);
                race.ReportDebris(30,board);
                TickSession(.1);
                Check(pendingMarshal=="yellow3","preserve service exchange");
                // Force a real double yellow by stopping on the racing surface.
                for(int i=0;i<120*15 && race.Flag!=TrackFlag.DoubleYellow;i++)
                {
                    var previous=race.Position;
                    race.Step(StepTime,0,0,.62f);
                    ControlStep(previous);
                    RadioFrame(StepTime);
                }
                Check(race.Flag==TrackFlag.DoubleYellow && race.YellowSector==3 && activeCue=="double3",
                    "escalation retains incident sector");
                FlagCall(TrackFlag.Red);
                Check(!underCaution && pendingMarshal=="" && messagePriority==3 && radioQueue.Peek().Cue=="red" &&
                    radioQueue.All(c=>!c.Driver),
                    "red cancels all caution chatter");
            }
            else
            {
                ResetRadio();
                race.ReportDebris(2,layout.StartDistance); TickSession(.1);
                Check(activeCue=="yellow1","first sector");
                await DriveUntil(()=>activeCue=="clearagain",45);
                race.ReportDebris(3,(layout.StartDistance+guide.Sectors[0]+10)%layout.Length); TickSession(.1);
                Check(activeCue=="yellow2" && pendingMarshal=="","second sector preempts previous all-clear");
            }
            var (id,ticks)=(runId,runTick);
            EndSession();
            await CheckRecording(id,ticks);
        }
        VerifyLapTransitions(Check);
        await history.Runs();
        Check(history.Available,"telemetry writer available after radio transitions");
        GD.Print("Engineer checks passed");
        GD.Print("TRACKLAB_RUN_LOG="+playtest?.FilePath);
        BeginShutdown();
    }

    void VerifyLapTransitions(Action<bool,string> check)
    {
        foreach(string venue in new[]{"Highbank Oval","Circuit Zolder"})
        {
            Switch(examples.Single(t=>t.Name==venue).Copy());
            program=RunPlan.Push; carClass=CarClass.Formula; autopilot=true;
            selectedTyres=TyreCompound.Medium;
            StartSession();
            // Deliberately hold the mixer while physics progresses. Each check
            // decides exactly when the next queued message can go on air.
            void DriveTo(Func<bool> done)
            {
                for(int i=0;i<120*220 && !done();i++) race.Step(StepTime,0,0,0);
                check(done(),venue+" radio fixture");
            }
            if(venue=="Highbank Oval")
            {
                ResetRadio();
                DriveTo(()=>race.CorrectingLine);
                RadioFrame(.01f);
                check(race.Correction==LineAdvice.ColdTyres && activeCue=="cold" &&
                    radioQueue.Single().Cue=="heard","cold merge advice");
                DriveTo(()=>!race.CorrectingLine);
                RadioFrame(2);
                check(activeCue!="heard","no stale driver response once a slide settles");
            }
            DriveTo(()=>race.Lap==1);
            ResetRadio();
            Radio("","go");
            ReadClock("training2",17,false);
            ReadClock("training3",12,false);
            ReadClock("practice",50,true);
            ReportTime(2);
            check(radioQueue.Single().Cue=="startlap","live timing replaces pending practice recap");
            PauseRace(true); TickSession(.1);
            check(radioQueue.Single().Cue=="startlap","pause preserves pending start without advancing radio");
            PauseRace(false); RadioFrame(2);
            check(activeCue=="startlap","eligible start survives pause");
            SwitchDriver();
            RadioFrame(.75f);
            float remaining=radioTime;
            string caption=transmission;
            ScreenDriver();
            check(race.AutoDrive && activeCue=="startlap" && transmission==caption && radioTime==remaining &&
                radioQueue.Select(c=>c.Cue).SequenceEqual(["check","readback"]),"AI waits for active flying-lap call");
            RadioFrame(2);
            check(activeCue=="check" && speaker=="PIT WALL","radio check follows flying-lap call");
            RadioFrame(2);
            check(activeCue=="readback" && speaker=="DRIVER","AI answers after flying-lap call");
            void QueueStart()
            {
                ResetRadio(); Radio("","go"); Radio("","startlap");
                check(radioQueue.Single().Cue=="startlap","eligible call queued");
            }
            SwitchDriver();
            QueueStart();
            ScreenDriver();
            check(activeCue=="go" && radioQueue.Select(c=>c.Cue).SequenceEqual(["startlap","check","readback"]),
                "AI waits for queued flying-lap call");
            Radio("","red",priority:3);
            check(activeCue=="red" && radioQueue.Count==0,"urgent call supersedes handover exchange");
            QueueStart();
            changingWeather=true;
            RadioFrame(2);
            check(activeCue!="startlap","queued start expires in weather practice");
            Radio("","startlap");
            check(activeCue!="startlap" && !radioQueue.Any(c=>c.Cue=="startlap"),"weather suppresses dispatch");
            changingWeather=false;
            QueueStart();
            multiplier=8; RadioFrame(2); multiplier=1;
            check(activeCue!="startlap","accelerated replay drops start");
            QueueStart();
            Radio("","heard",true);
            SwitchDriver();
            check(radioQueue.Single().Cue=="startlap","manual handoff drops only the driver's reply");
            SwitchDriver();
            DriveTo(()=>race.Sector==2);
            RadioFrame(2);
            check(activeCue!="startlap" && speaker!="DRIVER","sector two expires the start and the old reply");
            DriveTo(()=>race.Lap==2);
            QueueStart();
            if(venue=="Highbank Oval") race.RequestPit();
            else
            {
                SwitchDriver();
                for(int i=0;i<360 && race.LapValid;i++) race.Step(StepTime,1,1,0);
                check(!race.LapValid && race.Sector==1 && race.LapLimit!=null,"cut before the first split");
            }
            RadioFrame(2);
            check(activeCue!="startlap","pit call or track limit cancels the queued start");
            EndSession();
        }
        GD.Print("Radio transitions passed · Highbank and Zolder · pause, weather, 8×, handoff, sector two, pits and limits");
    }
}
