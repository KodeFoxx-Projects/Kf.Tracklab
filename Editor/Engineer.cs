using Godot;
using System;
using System.Collections.Generic;
using System.Globalization;

namespace TrackLab;
public partial class TrackAudio
{
    // Alternate approach takes include “Coming up, turn”. After the exit,
    // use the neutral recorded take and its matching caption.
    internal (string Key,string Caption) TurnPrefix(string cue) =>
        cue is "linesaved" or "linegain" or "lineadopt" or "linkgain"
            ? ("turnname",dialogue!["turnname"][0]) : ChooseDialogue("turnname");
}

public partial class Studio
{
    readonly record struct RadioCall(string Text,string Cue,bool Driver,int Priority,
        string Reading,PaceOrder? Order,int Turn=0,string Section="",int Lap=0,int Correction=0);
    readonly Queue<RadioCall> radioQueue=new();
    float flagCooldown,tyreCheckDelay,reportedBest,voiceDeadline;
    int messagePriority;
    bool timingCall, heatAdvicePending;
    bool reportedBrakeHeat;
    int reportedSpray;
    int observedCorrection;
    float heatAdviceCooldown;
    float adviceCooldown;
    string activeCue="",pendingMarshal="";
    bool underCaution;
    string lessonCue="",lessonSection="",activeSection="";
    int lessonTurn,lessonPriority;
    float lessonExpiry,lessonCooldown;
    bool lessonWasAI;

    // The final knot owns the replay. Other changed knots receive the same
    // verdict for storage, even if an individual apex was deliberately slower.
    void LinkedLessonRadio(int knot,LinkedResult link)
    {
        if(knot!=link.Last || !link.Verified || link.First==link.Last ||
            layout.TurnNumber(link.First)==0 || layout.TurnNumber(link.Last)==0) return;
        QueueLesson(knot,race.AutoDrive?"lineadopt":"linkgain",link.Label(layout));
    }

    partial void LessonRadio(int knot,string intent) => QueueLesson(knot,intent,"");

    // Keep at most one recent observation. Safety messages always own the channel.
    void QueueLesson(int knot,string intent,string section)
    {
        if(multiplier!=1 || changingWeather || practice!=null || race.PitRequested ||
            race.NeedsRecovery || race.StagingCrash || race.AutoDrive && intent!="lineadopt") return;
        int rank=section.Length>0?5:intent switch { "lineadopt"=>4, "linegain"=>2, "linesaved"=>1, _=>0 };
        if(rank==0 || lessonCooldown>0 && rank<4 || lessonExpiry>0 && rank<=lessonPriority) return;
        lessonCue=intent;
        lessonSection=section;
        lessonTurn=section.Length>0?0:layout.TurnNumber(knot);
        lessonPriority=rank;
        lessonExpiry=8;
        lessonWasAI=race.AutoDrive;
    }

    bool SpeakLesson()
    {
        if(lessonExpiry<=0 || !ClearRadio || racePaused || race.ManagingHeat || race.CorrectingLine ||
            race.Brake>.05f || Math.Abs(race.LateralG)>1.4f || !race.WithinTrackLimits || race.Damage>0) return false;
        lessonExpiry=0;
        lessonCooldown=lessonCue=="linesaved"?35:18;
        Radio("",lessonCue,turn:lessonTurn,section:lessonSection);
        return true;
    }

    // A manual drill has an automatic rolling approach. The human still
    // owns the microphone for that entire attempt.
    bool DriverOnRadio => race.AutoDrive && practice?.Manual!=true;

    void SilenceDriver()
    {
        int count=radioQueue.Count;
        for(int i=0;i<count;i++)
        {
            var call=radioQueue.Dequeue();
            if(!call.Driver) radioQueue.Enqueue(call);
        }
        if(speaker!="DRIVER") return;
        sound.StopVoice();
        radioTime=voiceDeadline=messagePriority=0;
        speaker=activeCue=transmission="";
        timingCall=false;
        NextCall();
    }

