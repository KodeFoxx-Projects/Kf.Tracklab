using System;
using System.Collections.Generic;
using static System.FormattableString;

namespace TrackLab;
public partial class Studio
{
    readonly HashSet<int> vTurns=new();
    readonly Dictionary<int,int> sectionEnds=new();
    readonly Dictionary<(int knot,bool ai),int> discussed=new();
    int nextTechniqueTick;
    string techniqueNote="";

    // Match the advice to evidence from this layout, class, water and compound.
    // The human's clean comparison pass need not have qualified as a lesson.
    static (string cue,string evidence,int priority) AdviceFor(CornerLesson? lesson,bool ai,bool vPlan,bool tight,bool flowing)
    {
        // A faster section can contain a slower corner. Never cite one of
        // those individual splits as proof that the linked line worked.
        if(lesson is {Active:true,Linked:{} link})
            return link.Verified?(ai?"sendline":"pastdrive",
                Invariant($"You gained {link.HumanGain:F3} s · AI test gained {link.ReplayGain:F3} s"),5):("", "",0);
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
        ApproachAdvice(layout.StartDistance+race.Progress,race.Speed);
    }

    void ApproachAdvice(float here,float speed)
    {
        int selected=-1,priority=0,through=-1;
        string cue="",note="";
        float nearest=float.MaxValue;
        for(int k=0;k<apexDistance.Length;k++)
        {
            if(layout.TurnNumber(k)==0) continue;
            var lesson=coach?.Lesson(k);
            int entry=k,end=-1;
            if(lesson is {Active:true,Linked:{} link})
            {
                if(k!=link.Last || !link.Verified || layout.TurnNumber(link.First)==0) continue;
                entry=link.First;
                end=link.Last;
            }
            float metres=(apexDistance[entry]-here+layout.Length*2)%layout.Length;
            float seconds=metres/speed;
            if(seconds is <5 or >8.5f) continue;
            var advice=AdviceFor(lesson,race.AutoDrive,race.UsesVLine(k),vTurns.Contains(k),layout.Radii[k]>=100);
            if(!race.AutoDrive && advice.priority<=2 && sectionEnds.TryGetValue(entry,out int exit))
            {
                // A geometry suggestion, never a claim of a measured gain.
                end=exit;
                advice=("compromise","Try straightening the middle for a quicker exit",2);
            }
            if(!NewAdvice(entry,race.AutoDrive,advice.priority) || advice.priority<priority ||
               advice.priority==priority && metres>=nearest) continue;
            (cue,note,priority)=advice;
            selected=entry; through=end; nearest=metres;
        }
        if(selected<0) return;
        discussed[(selected,race.AutoDrive)]=priority;
        nextTechniqueTick=runTick+120*30;
        string section=through>=0?LinkedSection.TurnLabel(layout,selected,through):"";
        string target=through>=0?section:$"Turn {layout.TurnNumber(selected)}";
        techniqueNote=$"{target} · {note}";
        Brief(techniqueNote);
        // A routine sector split can wait until the engineer finishes.
        // Pit instructions and safety calls still interrupt immediately.
        Radio("",cue,turn:layout.TurnNumber(selected),section:section);
    }
}
