using System;
using System.Collections.Generic;

namespace TrackLab;

// Each pass still has 21 measured samples. The section clock also includes
// the straights between them and the final run-out, never a sum of PBs.
internal sealed record SectionTurn(int Knot,CornerPass Pass);
internal sealed record LinkedSection(SectionTurn[] Turns,float Seconds,float Exit,int TrialLap=-1)
{
    internal int First=>Turns[0].Knot;
    internal int Last=>Turns[^1].Knot;
    internal float Entry=>Turns[0].Pass.Entry;
    internal string Label=>$"T{First+1}–T{Last+1}";
    internal bool Beats(LinkedSection reference,float threshold=.02f) =>
        First==reference.First && Last==reference.Last && (TrialLap<0 || TrialLap==reference.TrialLap) &&
        Entry<=reference.Entry+Math.Max(2,reference.Entry*.05f) &&
        Exit>=reference.Exit-1.5f && Seconds+threshold<reference.Seconds;
}

internal sealed record LinkedResult(int First,int Last,float Entry,float Baseline,float HumanGain,float ReplayGain)
{
    internal bool Verified=>HumanGain>.02f && ReplayGain>.01f;
    internal string Label=>$"T{First+1}–T{Last+1}";
    internal string Verdict(bool active)=>active
        ? $"{Label} · AI adopted · You gained {HumanGain:F3} s · AI gained {ReplayGain:F3} s"
        : $"{Label} · AI kept its line · No repeatable gain through the exit";
}

internal sealed partial class LineCoach
{
    const int MaxTurns=4;
    readonly Dictionary<int,int> previousTurn=new();
    readonly List<(SectionTurn Turn,double Start)> recent=new(MaxTurns);
    // Only the private comparison driver retains its two flying passes.
    readonly Dictionary<(int First,int Last),List<LinkedSection>> sections=new();
    bool watchSections;
    float approachMetres;
    internal int TrialLap { get; set; }=-1;
    internal event Action<int,string>? Interrupted;
    internal IReadOnlyList<LinkedSection> Sections(int first,int last)=>
        sections.TryGetValue((first,last),out var values)?values:Array.Empty<LinkedSection>();

    void ConnectWindows()
    {
        Window? first=null,last=null;
        // Windows were inserted in road order, skipping non-corner handles.
        foreach(var w in windows.Values)
        {
            first??=w;
            if(last!=null) previousTurn[w.Knot]=last.Knot;
            last=w;
        }
        if(first!=null && last!=first) previousTurn[first.Knot]=last!.Knot;
    }

    bool ValidSection(int knot,CornerLesson lesson)
    {
        if(lesson.Linked is {} link &&
            (!windows.ContainsKey(link.First) || !windows.ContainsKey(link.Last) ||
             link.Entry is not (>0 and <150) || link.Baseline is not (>0 and <600) ||
             lesson.Active && (!link.Verified || !lesson.Simulated || lesson.VerifiedLapGain<=.01f ||
               lesson.Human==null || lesson.Reference==null))) return false;
        if(lesson.Proposal is not {} proposal) return true;
        if(lesson.Active || proposal.Turns is not {Length:>=2 and <=MaxTurns} ||
            proposal.Exit is not (>0 and <150) || proposal.Seconds is not (>0 and <600)) return false;
        var seen=new HashSet<int>();
        for(int i=proposal.Turns.Length-1;i>=0;i--)
        {
            var turn=proposal.Turns[i];
            if(turn==null || turn.Knot!=knot || !seen.Add(knot) || turn.Pass?.Valid(half)!=true ||
                !previousTurn.TryGetValue(knot,out knot)) return false;
        }
        return true;
    }

    void CompleteSection(Window w,CornerPass pass,double clear,float exit,bool ai)
    {
        if(onlyKnot>=0 || !previousTurn.TryGetValue(w.Knot,out int previousKnot)) return;
        if(recent.Count>0 && (recent[^1].Turn.Knot!=previousKnot ||
            recent[^1].Start>=w.EntryTime)) recent.Clear();
        if(recent.Count==Math.Min(MaxTurns,windows.Count)) recent.RemoveAt(0);
        recent.Add((new(w.Knot,pass),w.EntryTime));
        if(recent.Count<2) return;
        LinkedSection From(int start)
        {
            var turns=new SectionTurn[recent.Count-start];
            for(int i=0;i<turns.Length;i++) turns[i]=recent[start+i].Turn;
            return new(turns,(float)(clear-recent[start].Start),exit,TrialLap);
        }
        if(ai)
        {
            for(int i=0;i<recent.Count-1;i++)
            {
                var key=(recent[i].Turn.Knot,w.Knot);
                if(measureExits)
                {
                    if(!sections.TryGetValue(key,out var runs)) sections[key]=runs=new(2);
                    if(runs.Count==2) runs.RemoveAt(0);
                    runs.Add(From(i));
                }
                if(w.Lesson is {Active:true,Linked:{} link} && link.First==key.Item1 && link.Last==w.Knot)
                {
                    var replay=From(i);
                    if(Math.Abs(replay.Entry-link.Entry)<=3) ReviewSection(link,replay.Seconds>link.Baseline+.06f);
                }
            }
            return;
        }
        // A linked trial never replaces a previously adopted line. A
        // later gate can still use that line as a fixed upstream baseline.
        if(w.Lesson.Active || w.Lesson.CheckExit && !w.Lesson.ExitChecked) return;
        var candidate=From(0);
        if(w.Lesson.Proposal is {} saved && saved.First==candidate.First && saved.Seconds<=candidate.Seconds) return;
        w.Lesson=w.Lesson with {Proposal=candidate,Linked=null};
        RequestTrial();
        Changed?.Invoke(w.Knot,w.Lesson,$"{candidate.Label} · Section saved for a private AI test");
    }

    void ReviewSection(LinkedResult link,bool slower)
    {
        foreach(var member in windows.Values)
            if(member.Lesson.Active && member.Lesson.Linked==link) Review(member,slower);
    }
}
