using System;
using System.Collections.Generic;
using static System.FormattableString;

namespace TrackLab;
public partial class Studio
{
    readonly HashSet<int> vTurns=new();
    readonly Dictionary<(int knot,bool ai),int> discussed=new();
    int nextTechniqueTick;
    string techniqueNote="";

    // Match the advice to evidence from this layout, class, water and compound.
    // The human's clean comparison pass need not have qualified as a lesson.
    static (string cue,string evidence,int priority) AdviceFor(CornerLesson? lesson,bool ai,bool vPlan,bool tight,bool flowing)
    {
        if(lesson is {Active:true,Human:{} h,Reference:{} a})
        {
            bool exit=lesson.ExitVerified || h.Exit>=a.Exit+1.5f;
            string cue=ai?(exit?"sendexit":"sendline"):
                exit?"pastexit":h.Entry<a.Entry-1.5f?"pastslow":"pastdrive";
            string source=lesson.Simulated?"AI test":"AI";
            string evidence=lesson.ExitVerified?Invariant($"AI test lap gained {lesson.VerifiedLapGain:F3} s"):
                Invariant($"Your line gained {lesson.Gain:F3} s vs {source}");
            return (cue,evidence+Invariant($" · exit {h.Exit*3.6f:F0} vs {a.Exit*3.6f:F0} km/h"),4);
        }
        var measured=lesson?.Simulated==true?lesson.RecordedAI:lesson?.Reference;
        var human=lesson?.ManualBest??lesson?.Human;
        if(!ai && measured!=null && human!=null && measured.Seconds+.02f<human.Seconds &&
            measured.Entry<=human.Entry+Math.Max(2,human.Entry*.05f))
        {
            string cue=measured.Exit>=human.Exit+1.5f?"aiexit":measured.Entry<human.Entry-1.5f?"aibrake":
                measured.Speeds[10]>human.Speeds[10]+1.5f?"aiflow":"airef";
            return (cue,Invariant($"Recorded AI gained {human.Seconds-measured.Seconds:F3} s · exit {measured.Exit*3.6f:F0} vs {human.Exit*3.6f:F0} km/h"),3);
        }
        if(vPlan) return ("vproved","V-line won the AI comparison",3);
        if(!ai && tight) return ("vline","Try a later rotation and a straighter exit",2);
        if(!ai && measured!=null && human==null)
            return ("airef",Invariant($"Recorded AI · {measured.Seconds:F3} s · exit {measured.Exit*3.6f:F0} km/h"),1);
        if(!ai && flowing) return ("flowline","Try a smooth arc through the fast bend",1);
        return ("","",0);
    }

    // Both drivers can learn at the same bend. A generic tip should never
    // prevent us sharing stronger evidence recorded on a subsequent lap.
    bool NewAdvice(int knot,bool ai,int priority) => priority>discussed.GetValueOrDefault((knot,ai));

    void OfferLineAdvice()
    {
        if(!ClearRadio || runTick<nextTechniqueTick || runTick<nextAdviceTick || !race.WithinTrackLimits ||
           race.SectorStatus==SplitStatus.Empty || race.Damage>0 || race.Speed<18 ||
           race.Order==PaceOrder.Conserve || race.Wetness>0 || changingWeather || racePaused) return;
        nextTechniqueTick=runTick+30;
        float here=layout.StartDistance+race.Progress;
        int selected=-1,priority=0;
        string cue="",note="";
        float nearest=float.MaxValue;
        for(int k=0;k<apexDistance.Length;k++)
        {
            if(layout.Radii[k]<=0) continue;
            float metres=(apexDistance[k]-here+layout.Length*2)%layout.Length;
            float seconds=metres/race.Speed;
            if(seconds is <5 or >8.5f) continue;
            var advice=AdviceFor(coach?.Lesson(k),race.AutoDrive,race.UsesVLine(k),vTurns.Contains(k),layout.Radii[k]>=100);
            if(!NewAdvice(k,race.AutoDrive,advice.priority) || advice.priority<priority ||
               advice.priority==priority && metres>=nearest) continue;
            (cue,note,priority)=advice;
            selected=k; nearest=metres;
        }
        if(selected<0) return;
        discussed[(selected,race.AutoDrive)]=priority;
        nextTechniqueTick=runTick+120*30;
        techniqueNote=$"Turn {selected+1} · {note}";
        Brief(techniqueNote);
        // A routine sector split can wait until the engineer finishes.
        // Pit instructions and safety calls still interrupt immediately.
        Radio("",cue,turn:selected+1);
    }
}