    void ResetRadio()
    {
        lessonExpiry=0;
        radioQueue.Clear();
        sound.StopVoice();
        flagCooldown=radioTime=voiceDeadline=messagePriority=0;
        activeSection=activeCue=pendingMarshal="";
        underCaution=false;
        timingCall=false;
    }

    void RadioCheck()
    {
        reportedBrakeHeat=false;
        reportedSpray=0;
        lessonCooldown=0;
        reportedBest=0;
        tyreCheckDelay=14;
        observedCorrection=race.CorrectionNumber;
        heatAdvicePending=false;
        heatAdviceCooldown=adviceCooldown=0;
        Radio("","check");
        Radio("","readback",true);
    }

    bool CanAnnounceFlyingLap => multiplier==1 && !changingWeather && !racePaused &&
        race.FlyingLap && race.LapValid && race.Sector==1 && race.LapTime<=4 &&
        !race.FinishRequested && !race.StagingCrash && !race.NeedsRecovery && !race.PitRequested &&
        !race.ManagingHeat && race.Order!=PaceOrder.Conserve && race.Flag is TrackFlag.None or TrackFlag.Green;

    void Radio(string text,string keys="",bool fromDriver=false,int priority=1,
        string reading="",PaceOrder? order=null,int turn=0,string section="",int correction=0)
    {
        if(fromDriver && !DriverOnRadio) return;
        if(priority<messagePriority) return;
        if(keys=="startlap")
        {
            if(!CanAnnounceFlyingLap) return;
            // Practice times remain on the tower. Do not let a recap fill the
            // queue and push the live call beyond the first sector.
            int count=radioQueue.Count;
            for(int i=0;i<count;i++)
            {
                var previous=radioQueue.Dequeue();
                if(previous.Cue is not ("practice" or "training1" or "training2" or "training3" or "startlap"))
                    radioQueue.Enqueue(previous);
            }
        }
        // A crash supersedes pace notes. Pit and safety calls also displace
        // a record announcement, but never interrupt their own driver's reply.
        if(priority>messagePriority || priority==2 && timingCall && reading.Length==0 &&
            (!fromDriver || keys is "tyreask" or "fuelask" or "boxdamage" or "inspectcar"))
        {
            radioQueue.Clear();
            if(radioTime>0) { sound.StopVoice(); radioTime=0; }
        }
        if(radioQueue.Count>=(priority==3?6:4)) return;
        radioQueue.Enqueue(new(text,keys,fromDriver,priority,reading,order,turn,section,race.Lap,correction));
        if(radioTime<=0) NextCall();
    }

