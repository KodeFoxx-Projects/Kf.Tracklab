using Godot;
using System;

namespace TrackLab;

public partial class Studio
{
    int latestLearned=-1;
    ulong learnedAt;

    enum TeachingState { Hidden, Approach, Showing, Learned, Trying, Pending, Feedback, Testing, Queued, Retained, Adopted }
    readonly record struct TeachingCue(TeachingState State,int Knot,float Progress,float Metres=0,int Pending=0);

    string TeachingBlock => changingWeather?"Weather practice":coach==null?"Recording off":pendingLessons!=null?"Loading lines":
        race.PitRequested?"In lap · paused":race.SectorStatus==SplitStatus.Empty?"After pit exit":"";

    int feedbackKnot=-1,feedbackTick;
    string feedbackTitle="",feedbackDetail="";
    void TeachingFeedback(int knot,string title,string detail)
    {
        if(practice!=null || changingWeather) return;
        feedbackKnot=knot;
        feedbackTick=runTick;
        feedbackTitle=title;
        feedbackDetail=detail;
    }

    TeachingCue TeachingStatus()
    {
        if(practice!=null || racePaused || hudHidden ||
            race.StagingCrash || race.NeedsRecovery || inRecovery) return default;
        var cue=PlayerTeachingStatus();
        if(cue.State!=TeachingState.Hidden || firstDrive!=null || !race.AutoDrive ||
           changingWeather || race.PitRequested || race.Damage>0 || HardPushActive ||
           race.DemonstrationCount!=0 || race.Flag is not (TrackFlag.None or TrackFlag.Green)) return cue;
        if(trials!=null)
            return new(trials.IsCompletedSuccessfully && trials.Result.Choices.Count>0?
                TeachingState.Queued:TeachingState.Testing,-1,0);
        if(referenceKeptAt is {} at && Time.GetTicksMsec()-at<6500) return new(TeachingState.Retained,-1,0);
        if(!WatchingPlan) return default;

        // Keep the turn highlighted briefly after the apex, including
        // across the start line. The measured gain belongs to the whole lap.
        float road=(layout.StartDistance+race.Progress)%layout.Length;
        int next=-1;
        float best=layout.Length;
        foreach(int knot in appliedPlan!.Result.Choices.Keys)
        {
            float delta=(apexDistance[knot]-road+25+layout.Length)%layout.Length;
            if(delta>=best) continue;
            next=knot;
            best=delta;
        }
        return next<0?default:new(TeachingState.Adopted,next,0);
    }

    TeachingCue PlayerTeachingStatus()
    {
        if(coach==null || pendingLessons!=null) return default;
        TeachingCue Pending()
        {
            int count=coach.PendingCount;
            return count>0?new(TeachingState.Pending,-1,0,Pending:count):default;
        }
        if(race.PitRequested || race.SectorStatus==SplitStatus.Empty) return Pending();
        int trial=race.AutoDrive?coach.Trying:-1;
        if(trial>=0) return new(TeachingState.Trying,trial,coach.Progress(trial));
        int showing=coach.Demonstrating;
        if(!race.AutoDrive && showing>=0) return new(TeachingState.Showing,showing,coach.Progress(showing));
        if(latestLearned>=0 && Time.GetTicksMsec()-learnedAt<4200 && coach.Learned(latestLearned))
            return new(TeachingState.Learned,latestLearned,1);
        if(feedbackKnot>=0 && runTick-feedbackTick<600 && race.WithinTrackLimits &&
            Math.Abs(race.LateralG)<1.4f && race.Brake<.1f && race.Flag is TrackFlag.None or TrackFlag.Green)
            return new(TeachingState.Feedback,feedbackKnot,0);
        if(race.AutoDrive) return Pending();
        if(race.Damage>0 || race.Speed<2 || race.Gear<0 || race.Flag is not (TrackFlag.None or TrackFlag.Green) ||
            race.Surface is Surface.Grass or Surface.Gravel or Surface.Pit) return default;

        // The coach measures road distance from the first knot. The race
        // clock measures progress from a movable start line.
        float road=(layout.StartDistance+race.Progress)%layout.Length;
        float ahead=Math.Clamp(race.Speed*3,70,200);
        int next=-1;
        for(int k=0;k<apexDistance.Length;k++)
        {
            if(layout.TurnNumber(k)==0) continue;
            float start=apexDistance[k]-LineCoach.Reach(layout,k);
            float distance=(start-road+2*layout.Length)%layout.Length;
            if(distance>=ahead || coach.Lesson(k)==null) continue;
            next=k;
            ahead=distance;
        }
        return next<0?Pending():new(TeachingState.Approach,next,0,ahead);
    }

