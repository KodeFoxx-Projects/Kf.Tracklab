using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TrackLab;

public partial class Studio
{
    Task<LineTrials.Result>? trials;
    CancellationTokenSource? trialStop;
    Task<Dictionary<int,string>>? pendingLessons;
    Task<Dictionary<int,string>>? pendingObservations;
    LineCoach? weatherRecorder;
    TyreCompound observationTyre;
    string observationKey="";
    readonly Dictionary<(TyreCompound,int),CornerPass> observations=new();
    readonly Dictionary<int,string> observationDecisions=new();
    string observationNote="";
    Task<List<LineTrials.Decision>>? lessonTrials;
    CancellationTokenSource? lessonStop;
    LineCoach? coach;
    string lessonKey="";
    int taughtThisLap;
    TyreCompound lessonCompound;
    readonly Dictionary<int,int> attemptLaps=new(),sampleLaps=new();
    readonly HashSet<int> testingTurns=new();
    bool requestedTest;
    string lastTest="";
    partial void LessonRadio(int knot,string intent);

    void RememberTurn(int knot,int lap,string note)
    {
        if(!recordTelemetry || runId.Length==0 || practice!=null) return;
        // A private verdict can arrive after a later pit stop. A forecast can
        // also split the same numbered lap between two different stints.
        int stint=liveLaps.Stint;
        if(lap!=runLap)
            for(int i=liveLaps.Rows.Count-1;i>=0;i--)
                if(liveLaps.Rows[i].Lap.Number==lap) { stint=liveLaps.Rows[i].Stint;break; }
        var verdict=new TurnVerdict(stint,lap,knot,note);
        liveLaps.Remember(verdict);
        turnBatch.Add(verdict);
    }
    bool CanTestMyCorners=>coach is {PendingCount:>0} && pendingLessons==null &&
        lessonTrials==null && !HardPushActive && !requestedTest && !changingWeather && practice==null &&
        !tvTest && !recordRace && recordTelemetry && runId.Length>0;
    string PendingLessonStatus
    {
        get
        {
            if(changingWeather) return observationNote!=""?observationNote:"Practice · All laps for review · Records paused";
            if(coach==null) return "Recording unavailable";
            if(pendingLessons!=null) return "Loading your lines…";
            if(HardPushActive && coach.PendingCount>0) return "Saved · Corner tests resume after Hard Push";
            if(lessonTrials!=null) return $"Testing {testingTurns.Count} saved turns · Private AI push";
            if(requestedTest) return "Private AI push queued";
            if(coach.PendingCount==0) return lastTest;
            if(lastTest.Length>0) return lastTest;
            return coach.NeedsReference?$"{coach.PendingCount} saved · Waiting for a clean AI push":
                $"{coach.PendingCount} saved · Waiting for a private exit test";
        }
    }

    bool TestMyCorners()
    {
        if(!CanTestMyCorners) return false;
        requestedTest=true;
        coach!.RequestTrial();
        CheckSavedLines(coach);
        QueueRedraw();
        return true;
    }

    void PollPausedLessons()
    {
        TickHardPush();
        if(coach==null || changingWeather || !requestedTest && lessonTrials is not {IsCompleted:true}) return;
        var before=lessonTrials;
        CheckSavedLines(coach);
        if(before!=lessonTrials) QueueRedraw();
    }

    void StartLineTrials()
    {
        StopLineTrials();
        if (practice!=null || tvTest || recordRace || changingWeather || race.Wetness>0 || captureLeft>0) return;
        // Only immutable geometry and a private copy of the circuit cross threads.
        var circuit=track.Copy();
        var course=layout;
        var reference=guide!;
        var car=carClass;
        trialStop=new();
        var token=trialStop.Token;
        trials=Task.Run(()=>LineTrials.Evaluate(circuit,course,reference,car,token),token);
    }

    void StopAutomaticLines()
    {
        trialStop?.Cancel();
        trialStop?.Dispose();
        trialStop=null;
        trials=null;
    }

    void StopLineTrials()
    {
        EndHardPush("");
        pushReport="";
        StopLessonTrials();
        StopAutomaticLines();
        coach=null;
        pendingLessons=null;
        pendingObservations=null;
        weatherRecorder=null;
        observations.Clear();
        observationDecisions.Clear();
        observationNote="";
        taughtThisLap=0;
    }