    void NextCall()
    {
        // Leave a beat between the opening radio exchange and a queued
        // pit release. Safety calls can still preempt this quiet interval.
        if(activeCue is "check" or "readback" && pendingMarshal.Length==0 &&
            radioQueue.TryPeek(out var next) && next.Cue=="go")
        {
            activeCue=transmission=speaker="";
            radioTime=.32f;
            return;
        }
        while(TakeRadioCall(out var call))
        {
            if(call.Driver && !DriverOnRadio) continue;
            if(call.Cue is "cooling" or "coolcopy" && (!race.ThermalWarning || race.NeedsRecovery)) continue;
            if(call.Cue is "inspectcar" or "aerofront" or "aerorear" or "checkbody" &&
                (race.Damage==0 || race.NeedsRecovery)) continue;
            if(call.Cue=="startlap" && (call.Lap!=race.Lap || !CanAnnounceFlyingLap)) continue;
            if(call.Correction!=0 && (call.Correction!=race.CorrectionNumber || call.Lap!=race.Lap ||
                !race.CorrectingLine || race.ManagingHeat || race.PitRequested || race.NeedsRecovery ||
                race.StagingCrash || race.FinishRequested || multiplier!=1 ||
                race.Flag is not (TrackFlag.None or TrackFlag.Green))) continue;
            if(call.Order is PaceOrder order && (!CanGiveOrder || race.Order!=order ||
                call.Cue=="building" && !race.QualifyingQueued)) continue;
            if(call.Cue is "stintlaps" or "stintreply" && remainingLaps==0) continue;
            if(call.Cue is "softpush" or "pushing" or "pacepush" or "pacequali" or "onit" &&
                (race.Order==PaceOrder.Conserve || race.ManagingHeat || race.PitRequested || race.NeedsRecovery)) continue;
            activeCue=call.Cue;
            activeSection=call.Section;
            speaker=call.Driver?"DRIVER":"PIT WALL";
            transmission=call.Text;
            string keys="";
            timingCall=call.Reading.Length>0;
            if(call.Cue.Length>0)
            {
                var take=sound.ChooseDialogue(call.Cue,activeSection.Length>0);
                // "Rain again" only fits a returning shower. The other
                // takes work for both the first rainfall and a later one.
                if(!announcedRain && take.Key=="rainreturn_3") take=sound.ChooseDialogue(call.Cue);
                transmission=take.Caption.TrimEnd(',');
                keys=take.Key;
                if(call.Turn>0)
                {
                    var prefix=sound.TurnPrefix(call.Cue);
                    string digits=call.Turn.ToString(CultureInfo.InvariantCulture);
                    if(call.Turn>=60) digits=string.Join(" ",digits.ToCharArray());
                    transmission=$"{prefix.Caption} {call.Turn} · {transmission}";
                    keys=$"{prefix.Key} {digits} {keys}";
                }
                if(timingCall)
                {
                    transmission+="  ·  "+call.Text;
                    keys+=" "+call.Reading;
                }
            }
            playtest?.Write("radio",speaker+" · "+(activeSection.Length>0?activeSection+" · ":"")+transmission+" · "+keys);
            messagePriority=call.Priority;
            radioTime=1.94f;
            voiceDeadline=0;
            if(!muted && !racePaused && teamVoice && keys.Length>0)
            {
                radioTime=Math.Max(radioTime,sound.Transmit(keys,call.Driver?DriverSpeaker:EngineerSpeaker,call.Driver)+.08f);
                // Recovery has a fixed garage cut. Even the longest three
                // welfare takes must leave time for dispatch before the cut.
                voiceDeadline=radioTime+(call.Priority==3?.45f:.65f);
            }
            return;
        }
        messagePriority=0;
        activeSection=activeCue="";
        timingCall=false;
    }

    // Keep a single live marshal notice ahead of the normal queue. A
    // released yellow must never play after a longer pit exchange, and
    // a red-flag welfare check must always finish uninterrupted.
    bool TakeRadioCall(out RadioCall call)
    {
        if(pendingMarshal.Length>0 && messagePriority<3)
        {
            string cue=pendingMarshal;
            pendingMarshal="";
            if(cue=="clearagain" ? race.Flag is TrackFlag.Green or TrackFlag.None :
                race.Flag is TrackFlag.Yellow or TrackFlag.DoubleYellow)
            {
                call=new("",cue,false,2,"",null);
                return true;
            }
        }
        return radioQueue.TryDequeue(out call);
    }

    void MarshalCall(string cue)
    {
        pendingMarshal=cue;
        if(messagePriority>=3) return;
        bool superseded=cue!="clearagain" && (activeCue=="clearagain" ||
            activeCue.StartsWith("double",StringComparison.Ordinal) || activeCue.StartsWith("yellow",StringComparison.Ordinal));
        if(messagePriority==2 && !timingCall && radioTime>0 && !superseded) return;
        if(messagePriority<2 || timingCall) radioQueue.Clear();
        if(radioTime>0) sound.StopVoice();
        radioTime=0;
        NextCall();
    }

    bool ClearRadio => radioTime<=0 && radioQueue.Count==0 && pendingMarshal.Length==0;

