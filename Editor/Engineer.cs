using Godot;
using System;
using System.Collections.Generic;

namespace TrackLab;
public partial class Studio
{
    readonly record struct RadioCall(string Caption,string Keys,bool Driver,int Priority);
    readonly Queue<RadioCall> radioQueue=new();
    float flagCooldown;
    int messagePriority;
    void ResetRadio()
    {
        radioQueue.Clear();
        sound.StopVoice();
        flagCooldown=radioTime=messagePriority=0;
    }
    void Radio(string text,string keys="",bool fromDriver=false,int priority=1)
    {
        if(priority==0 && (radioTime>0 || radioQueue.Count>0)) return;
        // A crash supersedes pace notes. Keep the driver's response in order.
        if(priority>messagePriority)
        {
            radioQueue.Clear();
            if(radioTime>0) { sound.StopVoice(); radioTime=0; }
        }
        if(radioQueue.Count>=4) return;
        radioQueue.Enqueue(new(text,keys,fromDriver,priority));
        playtest?.Write("radio",(fromDriver?"DRIVER":"PIT WALL")+" · "+text+" · "+keys);
        if(radioTime<=0) NextCall();
    }
    void NextCall()
    {
        if(!radioQueue.TryDequeue(out var call)) { messagePriority=0; return; }
        speaker=call.Driver?"DRIVER":"PIT WALL";
        transmission=call.Caption;
        messagePriority=call.Priority;
        radioTime=1.94f;
        if(!muted && !racePaused && teamVoice && call.Keys.Length>0)
            radioTime=Math.Max(radioTime,sound.Transmit(call.Keys,call.Driver?femaleDriver:femaleEngineer,call.Driver)+.08f);
    }
    void RadioFrame(float dt)
    {
        flagCooldown=Math.Max(0,flagCooldown-dt);
        radioTime=Math.Max(0,radioTime-dt);
        if(radioTime<=0) NextCall();
        sound.MixVoice(dt);
    }
    void FlagCall(TrackFlag flag)
    {
        if(flag==TrackFlag.Red)
        {
            Radio("Red flag. Stop the car.","red",priority:3);
            Radio("Recovery is on the way.","recovery",priority:3);
            return;
        }
        if(race.NeedsRecovery) return;
        if(flag==TrackFlag.Chequered) Radio("Chequered flag. Bring it home.","finish",priority:2);
        else if(flag==TrackFlag.Black) Radio("Black flag. Return to the pits.","black",priority:2);
        else if(flagCooldown<=0 && radioTime<=0 && !race.PitRequested)
        {
            switch(flag)
            {
                case TrackFlag.Yellow: Radio("Yellow flag. Slow down.","yellow"); break;
                case TrackFlag.DoubleYellow: Radio("Double yellow. Prepare to stop.","double"); break;
                case TrackFlag.Green when race.Lap>0: Radio("Green flag. Track is clear.","green"); break;
                case TrackFlag.Warning when race.Lap>=2 && !race.LapValid: Radio("Track limits. Lap invalid.","limits"); break;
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
    void ReportTime(int i)
    {
        if(race.PitRequested || race.NeedsRecovery) return;
        if(i==2 && race.LastCrossingTimed)
        {
            bool best=times.Best[0]<=0 || race.LastLap<times.Best[0];
            bool session=race.LastLap==race.BestLap;
            string title=best?"Personal best":session?"Session best":"Lap time";
            string cue=best?"lapbest":session?"sessionbest":"laptime";
            Radio(title+"  ·  "+TimeLabel(race.LastLap),cue+" "+SpokenTime(race.LastLap,true),priority:best || session ? 2:1);
            return;
        }
        if(race.LatestStatus[i]!=SplitStatus.Provisional || times.Best[i+1]<=0 || multiplier>2) return;
        float delta=race.LatestSectors[i]-times.Best[i+1];
        float magnitude=Math.Abs(delta);
        if(magnitude<.06f || magnitude>=60) return;
        string word=delta>0?"lost":"gained";
        Radio($"S{i+1}  ·  {word} "+Number(MathF.Truncate(magnitude*1000)/1000,"0.000")+" s",
            $"sector{i+1} {word} {SpokenTime(magnitude,false)} seconds",priority:0);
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