    void BeginCoaching()
    {
        StopLessonTrials();
        lastTest="";
        requestedTest=false;
        sampleLaps.Clear();
        attemptLaps.Clear();
        feedbackKnot=-1;
        race.ClearDemonstrations();
        latestLearned=-1;
        techniqueNote="";
        discussed.Clear();
        lessonCompound=race.Compound;
        // The layout key already includes car class and water level. Keep the
        // 0.2 preset evidence separate from sampled offsets and tyre compounds.
        lessonKey=lineKey+"-trace1-"+lessonCompound;
        coach=new(layout,track.Width,practice?.Knot??-1,car:carClass);
        coach.Changed+=SaveLesson;
        coach.Reviewed+=Brief;
        chaseLines.Clear();
        coach.Demonstrated+=RememberChase;
        coach.Started+=k=>attemptLaps[k]=runLap;
        coach.Interrupted+=(k,reason)=>
        {
            RememberTurn(k,attemptLaps.GetValueOrDefault(k,runLap),"Ineligible · "+reason);
            TeachingFeedback(k,"NOT SAVED",reason);
        };
        coach.Completed+=k=>RememberTurn(k,attemptLaps.GetValueOrDefault(k,runLap),"Clean pass · Previous line retained");
        pendingLessons=telemetry!.Lines(lessonKey);
        pendingObservations=practice==null && race.Wetness==0 ?
            telemetry.Lines(lineKey+"-observed1-"+lessonCompound):null;
    }

    void ObserveWeatherLine()
    {
        if(!recordTelemetry || runId.Length==0 || practice!=null) return;
        // Keep the 120 Hz approach, white-line and extended exit checks.
        // A 10 Hz trace alone cannot rule out a cut between samples.
        if(race.AutoDrive || race.Rainfall>.01f || race.TrackWetness>.01f || race.LocalWetness>.01f)
        {
            weatherRecorder?.Break(reason:race.AutoDrive?"Driver changed":"Wet surface");
            return;
        }
        if(weatherRecorder==null || observationTyre!=race.Compound)
        {
            observationTyre=race.Compound;
            observationKey=LapRecords.Key(track,layout,carClass)+"-observed1-"+observationTyre;
            weatherRecorder=new(layout,track.Width,car:carClass){ObserveOnly=true};
            weatherRecorder.Started+=k=>attemptLaps[k]=runLap;
            weatherRecorder.Interrupted+=(k,reason)=>
            {
                int lap=attemptLaps.GetValueOrDefault(k,runLap);
                RememberTurn(k,lap,"Skipped · "+reason);
                // A later incomplete pass should not hide a clean observation.
                if(!observations.ContainsKey((observationTyre,k)))
                    observationDecisions[k]=$"T{layout.TurnNumber(k)} skipped · {reason}";
            };
            weatherRecorder.Demonstrated+=(k,pass)=>
            {
                if(!CornerPractice.CanStart(layout,k)) return;
                var key=(observationTyre,k);
                int lap=pass.SourceLap??runLap;
                if(observations.TryGetValue(key,out var old) && pass.Seconds>=old.Seconds && pass.Exit<=old.Exit+1.5f)
                {
                    RememberTurn(k,lap,"Observed · Earlier line retained");
                    return;
                }
                bool first=observations.Count==0;
                observations[key]=pass;
                telemetry!.SaveLine(observationKey,k,JsonSerializer.Serialize(pass));
                RememberTurn(k,lap,"Observed · Review only · Awaiting dry replay");
                observationNote=$"T{layout.TurnNumber(k)} · L{lap} observed · Dry replay on {observationTyre} pending";
                observationDecisions[k]=observationNote;
                if(first) Notify(observationNote);
                Brief($"{observationNote} · No record or adoption");
            };
        }
        weatherRecorder.SourceLap=runLap;
        race.RecordLine(weatherRecorder,StepTime);
    }

    void StopLessonTrials()
    {
        foreach(int knot in testingTurns)
            if(sampleLaps.TryGetValue(knot,out int lap)) RememberTurn(knot,lap,"Saved · Awaiting a clean AI push");
        lessonStop?.Cancel();
        lessonStop?.Dispose();
        lessonStop=null;
        lessonTrials=null;
        testingTurns.Clear();
    }