    void ReportTruckBrakes()
    {
        // Re-evaluate the live state after a higher-priority transmission.
        // A completed refill rearms both tank warnings, even at 8x playback.
        if(!race.SprayLow) reportedSpray=0;
        if(!ClearRadio || practice!=null || multiplier!=1 || changingWeather || inRecovery ||
           race.NeedsRecovery || race.StagingCrash || race.FinishRequested || race.Speed<5 ||
           race.ArrivingAtPit || race.ServiceRemaining>0 || race.Flag is not (TrackFlag.None or TrackFlag.Green)) return;
        int reserve=race.SprayWater<=0?2:race.SprayLow?1:0;
        if(reserve>reportedSpray)
        {
            reportedSpray=reserve;
            Radio("",reserve==2?"sprayout":"spraylow",priority:2);
        }
        else if(race.BrakeHot!=reportedBrakeHeat)
        {
            reportedBrakeHeat=race.BrakeHot;
            if(reportedBrakeHeat || reserve==0)
                Radio("",reportedBrakeHeat?"brakehot":"brakeclear");
        }
    }

    void RadioFrame(float dt)
    {
        flagCooldown=Math.Max(0,flagCooldown-dt);
        radioTime=Math.Max(0,radioTime-dt);
        // The mixer can lag the frame clock. Let the final consonant and
        // squelch finish before a routine reply. The deadline bounds a stalled
        // audio driver. Urgent calls still preempt through Radio / MarshalCall.
        // A stalled mixer might resume after we release the channel. Retire
        // its playback too, or an old driver's voice can survive a takeover.
        if(voiceDeadline>0 && dt>=voiceDeadline && sound.SpeechPlaying) sound.StopVoice();
        voiceDeadline=Math.Max(0,voiceDeadline-dt);
        if(radioTime<=0 && voiceDeadline>0 && !muted && teamVoice && sound.SpeechPlaying)
            radioTime=Math.Min(.04f,voiceDeadline);
        if(radioTime<=0) NextCall();
        sound.MixVoice(dt);
        lessonCooldown=Math.Max(0,lessonCooldown-dt);
        lessonExpiry=Math.Max(0,lessonExpiry-dt);
        if(lessonWasAI!=race.AutoDrive || changingWeather || race.PitRequested || race.NeedsRecovery ||
            race.StagingCrash || multiplier!=1 || race.Flag is not (TrackFlag.Green or TrackFlag.None))
            lessonExpiry=0;
        adviceCooldown=Math.Max(0,adviceCooldown-dt);
        heatAdviceCooldown=Math.Max(0,heatAdviceCooldown-dt);
        weatherQuiet=Math.Max(0,weatherQuiet-dt);
        if(!race.ManagingHeat || race.PitRequested || race.NeedsRecovery) heatAdvicePending=false;
        if(multiplier!=1 || adviceCooldown>0 || !race.CorrectingLine) observedCorrection=race.CorrectionNumber;
        if(carClass==CarClass.Truck) ReportTruckBrakes();
        if(practice!=null || multiplier!=1 || inRecovery || race.NeedsRecovery || race.StagingCrash || race.PitRequested ||
            race.FinishRequested || race.Speed<12 || race.Flag is not (TrackFlag.None or TrackFlag.Green)) return;
        // A flag or a lap call may own the channel when the warning first
        // appears. Speak only if the advice is still relevant at handover.
        if(heatAdvicePending && ClearRadio && heatAdviceCooldown<=0 && race.Flag==TrackFlag.None)
        {
            heatAdvicePending=false;
            heatAdviceCooldown=40;
            Radio("","heat");
            Radio("","cooldown",true);
            return;
        }
        if(observedCorrection!=race.CorrectionNumber && ClearRadio && !race.ManagingHeat)
        {
            observedCorrection=race.CorrectionNumber;
            // Never play a push instruction on an out-lap. A steering-only
            // correction has a visual tip but no matching recorded phrase.
            bool pushing=race.Order is PaceOrder.Push or PaceOrder.Qualifying ||
                race.Order==PaceOrder.Plan && program is RunPlan.Push or RunPlan.Qualifying;
            string cue=race.Correction switch {
                LineAdvice.ColdTyres when race.WindowTemp<78=>"cold",
                LineAdvice.Throttle when race.FlyingLap && pushing=>"softpush",
                LineAdvice.BrakeEntry when race.FlyingLap=>"linecoach",
                _=>""
            };
            if(cue!="")
            {
                adviceCooldown=28;
                Radio("",cue);
                Radio("",cue=="linecoach"?"linecopy":"heard",true,correction:observedCorrection);
                return;
            }
        }
        // The pit-exit light can still be green during a cold merge.
        // Routine coaching and weather calls wait until it clears.
        if(race.Flag!=TrackFlag.None) return;
        // A static dry run can still start on wet tyres or intermediates.
        if(WeatherAdvice()) return;
        if(SpeakLesson()) return;
        if(OfferSurfaceAdvice()) return;
        tyreCheckDelay-=dt;
        if(tyreCheckDelay>0 && ClearRadio && !race.ManagingHeat && !race.CorrectingLine)
            OfferLineAdvice();
        if(tyreCheckDelay>0 || !ClearRadio || race.WindowTemp>105) return;
        tyreCheckDelay=95;
        Radio("","asktyres",true);
        Radio("",race.WindowTemp<78?"cold":"window");
    }

