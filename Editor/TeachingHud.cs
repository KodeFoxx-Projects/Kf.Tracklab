using Godot;
using System;

namespace TrackLab;

public partial class Studio
{
    int latestLearned=-1;
    ulong learnedAt;

    enum TeachingState { Hidden, Approach, Showing, Learned, Trying }
    readonly record struct TeachingCue(TeachingState State,int Knot,float Progress,float Metres=0);

    TeachingCue TeachingStatus()
    {
        if(coach==null || pendingLessons!=null || practice!=null || racePaused || hudHidden ||
            race.StagingCrash || race.NeedsRecovery || inRecovery) return default;
        int trial=race.AutoDrive?coach.Trying:-1;
        if(trial>=0) return new(TeachingState.Trying,trial,coach.Progress(trial));
        int showing=coach.Demonstrating;
        if(!race.AutoDrive && showing>=0) return new(TeachingState.Showing,showing,coach.Progress(showing));
        // A linked corner may start while the previous result is still up.
        // Keep its gain on the instruments and return to live progress early.
        ulong hold=coach.Demonstrating>=0?1000UL:4200UL;
        if(latestLearned>=0 && Time.GetTicksMsec()-learnedAt<hold && coach.Learned(latestLearned))
            return new(TeachingState.Learned,latestLearned,1);
        if(race.AutoDrive || race.PitRequested || race.SectorStatus==SplitStatus.Empty) return default;
        if(race.Damage>0 || race.Speed<2 || race.Gear<0 || race.Flag is not (TrackFlag.None or TrackFlag.Green) ||
            race.Surface is Surface.Grass or Surface.Gravel or Surface.Pit) return default;

        // The coach measures road distance from the first knot. The race
        // clock measures progress from a movable start line.
        float road=(layout.StartDistance+race.Progress)%layout.Length;
        float ahead=Math.Clamp(race.Speed*3,70,200);
        int next=-1;
        for(int k=0;k<apexDistance.Length;k++)
        {
            if(layout.Radii[k]<=0) continue;
            float start=apexDistance[k]-LineCoach.Reach(layout,k);
            float distance=(start-road+2*layout.Length)%layout.Length;
            if(distance>=ahead || coach.Lesson(k)==null) continue;
            next=k;
            ahead=distance;
        }
        return next<0?default:new(TeachingState.Approach,next,0,ahead);
    }

    // Reserve room between the map and G meter for a simultaneous tyre
    // warning, even at the 960 × 600 minimum window size.
    static float TeachingHeight(float height) => Math.Clamp(height-546,54,70);
    float TeachingHud()
    {
        var cue=TeachingStatus();
        if(cue.State==TeachingState.Hidden) return 0;
        var lesson=coach!.Lesson(cue.Knot)!;
        string title,detail;
        Color tint;
        switch(cue.State)
        {
            case TeachingState.Approach:
                title="TEACH THE AI"; detail=$"Entry in {Math.Ceiling(cue.Metres):0} m"; tint=HumanPaint;
                break;
            case TeachingState.Showing:
                title="SHOW YOUR LINE";
                detail=lesson.Reference is {} target?"Beat "+Number(target.Seconds,"0.000")+" s":"Drive a clean exit";
                tint=HumanPaint;
                break;
            case TeachingState.Trying:
                title="AI TRYING YOUR LINE"; detail="Your gain  "+Number(lesson.Gain,"0.000")+" s"; tint=AiPaint;
                break;
            default:
                title="LINE LEARNED"; detail=Number(lesson.Gain,"0.000")+" s faster than AI"; tint=GoColor;
                break;
        }
        float x=Size.X-261,h=TeachingHeight(Size.Y);
        const float y=228;
        Glass(x,y,237,h,.95f,.84f);
        Box(new(x+10,y+8,46,h-18),new Color(tint,.16f),4);
        Label("T"+(cue.Knot+1),x+33,y+h*.5f-1,cue.Knot>=99?18:23,tint,display,.5f);
        Label(title,x+67,y+h*.29f,12,tint,bold);
        Label(detail,x+67,y+h*.66f,15,White,bold,0,162);
        if(cue.Progress>0) Box(new(x,y+h-3,237*cue.Progress,3),tint);
        return y+h+6;
    }
}