    void CheckSavedLines(LineCoach current)
    {
        if(HardPushActive) return;
        if(lessonTrials is {IsCompleted:true} done)
        {
            // Report the verdict now. UpdateLine stages the actual change
            // until the AI is clear of its current flying lap.
            StopLessonTrials();
            if(done.IsFaulted)
            {
                lastTest="Test interrupted · Your lines are saved";
                playtest?.Write("warning","Corner verification failed · "+done.Exception?.GetBaseException().Message);
            }
            else if(done.IsCompletedSuccessfully)
            {
                // Later trials depend on earlier accepted lines.
                if(done.Result.Exists(r=>!ReferenceEquals(current.Lesson(r.Knot),r.Original))) current.RequestTrial();
                else
                {
                    int accepted=0;
                    foreach(var result in done.Result)
                    {
                        current.ApplyTrial(result);
                        if(!current.Learned(result.Knot)) continue;
                        accepted++;
                    }
                    if(done.Result.Count>0)
                    {
                        lastTest=$"Private AI · {accepted} of {done.Result.Count} lines adopted on {lessonCompound}";
                        Brief(lastTest);
                    }
                    if(current.PendingCount>0) lastTest=$"{current.PendingCount} saved · Clean AI push still needed";
                }
            }
        }
        if(lessonTrials!=null || !current.TrialRequested ||
           (!requestedTest && (pendingLines!=null || trials!=null || current.HasStaged || current.CompletingSection))) return;
        if(practice!=null || changingWeather ||
           tvTest || recordRace || runId.Length==0 || !recordTelemetry) return;
        // Keep a human stint together so a partial trial cannot supersede
        // the next bend. The pause action can explicitly run at any time.
        if(program==RunPlan.LongRun && !requestedTest && !race.AutoDrive) return;
        requestedTest=false;
        var saved=current.TakePending();
        if(saved.Count==0) return;
        foreach(var (k,lesson) in saved)
            if(lesson.Pending)
            {
                testingTurns.Add(k);
                if(sampleLaps.TryGetValue(k,out int lap)) RememberTurn(k,lap,"Testing · Private AI push");
            }
        var setup=race.SnapshotForTrials();
        var circuit=track.Copy();
        var course=layout;
        var line=guide!;
        lessonStop=new();
        var token=lessonStop.Token;
        lessonTrials=Task.Run(()=>LineTrials.VerifyPending(circuit,course,line,setup,saved,token),token);
    }

    void SaveLesson(int knot,CornerLesson lesson,string reason)
    {
        if (runId.Length==0 || !recordTelemetry) return;
        if(!lesson.FromPractice || lesson.Active || lesson.Regressions>0)
            telemetry!.SaveLine(lessonKey,knot,JsonSerializer.Serialize(lesson));
        if (reason.Length==0) return;
        if(lessonTrials!=null && (lesson.Active || lesson.Regressions==2))
        {
            StopLessonTrials();
            coach!.RequestTrial();
        }
        if(lesson.Active || lesson.Regressions==2) coach!.UpdateLine(race,knot,StepTime);
        if (lesson.Active)
        {
            taughtThisLap++;
            latestLearned=knot;
            learnedAt=Godot.Time.GetTicksMsec();
        }
        // A new human pass may beat a previously simulated AI benchmark.
        // The benchmark's origin does not decide which lap supplied this line.
        if((lesson.Proposal?.Turns[^1].Pass ?? lesson.Human)?.SourceLap is int sourceLap)
        {
            sampleLaps[knot]=sourceLap;
            if(lesson.Pending || lesson.Active) lastTest="";
        }
        else sampleLaps.Remove(knot);
        string note=$"Turn {layout.TurnNumber(knot)} · {reason}";
        if(sampleLaps.TryGetValue(knot,out int lap))
        {
            RememberTurn(knot,lap,lesson.Pending
                ? lesson.Proposal is {} link?$"{link.Label(layout)} saved · Awaiting a private AI test"
                  : lesson.Reference==null?"Saved · Awaiting a clean AI push":"Saved · Awaiting an exit test"
                : reason);
            note=$"L{lap} · {note}";
        }
        if(lesson.Active && lesson.Linked is {} linked) LinkedLessonRadio(knot,linked);
        else if(lesson.Active)
            LessonRadio(knot,lesson.Simulated && lesson.VerifiedLapGain>.01f?"lineadopt":"linegain");
        else if(lesson.Pending) LessonRadio(knot,"linesaved");
        else TeachingFeedback(knot,"AI KEPT ITS LINE",lesson.Regressions>=2?"Two slower attempts":
            lesson.Faster || lesson.ExitCandidate?"No test lap gain":"No clean advantage");
        if(lesson.Linked is not {} section || section.Last==knot) Brief(note);
        if ((lesson.Active && (practice!=null || hudHidden)) || lesson.Regressions>=2) Notify(note);
    }

