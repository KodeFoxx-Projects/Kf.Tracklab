using Godot;
using System;
using System.Collections.Generic;

namespace TrackLab;
public partial class Studio
{
    readonly record struct RadioCall(string Text,string Cue,bool Driver,int Priority,
        string Reading,PaceOrder? Order);
    readonly Queue<RadioCall> radioQueue=new();
    float flagCooldown,tyreCheckDelay,reportedBest;
    int messagePriority;
    bool timingCall, lineAdvicePending, wasCorrecting, heatAdvicePending;
    float heatAdviceCooldown;
    float adviceCooldown;

    void ResetRadio()
    {
        radioQueue.Clear();
        sound.StopVoice();
        flagCooldown=radioTime=messagePriority=0;
        timingCall=false;
    }

    void RadioCheck()
    {
        reportedBest=0;
        tyreCheckDelay=14;
        lineAdvicePending=wasCorrecting=false;
        heatAdvicePending=false;
        heatAdviceCooldown=adviceCooldown=0;
        Radio("","check");
        Radio("","readback",true);
    }

    void Radio(string text,string keys="",bool fromDriver=false,int priority=1,
        string reading="",PaceOrder? order=null)
    {
        if(priority<messagePriority || (priority==0 && (radioTime>0 || radioQueue.Count>0))) return;
        // A crash supersedes pace notes. Pit and safety calls also displace
        // a record announcement, but never interrupt their own driver's reply.
        if(priority>messagePriority || priority==2 && timingCall && reading.Length==0 && !fromDriver)
        {
            radioQueue.Clear();
            if(radioTime>0) { sound.StopVoice(); radioTime=0; }
        }
        if(radioQueue.Count>=4) return;
        radioQueue.Enqueue(new(text,keys,fromDriver,priority,reading,order));
        if(radioTime<=0) NextCall();
    }

    void NextCall()
    {
        while(radioQueue.TryDequeue(out var call))
        {
            if(call.Order is PaceOrder order && (!CanGiveOrder || race.Order!=order ||
                call.Cue=="building" && !race.QualifyingQueued)) continue;
            speaker=call.Driver?"DRIVER":"PIT WALL";
            transmission=call.Text;
            string keys="";
            timingCall=call.Reading.Length>0;
            if(call.Cue.Length>0)
            {
                var take=sound.ChooseDialogue(call.Cue);
                transmission=take.Caption.TrimEnd(',');
                keys=take.Key;
                if(timingCall)
                {
                    transmission+="  ·  "+call.Text;
                    keys+=" "+call.Reading;
                }
            }
            playtest?.Write("radio",speaker+" · "+transmission+" · "+keys);
            messagePriority=call.Priority;
            radioTime=1.94f;
            if(!muted && !racePaused && teamVoice && keys.Length>0)
                radioTime=Math.Max(radioTime,sound.Transmit(keys,call.Driver?femaleDriver:femaleEngineer,call.Driver)+.08f);
            return;
        }
        messagePriority=0;
        timingCall=false;
    }

    bool ClearRadio => radioTime<=0 && radioQueue.Count==0;
    void RadioFrame(float dt)
    {
        flagCooldown=Math.Max(0,flagCooldown-dt);
        radioTime=Math.Max(0,radioTime-dt);
        if(radioTime<=0) NextCall();
        sound.MixVoice(dt);
        adviceCooldown=Math.Max(0,adviceCooldown-dt);
        heatAdviceCooldown=Math.Max(0,heatAdviceCooldown-dt);
        if(!race.ManagingHeat || race.PitRequested || race.NeedsRecovery) heatAdvicePending=false;
        if(!race.CorrectingLine) lineAdvicePending=false;
        else if(!wasCorrecting && adviceCooldown==0) lineAdvicePending=true;
        wasCorrecting=race.CorrectingLine;
        if(multiplier!=1 || inRecovery || race.NeedsRecovery || race.StagingCrash || race.PitRequested ||
            race.FinishRequested || race.Speed<12 || race.Flag!=TrackFlag.None) return;
        // A flag or a lap call may own the channel when the warning first
        // appears. Speak only if the advice is still relevant at handover.
        if(heatAdvicePending && ClearRadio && heatAdviceCooldown<=0)
        {
            heatAdvicePending=false;
            heatAdviceCooldown=40;
            Radio("","heat");
            Radio("","cooldown",true);
            return;
        }
        if(lineAdvicePending && ClearRadio && !race.ManagingHeat)
        {
            lineAdvicePending=false;
            adviceCooldown=28;
            Radio("","linecoach");
            Radio("","linecopy",true);
            return;
        }
        tyreCheckDelay-=dt;
        if(tyreCheckDelay>0 || !ClearRadio || race.TyreTemp>105) return;
        tyreCheckDelay=95;
        Radio("","asktyres",true);
        Radio("",race.TyreTemp<78?"cold":"window");
    }

