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
    Task<List<LineTrials.Decision>>? lessonTrials;
    CancellationTokenSource? lessonStop;
    bool checkSavedLines;
    LineCoach? coach;
    string lessonKey="";
    int taughtThisLap;
    TyreCompound lessonCompound;

    void StartLineTrials()
    {
        StopLineTrials();
        if (practice!=null || tvTest || recordRace || race.Wetness>0 || captureLeft>0) return;
        // Only immutable geometry and a private copy of the circuit cross threads.
        var circuit=track.Copy();
        var course=layout;
        var reference=guide!;
        var car=carClass;
        trialStop=new();
        var token=trialStop.Token;
        trials=Task.Run(()=>LineTrials.Evaluate(circuit,course,reference,car,token),token);
    }

    void StopLineTrials()
    {
        StopLessonTrials();
        trialStop?.Cancel();
        trialStop?.Dispose();
        trialStop=null;
        trials=null;
        coach=null;
        pendingLessons=null;
        taughtThisLap=0;
    }

    void BeginCoaching()
    {
        StopLessonTrials();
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
        pendingLessons=telemetry!.Lines(lessonKey);
    }

    void StopLessonTrials()
    {
        lessonStop?.Cancel();
        lessonStop?.Dispose();
        lessonStop=null;
        lessonTrials=null;
        checkSavedLines=false;
    }

    void CheckSavedLines(LineCoach current)
    {
        if(lessonTrials is {IsCompleted:true} done)
        {
            // A live trial can finish mid-corner. Swap trajectories only
            // during preparation or at a lap boundary.
            if(done.IsCompletedSuccessfully && race.FlyingLap && race.LapTime>StepTime) return;
            bool queued=checkSavedLines;
            StopLessonTrials();
            checkSavedLines=queued;
            if(done.IsFaulted) playtest?.Write("warning","Corner verification failed · "+done.Exception?.GetBaseException().Message);
            else if(done.IsCompletedSuccessfully)
            {
                // Later trials depend on earlier accepted lines.
                if(done.Result.Exists(r=>!ReferenceEquals(current.Lesson(r.Knot),r.Original))) checkSavedLines=true;
                else
                {
                    int accepted=0;
                    float gain=0;
                    foreach(var result in done.Result)
                    {
                        current.ApplyTrial(result);
                        if(!current.Learned(result.Knot)) continue;
                        accepted++;
                        gain+=result.LapGain;
                    }
                    if(done.Result.Count>0)
                    {
                        string report=$"Simulated AI · {accepted} of {done.Result.Count} lines adopted on {lessonCompound}";
                        if(accepted>0) report+=$" · Test lap {gain:F3} s faster";
                        Brief(report);
                    }
                }
            }
        }
        if(lessonTrials!=null || !checkSavedLines || pendingLines!=null || trials!=null) return;
        checkSavedLines=false;
        if(current.PendingCount==0 || practice!=null || program==RunPlan.LongRun ||
           tvTest || recordRace || runId.Length==0 || !recordTelemetry) return;
        var saved=current.Pending(exitsOnly:race.FlyingLap);
        if(saved.Count==0) return;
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
        telemetry!.SaveLine(lessonKey,knot,JsonSerializer.Serialize(lesson));
        if(lesson.CheckExit) checkSavedLines=true;
        if (reason.Length==0) return;
        if(lessonTrials!=null && (lesson.Active || lesson.Regressions==2))
        {
            StopLessonTrials();
            checkSavedLines=true;
        }
        race.UseDemonstration(knot,lesson);
        if (lesson.Active)
        {
            taughtThisLap++;
            latestLearned=knot;
            learnedAt=Godot.Time.GetTicksMsec();
        }
        string note=$"Turn {knot+1} · {reason}";
        Brief(note);
        if ((lesson.Active && (practice!=null || hudHidden)) || lesson.Regressions>=2) Notify(note);
    }

    void TickLineLearning()
    {
        // Apply the combined result before the first attack, never mid-turn.
        if (trials is {IsCompleted:true} done && pendingLines==null)
        {
            trials=null;
            if (done.IsFaulted) playtest?.Write("warning","Line trials failed · "+done.Exception?.GetBaseException().Message);
            else if (done.IsCompletedSuccessfully && !race.FlyingLap && learnedLines.Count==0)
            {
                var result=done.Result;
                foreach(var pair in result.Choices) race.UseLine(pair.Key,pair.Value);
                if (result.Choices.Count>0)
                    Brief($"AI tested {result.Choices.Count} line changes · {result.Baseline-result.Trial:F3} s faster in a dry Push lap");
            }
        }
        if (coach==null) return;
        if (race.Compound!=lessonCompound) BeginCoaching();
        if (pendingLessons!=null)
        {
            if (!pendingLessons.IsCompleted) return;
            int recalled=0;
            foreach(var pair in pendingLessons.Result)
            {
                try
                {
                    var lesson=JsonSerializer.Deserialize<CornerLesson>(pair.Value);
                    if (lesson==null || !coach.Restore(pair.Key,lesson) || !lesson.Active) continue;
                    race.UseDemonstration(pair.Key,lesson);
                    recalled++;
                }
                catch(JsonException) { playtest?.Write("warning","Invalid demonstration ignored"); }
            }
            if (recalled>0 && practice==null) Brief($"AI recalled {recalled} of your corner lines");
            checkSavedLines=coach.PendingCount>0;
            pendingLessons=null;
        }
        if(checkSavedLines || lessonTrials!=null) CheckSavedLines(coach);
        if (practice==null || practice.Running) race.RecordLine(coach,StepTime);
    }
}