    void TyreReport(bool hot)
    {
        if(inRecovery || race.NeedsRecovery || race.StagingCrash || race.Phase is "PIT BOX" or "SERVICE") return;
        tyreCheckDelay=65;
        bool warned=!heatAdvicePending && heatAdviceCooldown>0;
        heatAdvicePending=hot;
        if(!hot && warned && ClearRadio && multiplier==1 && race.WindowTemp>70) Radio("","tempsdown");
    }

    bool CanGiveOrder=>OrderAvailable && !racePaused;
    bool OrderAvailable=>practice==null && race.AutoDrive && !inRecovery && !race.NeedsRecovery &&
        !race.PitRequested && !race.FinishRequested && race.Phase!="SERVICE" && race.Damage==0 && !race.StagingCrash;

    void GiveOrder(PaceOrder command,bool fromPlan=false)
    {
        if(!CanGiveOrder || !race.SetPaceOrder(command)) return;
        if(!fromPlan) StopStrategy();
        if(command==PaceOrder.Qualifying) QualifyingTyres();
        controlsTime=4;
        QueueRedraw();
        playtest?.Write("pace",command+" · "+DrivingContext());
        // Apply the command immediately, but never put it behind an urgent
        // message. Otherwise a superseded instruction could air seconds later.
        if(messagePriority>=2 || race.Flag is TrackFlag.Yellow or TrackFlag.DoubleYellow) return;
        ResetRadio();
        if((race.ManagingHeat || race.WindowTemp>=115) && command is PaceOrder.Push or PaceOrder.Qualifying)
        {
            heatAdvicePending=false;
            Radio("","tyrehold",order:command);
            Radio("","holdreply",true,order:command);
            return;
        }
        var (cue,answer)=command switch
        {
            PaceOrder.Conserve=>("pacecare","manage"),
            PaceOrder.Push=>("pacepush","pushing"),
            PaceOrder.Qualifying when race.QualifyingQueued=>("pacenext","building"),
            PaceOrder.Qualifying=>("pacequali","pushing"),
            _=>("paceplan","understood")
        };
        Radio("",cue,order:command);
        Radio("",answer,true,order:command);
    }

    void DriverTowRadio()
    {
        ResetRadio();
        multiplier=1;
        previewTime=0;
        if(race.Speed>0) Radio("","park",priority:3);
        Brief("Driver requested a flatbed · Current lap cancelled");
    }