    // Reserve room between the map and G meter for a simultaneous tyre
    // warning, even at the 960 × 600 minimum window size.
    static float TeachingHeight(float height) => Math.Clamp(height-546,54,70);
    string LearnedTitle(CornerLesson lesson) => lesson.Linked is {} link?$"{link.Label(layout)} ADOPTED":
        lesson.ExitVerified?"FASTER EXIT":
        lesson.Simulated && lesson.VerifiedLapGain>.01f?"AI LAP TEST PASSED":"LINE LEARNED";
    float TeachingHud()
    {
        var cue=TeachingStatus();
        if(cue.State==TeachingState.Hidden && (firstDrive==null || changingWeather || race.PitRequested ||
            race.StagingCrash || race.NeedsRecovery || racePaused || inRecovery || hudHidden)) return 0;
        float x=Size.X-261,h=TeachingHeight(Size.Y);
        const float y=228;
        Glass(x,y,237,h,.95f,.84f);
        if(cue.State==TeachingState.Hidden && firstDrive is {} intro)
        {
            string titleText=intro.Baseline==0?"FIRST DRIVE   /   AI LAP":
                intro.Interrupted>=0?"TRY A CLEAN EXIT":intro.Knot>=0?$"T{layout.TurnNumber(intro.Knot)}   /   CLEAN":"FIRST DRIVE";
            string instruction=intro.Baseline==0?(race.AutoDrive?"Pauses after a timed lap":"Hand back for a baseline"):
                "Pause → First drive";
            Label(titleText,x+13,y+h*.29f,12,CoastColor,bold);
            Label(instruction,x+13,y+h*.66f,14,White,bold,0,211);
            return y+h+6;
        }
        if(cue.State==TeachingState.Pending)
        {
            Box(new(x,y,3,h),CoastColor);
            Label($"{cue.Pending} SAVED  ·  {lessonCompound.ToString().ToUpperInvariant()}",x+13,y+h*.29f,12,CoastColor,bold);
            string status=HardPushActive?"Test after Hard Push":lessonTrials!=null?"Testing · Private AI push":
                requestedTest?"AI push queued":program==RunPlan.LongRun?"Pause · Test my corners":
                coach?.NeedsReference==true?"Waiting for an AI push":"Waiting for an exit test";
            Label(status,x+13,y+h*.66f,15,White,bold,0,211);
            return y+h+6;
        }
        if(cue.State is TeachingState.Testing or TeachingState.Queued or TeachingState.Retained)
        {
            var (heading,note)=cue.State switch {
                TeachingState.Testing=>("AI   /   TESTING LINES","Two private laps to beat"),
                TeachingState.Queued=>("AI   /   FASTER LINE","Waiting for the start line"),
                _=>("AI   /   REFERENCE KEPT","No repeatable lap gain")
            };
            Label(heading,x+13,y+h*.29f,12,AiPaint,bold);
            Label(note,x+13,y+h*.66f,14,White,bold,0,211);
            return y+h+6;
        }
        if(cue.State==TeachingState.Adopted)
        {
            var result=appliedPlan!.Result;
            string choice=LineNames[(int)result.Choices[cue.Knot]].ToUpperInvariant();
            bool usingLine=race.DrivingReference!=null;
            string phase=usingLine?"AI":program==RunPlan.LongRun?"AI PUSH":"AI NEXT LAP";
            Label($"T{layout.TurnNumber(cue.Knot)}   /   {phase}   ·   {choice}",x+13,y+h*.23f,12,AiPaint,bold,0,211);
            Label($"Test lap   −{Number(result.Baseline-result.Trial,"0.000")} s",x+13,y+h*.52f,15,White,bold,0,211);
            if(CurrentGuide && usingLine)
            {
                for(int n=0;n<3;n++) Box(new(x+13+11*n,y+h*.81f-1,7,2),AiPaint);
                Label("Original line",x+53,y+h*.81f,11,White,bold);
            }
            else Label("Faster on both test laps",x+13,y+h*.81f,11,White,bold);
            return y+h+6;
        }
        var lesson=coach!.Lesson(cue.Knot)!;
        string title,detail;
        Color tint;
        switch(cue.State)
        {
            case TeachingState.Feedback:
                title=feedbackTitle; detail=feedbackDetail; tint=CoastColor;
                break;
            case TeachingState.Approach:
                title="TEACH THE AI"; detail=$"Entry in {Math.Ceiling(cue.Metres):0} m"; tint=HumanPaint;
                break;
            case TeachingState.Showing:
                title="SHOW YOUR LINE";
                detail=lesson.Reference is {} target?"Beat "+Number(target.Seconds,"0.000")+" s":"Drive a clean exit";
                tint=HumanPaint;
                break;
            case TeachingState.Trying:
                if(lesson.Regressions==1)
                {
                    title="AI RETRYING YOUR LINE";
                    detail="One miss · Retesting";
                    tint=CoastColor;
                    break;
                }
                title="AI TRYING YOUR LINE";
                detail=lesson.Linked is {} replay?$"{replay.Label(layout)} · {replay.ReplayGain:F3} s":
                    lesson.ExitVerified?"Lap gain  "+Number(lesson.VerifiedLapGain,"0.000")+" s":"Your gain  "+Number(lesson.Gain,"0.000")+" s";
                tint=AiPaint;
                break;
            default:
                title=LearnedTitle(lesson);
                detail=lesson.Linked is {} gain?$"Section gain {gain.ReplayGain:F3} s":
                    lesson.ExitVerified?"Lap gain  "+Number(lesson.VerifiedLapGain,"0.000")+" s":Number(lesson.Gain,"0.000")+" s faster than AI";
                tint=GoColor;
                break;
        }
        Box(new(x+10,y+8,46,h-18),new Color(tint,.16f),4);
        Label("T"+layout.TurnNumber(cue.Knot),x+33,y+h*.5f-1,layout.TurnNumber(cue.Knot)>=100?18:23,tint,display,.5f);
        Label(title,x+67,y+h*.29f,12,tint,bold);
        Label(detail,x+67,y+h*.66f,15,White,bold,0,162);
        if(cue.Progress>0) Box(new(x,y+h-3,237*cue.Progress,3),tint);
        return y+h+6;
    }
}