    void TyreReport(bool hot)
    {
        if(inRecovery || race.NeedsRecovery || race.StagingCrash || race.Phase is "PIT BOX" or "SERVICE") return;
        tyreCheckDelay=65;
        bool warned=!heatAdvicePending && heatAdviceCooldown>0;
        heatAdvicePending=hot;
        if(!hot && warned && ClearRadio && multiplier==1 && race.TyreTemp>70) Radio("","tempsdown");
    }

    bool CanGiveOrder=>race.AutoDrive && !racePaused && !inRecovery && !race.NeedsRecovery &&
        !race.PitRequested && !race.FinishRequested && race.Phase!="SERVICE" && race.Damage==0 && !race.StagingCrash;

    void GiveOrder(PaceOrder command)
    {
        if(!CanGiveOrder || !race.SetPaceOrder(command)) return;
        controlsTime=4;
        QueueRedraw();
        playtest?.Write("pace",command+" · "+DrivingContext());
        // Apply the command immediately, but never put it behind an urgent
        // message. Otherwise a superseded instruction could air seconds later.
        if(messagePriority>=2 || race.Flag is TrackFlag.Yellow or TrackFlag.DoubleYellow) return;
        ResetRadio();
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

    void FlagCall(TrackFlag flag)
    {
        if(flag==TrackFlag.Red)
        {
            Radio("","red",priority:3);
            Radio("","recovery",priority:3);
            return;
        }
        if(race.NeedsRecovery) return;
        if(flag==TrackFlag.Chequered) Radio("","finish",priority:2);
        else if(flag==TrackFlag.Black) Radio("","black",priority:3);
        else if(!race.PitRequested && (flagCooldown<=0 || flag==TrackFlag.DoubleYellow))
        {
            switch(flag)
            {
                case TrackFlag.Yellow: Radio("","yellow",priority:2); break;
                case TrackFlag.DoubleYellow: Radio("","double",priority:2); break;
                case TrackFlag.Green when race.Lap>0 && ClearRadio: Radio("","green"); break;
                case TrackFlag.Warning when race.FlyingLap && !race.LapValid: Radio("","limits",priority:2); break;
                default: return;
            }
            flagCooldown=9;
        }
    }

    // Use the very same truncation to milliseconds as the timing tower.
    static string SpokenTime(float value,bool lap)
    {
        var time=TimeSpan.FromSeconds(value);
        int m=(int)time.TotalMinutes, s=time.Seconds, ms=time.Milliseconds;
        string Prefix(int n)=> n<60?n.ToString():string.Join(" ",n.ToString().ToCharArray());
        string minutes=lap || m>0 ? Prefix(m)+" "+(s<10?"0 ":""):"";
        return $"{minutes}{s} point {ms/100} {ms/10%10} {ms%10}";
    }
    // Compare the displayed milliseconds. A difference hidden below the
    // tower's precision must never turn a tied time into a spoken record.
    static long ClockMs(float seconds)=>TimeSpan.FromSeconds(seconds).Ticks/TimeSpan.TicksPerMillisecond;

    void ReadClock(string cue,float time,bool lap,int priority=1)
    {
        Radio(TimeLabel(time),cue,priority:priority,reading:SpokenTime(time,lap));
    }

    void ReportTime(int i)
    {
        var status=race.LatestStatus[i];
        if(status is SplitStatus.Partial or SplitStatus.Empty or SplitStatus.Invalid) return;
        bool finish=i==2 && race.LastCrossingTimed;
        bool first=reportedBest==0;
        bool fastest=finish && !first && ClockMs(race.LastLap)<ClockMs(reportedBest);
        if(finish) reportedBest=race.BestLap;
        if(race.PitRequested || race.NeedsRecovery || race.StagingCrash || messagePriority>=3) return;

        float time=race.LatestSectors[i], reference=times.Best[i+1];
        bool practice=status==SplitStatus.Practice;
        long splitDelta=ClockMs(time)-ClockMs(reference);
        string split=practice?"training":reference<=0 || Math.Abs(splitDelta)<60?"sector":splitDelta<0?"strong":"slow";
        string cue=split+(i+1);
        if(finish)
        {
            // Records are written after the split callback, so times.Best
            // still contains the previous personal best for this car.
            float record=times.Best[0];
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
                string answer=best || fastest?"thanks":first?"banked":delta>600?"onit":"heard";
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
        if(i==2 && race.FlyingLap) Radio("","startlap");
        else if(!practice && split=="strong" && race.Lap%2==i) Radio("","heard",true);
        else if(!practice && split=="slow" && race.Lap%3==i) Radio("","onit",true);
    }

    void DrawRadio(float x,float y)
    {
        if (radioTime<=0 || transmission.Length==0) return;
        float width=Math.Max(296,Measure(transmission,14,bold)+28);
        Glass(x,y,width,58,.92f,.65f);
        Icon("sound",new(x+20,y+18),High,16);
        Label(speaker,x+37,y+18,11,White,bold);
        for(int i=0;i<19;i++)
        {
            float dy=1.2f+4*Math.Abs(MathF.Sin(i*2.7f+radioTime*13));
            Line(x+width-91+i*4,y+18-dy,x+width-91+i*4,y+18+dy,High,2);
        }
        Label(transmission,x+13,y+40,14,White,bold);
    }
}