    void FlagCall(TrackFlag flag)
    {
        if(flag is TrackFlag.Red or TrackFlag.Black or TrackFlag.Chequered || race.Phase is "PIT BOX" or "SERVICE")
        {
            underCaution=false;
            pendingMarshal="";
        }
        if(flag==TrackFlag.Red)
        {
            if(race.DriverRequestedTow || race.ParkedByEngineer)
            {
                // Only confirm dispatch. There was no accident to check on.
                Radio("","flatbed",priority:3);
                return;
            }
            ResetRadio();
            multiplier=1;
            if(race.ThermalFailure)
            {
                // This stoppage has no new impact, even if an earlier hit
                // damaged the radiator. Replace any previous box advice.
                Radio("","red",priority:3);
                Radio("","parkreply",true,3);
                Radio("","flatbed",priority:3);
                return;
            }
            // Leave room for the hit itself. Ask once, even if several
            // components broke in the same physics step.
            messagePriority=3;
            radioTime=.48f;
            transmission=speaker="";
            bool heavy=race.ImpactSpeed>=18 && !race.KerbFailure;
            Radio("","red",priority:3);
            Radio("",heavy?"impactcheck":"checkdriver",priority:3);
            Radio("",heavy?"impactreply":"okay",true,3);
            // Dispatch even when the player owns the radio and gives no reply.
            Radio("","flatbed",priority:3);
            if(race.HasLostWheel || race.HasHangingWheel || race.SuspensionBroken)
                Radio("",race.HasLostWheel?"wheelgone":"suspension",true,3);
            // Some takes acknowledge hearing the driver's voice.
            if(DriverOnRadio) Radio("","takecare",priority:3);
            return;
        }
        if(flag is TrackFlag.Yellow or TrackFlag.DoubleYellow)
        {
            if(!race.DriverRequestedTow && !race.ParkedByEngineer && (!underCaution || flag==TrackFlag.DoubleYellow))
            {
                underCaution=true;
                MarshalCall((flag==TrackFlag.DoubleYellow?"double":"yellow")+race.YellowSector);
            }
            return;
        }
        if(race.NeedsRecovery) return;
        if(underCaution && flag is TrackFlag.Green or TrackFlag.None)
        {
            underCaution=false;
            MarshalCall("clearagain");
            return;
        }
        if(flag==TrackFlag.Chequered) Radio("","finish",priority:2);
        else if(flag==TrackFlag.Black) Radio("","black",priority:3);
        else if(!race.PitRequested && flagCooldown<=0 && flag==TrackFlag.Warning && race.FlyingLap && !race.LapValid)
        {
            Radio("","limits",priority:2);
            flagCooldown=9;
        }
    }

    // Use the very same truncation to milliseconds as the timing tower.
    static string SpokenTime(float value,bool lap)
    {
        var time=TimeSpan.FromMilliseconds(ClockMs(value));
        int m=(int)time.TotalMinutes, s=time.Seconds, ms=time.Milliseconds;
        string Prefix(int n)=> n<60?n.ToString():string.Join(" ",n.ToString().ToCharArray());
        string minutes=lap || m>0 ? Prefix(m)+" "+(s<10?"0 ":""):"";
        return $"{minutes}{s} point {ms/100} {ms/10%10} {ms%10}";
    }
    // Compare the displayed milliseconds. A difference hidden below the
    // tower's precision must never turn a tied time into a spoken record.
    static long ClockMs(float seconds)=>LapClock.Milliseconds(seconds);

    void ReadClock(string cue,float time,bool lap,int priority=1)
    {
        Radio(TimeLabel(time),cue,priority:priority,reading:SpokenTime(time,lap));
    }