    void TickAutomaticLines(bool crossed)
    {
        if(trials==null) return;
        // A preset was tested against the unmodified dry line. Never layer
        // it over a player's choices or a separate lesson in progress.
        if(changingWeather || race.Wetness>0 || race.TrackWetness>0 || race.Rainfall>0 ||
            race.Compound is TyreCompound.Wet or TyreCompound.Intermediate ||
            race.PitRequested || race.StagingCrash || race.Damage>0 || race.FlyingLap && !race.AutoDrive ||
            learnedLines.Count>0 || race.DemonstrationCount>0 || coach?.HasStaged==true ||
            lessonTrials!=null || requestedTest || coach?.TrialRequested==true)
        {
            StopAutomaticLines();
            return;
        }
        if(trials is not {IsCompleted:true} done || pendingLines!=null || pendingLessons!=null) return;
        // A fast driver can start the attack before the background scan
        // finishes. Keep the completed task until an actual timing crossing.
        if(done.IsCompletedSuccessfully && done.Result.Choices.Count>0 &&
            race.FlyingLap && !crossed) return;
        StopAutomaticLines();
        if(done.IsFaulted) playtest?.Write("warning","Line trials failed · "+done.Exception?.GetBaseException().Message);
        if(!done.IsCompletedSuccessfully || !race.LapValid || race.Flag is not (TrackFlag.None or TrackFlag.Green) ||
            crossed && race.LastCrossingFlying && !race.LastCrossingTimed) return;
        var result=done.Result;
        if(result.Choices.Count==0 || !(result.Trial<result.Baseline)) return;
        foreach(var pair in result.Choices) race.UseLine(pair.Key,pair.Value);
        Brief($"AI tested {result.Choices.Count} line changes · {result.Baseline-result.Trial:F3} s faster in a dry Push lap");
    }

    void TickLineLearning(bool crossed)
    {
        TickHardPush();
        TickAutomaticLines(crossed);
        if(changingWeather) { ObserveWeatherLine(); return; }
        if (coach==null) return;
        if (race.Compound!=lessonCompound) BeginCoaching();
        if (pendingLessons!=null)
        {
            if (!pendingLessons.IsCompleted || pendingObservations is {IsCompleted:false}) return;
            int recalled=0;
            foreach(var pair in pendingLessons.Result)
            {
                try
                {
                    var lesson=JsonSerializer.Deserialize<CornerLesson>(pair.Value);
                    if (lesson==null || !coach.RestoreSaved(pair.Key,lesson) || !coach.Learned(pair.Key)) continue;
                    coach.UpdateLine(race,pair.Key,StepTime);
                    recalled++;
                }
                catch(JsonException) { playtest?.Write("warning","Invalid demonstration ignored"); }
            }
            if (recalled>0 && practice==null) Brief($"AI recalled {recalled} of your corner lines");
            if(pendingObservations is {IsCompletedSuccessfully:true})
            {
                int count=0;
                foreach(var (k,raw) in pendingObservations.Result)
                {
                    try
                    {
                        if(JsonSerializer.Deserialize<CornerPass>(raw) is {} pass && coach.QueueObservation(k,pass))
                            count++;
                    }
                    catch(JsonException) { playtest?.Write("warning","Invalid practice observation ignored"); }
                }
                if(count>0) Brief($"{count} dry practice turns queued · Two clean AI comparisons required");
            }
            pendingObservations=null;
            if(coach.PendingCount>0) coach.RequestTrial();
            pendingLessons=null;
        }
        coach.FlushLines(race,StepTime);
        if(coach.TrialRequested || lessonTrials!=null) CheckSavedLines(coach);
        coach.SourceLap=runLap;
        if (practice==null || practice.Running) race.RecordLine(coach,StepTime);
    }
}