    void ReportTime(int i)
    {
        var status=race.LatestStatus[i];
        // The new lap can be valid even if the previous one was cut short.
        if(i==2 && !race.LastCrossingTimed && CanAnnounceFlyingLap)
        {
            Radio("","startlap");
            return;
        }
        if(status is SplitStatus.Partial or SplitStatus.Empty or SplitStatus.Invalid) return;
        bool finish=!changingWeather && i==2 && race.LastCrossingTimed;
        bool first=reportedBest==0;
        bool fastest=finish && !first && ClockMs(race.LastLap)<ClockMs(reportedBest);
        if(finish) reportedBest=race.BestLap;
        if(race.PitRequested || race.NeedsRecovery || race.StagingCrash || messagePriority>=3) return;

        float time=race.LatestSectors[i], reference=OwnerBest[i+1];
        bool practice=changingWeather || status==SplitStatus.Practice;
        long splitDelta=ClockMs(time)-ClockMs(reference);
        string split=practice?"training":reference<=0 || Math.Abs(splitDelta)<60?"sector":splitDelta<0?"strong":"slow";
        string cue=split+(i+1);
        if(finish)
        {
            // Records are written after the split callback, so times.Best
            // still contains the previous personal best for this car.
            float record=OwnerBest[0];
            long delta=ClockMs(race.LastLap)-ClockMs(record);
            bool best=record>0 && delta<0;
            string title=first ? (best?"firstrecord":"firsttime") : best?"lapbest":fastest?"sessionbest":
                record<=0?"laptime":delta<100?"closetime":delta>600?"offpace":"laptime";
            int priority=first || best || fastest ? 2:1;
            if(messagePriority>=2 && !timingCall) return;
            bool dialogue=multiplier==1 && race.LastLap>35;
            if(dialogue && priority==1 && ClearRadio)
                Radio("",race.Lap%2==0?"asktime":"askpace",true);
            ReadClock(title,race.LastLap,true,priority);
            if(multiplier==1) ReadClock(cue,time,false,priority);
            if(dialogue)
            {
                string answer=best || fastest?"thanks":first?"banked":delta>600 && race.Order!=PaceOrder.Conserve?"onit":"heard";
                Radio("",answer,true,priority);
            }
            return;
        }

        // Do not announce a partial out-lap or give a provisional split
        // record status. Full practice sectors have their own spoken prefix.
        if(multiplier!=1 || messagePriority>=2) return;
        ReadClock(cue,time,false);
        if(i==2 && practice && race.Lap>1 && race.LatestStatus[0]==SplitStatus.Practice &&
            race.LatestStatus[1]==SplitStatus.Practice)
            ReadClock("practice",race.LatestSectors[0]+race.LatestSectors[1]+time,true);
        if(!practice && split=="strong" && race.Lap%2==i) Radio("","heard",true);
        else if(!practice && split=="slow" && race.Lap%3==i) Radio("","onit",true);
    }

    int captionMode=2, captionSize;
    bool captionContrast;
    int CaptionPixels => captionSize switch { 1=>18, 2=>22, _=>14 };

    // Keep marshal instructions legible independently of the radio channel.
    // Timing stays textual on a clean feed, without restoring the tower.
    void DrawCleanCaptions()
    {
        if(captionMode!=2) return;
        var flag=previewTime>0 ? sampleFlag : race.Flag;
        int px=CaptionPixels;
        if(flag!=TrackFlag.None)
        {
            var data=Signals[(int)flag];
            string title=FlagTitle(flag);
            string instruction=FlagInstruction(flag);
            float width=Math.Max(Measure(title,px,bold),Measure(instruction,px,medium))+82;
            float y=controlsTime>0?72:22;
            Glass(24,y,width,px*2+32,1,captionContrast?1:.81f);
            FlagTile(36,y+px+4,flag);
            Label(title,86,y+px*.5f+11,px,new Color(data.Colour),bold);
            Label(instruction,86,y+px*1.5f+20,px,White,medium);
        }
        DrawRadio(24,Size.Y-(controlsTime>0?248:90),clean:true);
    }

    Rect2 radioBounds;
    readonly List<string> radioLines=new();
    string radioText="";
    float radioRoom,radioTextWidth;
    int radioPixels;
    Rect2 RadioLayout(float x,float y,float viewportWidth,bool clean,float paceTop=float.PositiveInfinity)
    {
        int px=CaptionPixels;
        // Keep the camera's centre clear, even for long coaching calls.
        // Wrap once per message or resize, preserving the complete lap time.
        float room=Math.Clamp(viewportWidth*.33f,312,480)-28;
        if(radioText!=transmission || radioRoom!=room || radioPixels!=px)
        {
            radioText=transmission;
            radioRoom=room;
            radioPixels=px;
            radioLines.Clear();
            string rest=transmission;
            radioTextWidth=Measure(rest,px,bold);
            float remaining=radioTextWidth;
            while(remaining>room)
            {
                int cut=rest.LastIndexOf(' ');
                while(cut>0 && Measure(rest[..cut],px,bold)>room)
                    cut=rest.LastIndexOf(' ',cut-1);
                if(cut<=0) break;
                radioLines.Add(rest[..cut]);
                rest=rest[(cut+1)..].TrimStart();
                remaining=Measure(rest,px,bold);
            }
            radioLines.Add(rest);
        }
        float width=Math.Clamp(radioTextWidth+28,clean?312:296,room+28);
        float height=44+px+(radioLines.Count-1)*(px+5);
        // Practice calls sit below the turn header and wrap downwards.
        if(practice!=null && !inRecovery) return new(x,y,width,height);
        // The middle pace controls sit a little higher than the buttons
        // at the edges. Keep enlarged captions above the whole row.
        float bottom=!inRecovery && !clean?Math.Min(y+58,paceTop-8):y+58;
        return new(x,bottom-height,width,height);
    }

    void DrawRadio(float x,float y,bool clean=false)
    {
        if(captionMode==0 || radioTime<=0 || transmission.Length==0) return;
        int px=CaptionPixels;
        // Keep the GT caption and ghost in place when the controls fade.
        bool reserveRow=GtOnboard || (controlsTime>0 && CanGiveOrder);
        float paceTop=reserveRow?Size.Y-177:float.PositiveInfinity;
        radioBounds=RadioLayout(x,y,Size.X,clean,paceTop);
        // A tall caption reaches the GT side mirror. Nest it beside the
        // glass, below the horizon and above the wheel's shift lights.
        if(GtOnboard && !clean && !inRecovery && practice==null && radioBounds.Position.Y<Size.Y*.68f)
            radioBounds.Position=new(Math.Max(24,Size.X*.5f-Size.Y*.48f),Size.Y*.70f-radioBounds.Size.Y);
        x=radioBounds.Position.X;
        y=radioBounds.Position.Y;
        float width=radioBounds.Size.X,height=radioBounds.Size.Y;
        Glass(x,y,width,height,captionContrast?1:.92f,captionContrast?1:.7f);
        bool released=activeCue=="pitgo" && !captionContrast;
        Color accent=released?new Color(Signals[(int)TrackFlag.Green].Colour):High;
        Icon("sound",new(x+20,y+18),captionContrast?White:accent,16);
        Label(speaker,x+37,y+18,px/2+5,released?accent:White,bold);
        if(activeSection.Length>0)
            Label(activeSection,x+width-103,y+18,px/2+5,White,bold,1);
        else if((clean || practice!=null && hudHidden && !inRecovery) && race.SectorStatus!=SplitStatus.Empty)
            Label($"SECTOR {race.Sector}",x+width-103,y+18,px/2+5,White,bold,1);
        for(int i=0;i<19;i++)
        {
            float dy=1.2f+4*Math.Abs(MathF.Sin(i*2.7f+radioTime*13));
            Line(x+width-91+i*4,y+18-dy,x+width-91+i*4,y+18+dy,accent,2);
        }
        for(int i=0;i<radioLines.Count;i++)
            Label(radioLines[i],x+13,y+33+px*.5f+i*(px+5),px,White,bold);
    }
}
