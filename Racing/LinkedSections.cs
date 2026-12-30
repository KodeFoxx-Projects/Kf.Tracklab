using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace TrackLab;

// Two bends share an approach if the next entry begins before the first
// exit has cleared. Use racing order, including across the timing stripe.
internal static class CornerGroups
{
    internal const int Limit=4;

    internal static int[][] Find(Layout layout)
    {
        var turns=new List<(int Knot,float At)>();
        var seen=new HashSet<int>();
        foreach(var sample in layout.Road)
        {
            int k=sample.Segment;
            if((uint)k<(uint)layout.Radii.Length && layout.TurnNumber(k)>0 && layout.Radii[k]>0 && seen.Add(k))
                turns.Add((k,sample.Distance));
        }
        int n=turns.Count;
        if(n<2) return [];
        turns.Sort((a,b)=>layout.TurnNumber(a.Knot).CompareTo(layout.TurnNumber(b.Knot)));
        float Gap(int i)
        {
            var a=turns[i];
            var b=turns[(i+1)%n];
            return (b.At-a.At+layout.Length)%layout.Length-LineCoach.Reach(layout,a.Knot)-LineCoach.Reach(layout,b.Knot);
        }
        // A fraction of a car length at the gate is not a shared approach.
        // Require two metres of overlap to cover a full step at speed.
        float exit=Math.Min(80,.1f*layout.Length)-2;
        int start=0;
        while(start<n && Gap((start+n-1)%n)<=exit) start++;
        if(start==n)
        {
            // A continuous loop of bends has no natural break. Cut it
            // across the widest interval so no knot is counted twice.
            int widest=0;
            for(int i=1;i<n;i++) if(Gap(i)>Gap(widest)) widest=i;
            start=(widest+1)%n;
        }
        var groups=new List<int[]>();
        for(int visited=0;visited<n;)
        {
            int count=1;
            while(visited+count<n && Gap((start+visited+count-1)%n)<=exit) count++;
            while(count>1)
            {
                // Split a five-bend run 3+2 instead of stranding the last one.
                int size=count==Limit+1?Limit-1:Math.Min(count,Limit);
                var group=new int[size];
                for(int i=0;i<size;i++) group[i]=turns[(start+visited+i)%n].Knot;
                groups.Add(group);
                visited+=size;
                count-=size;
            }
            visited+=count;
        }
        return groups.ToArray();
    }
}

// Each pass still has 21 measured samples. The section clock also includes
// the straights between them and the final run-out, never a sum of PBs.
internal sealed record SectionTurn(int Knot,CornerPass Pass);
internal sealed record LinkedSection(SectionTurn[] Turns,float Seconds,float Exit,int TrialLap=-1)
{
    // Alternative approaches share this exact exit. Retain the preferred
    // group in history and try the shorter starts in this stint only.
    [JsonIgnore] internal LinkedSection? Shorter { get; init; }
    internal int First=>Turns[0].Knot;
    internal int Last=>Turns[^1].Knot;
    internal float Entry=>Turns[0].Pass.Entry;
    internal string Label(Layout layout)=>TurnLabel(layout,First,Last);
    internal static string TurnLabel(Layout layout,int first,int last)
    {
        int a=layout.TurnNumber(first),b=layout.TurnNumber(last);
        return a>0 && b>0?$"T{a}–T{b}":"Section";
    }
    internal bool Beats(LinkedSection reference,float threshold=.02f) =>
        First==reference.First && Last==reference.Last && (TrialLap<0 || TrialLap==reference.TrialLap) &&
        Entry<=reference.Entry+Math.Max(2,reference.Entry*.05f) &&
        Exit>=reference.Exit-1.5f && Seconds+threshold<reference.Seconds;
}

internal sealed record LinkedResult(int First,int Last,float Entry,float Baseline,float HumanGain,float ReplayGain)
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public LineConditions? Conditions {get;init;}
    // Minimum additional time saved at the same exit over the line alone.
    public float PedalGain {get;init;}
    internal bool Verified=>HumanGain>.02f && ReplayGain>.01f;
    internal string Label(Layout layout)=>LinkedSection.TurnLabel(layout,First,Last);
    internal string Verdict(Layout layout,bool active)=>active
        ? PedalGain>.01f ? $"{Label(layout)} · Line and pedals · AI gained {ReplayGain:F3} s ({PedalGain:F3} s from pedals)"
        : $"{Label(layout)} · AI adopted · You gained {HumanGain:F3} s · AI gained {ReplayGain:F3} s"
        : $"{Label(layout)} · AI kept its line · No repeatable gain through the exit";
}

internal sealed partial class LineCoach
{
    const int MaxTurns=CornerGroups.Limit;
    readonly Dictionary<int,int> previousTurn=new();
    readonly Dictionary<int,int> linkedDepth=new();
    readonly List<(SectionTurn Turn,double Start)> recent=new(MaxTurns);
    // Only the private comparison driver retains its two flying passes.
    readonly Dictionary<(int First,int Last),List<LinkedSection>> sections=new();
    // A staged line is not yet under the car. Only an AI that entered the
    // first gate after fitting the whole change can own a live replay.
    readonly Dictionary<LinkedResult,double> liveSections=new();
    bool watchSections;
    float approachMetres;
    internal int TrialLap { get; set; }=-1;
    internal event Action<int,string>? Interrupted;
    internal IReadOnlyList<LinkedSection> Sections(int first,int last)=>
        sections.TryGetValue((first,last),out var values)?values:Array.Empty<LinkedSection>();
    // Let the next connected exit clear before an automatic verification
    // job commits part of the current demonstration. Handoffs and cuts
    // release the guard immediately, including during the run-out.
    internal bool CompletingSection
    {
        get
        {
            if(wasAI || !recording) return false;
            foreach(int knot in linkedDepth.Keys)
            {
                var w=windows[knot];
                if(w.Continuous && (w.Next>0 || w.AwaitingExit!=null)) return true;
            }
            return false;
        }
    }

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
        if(onlyKnot<0 && !measureExits)
            foreach(var group in CornerGroups.Find(layout))
                for(int i=1;i<group.Length;i++) linkedDepth[group[i]]=i;
    }

    bool HasLinkedEntry(Window w)=>linkedDepth.ContainsKey(w.Knot) && recent.Count>0 &&
        previousTurn.TryGetValue(w.Knot,out int before) && recent[^1].Turn.Knot==before && recent[^1].Start<w.EntryTime;

    void BeginSection(Window entry)
    {
        // The first corner may retain a previously approved line. The final
        // corner owns the new decision and identifies its upstream gate.
        foreach(var end in windows.Values)
        {
            if(end.Lesson is not {Active:true,Linked:{} link} || link.Last!=end.Knot ||
                link.First!=entry.Knot || staged.Contains(entry.Knot)) continue;
            bool fitted=true;
            foreach(int knot in staged)
                if(windows[knot].Lesson.Linked==link) { fitted=false; break; }
            if(fitted) liveSections[link]=entry.EntryTime;
        }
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
                if(w.Lesson is {Active:true,Linked:{} link} && link.First==key.Item1 && link.Last==w.Knot &&
                    liveSections.TryGetValue(link,out double start) && start==recent[i].Start)
                {
                    float entry=recent[i].Turn.Pass.Entry;
                    float seconds=(float)(clear-start);
                    bool slower=seconds>link.Baseline+.06f;
                    if(Math.Abs(entry-link.Entry)<=3 && link.Conditions?.Matches(recent[i].Turn.Pass.Conditions)!=false &&
                        (slower || w.Lesson.Regressions!=0))
                        ReviewSection(link,slower,FormattableString.Invariant(
                            $"Live AI {seconds:F3} vs private {link.Baseline:F3} s ({Delta(seconds-link.Baseline)})"));
                }
            }
            return;
        }
        // A linked trial never replaces a previously adopted line. A
        // later gate can still use that line as a fixed upstream baseline.
        if(w.Lesson.Active || w.Lesson.CheckExit && !w.Lesson.ExitChecked) return;
        // A fast exit from T2 can put T3 and T4 above their standalone
        // entry limits. Compare from T2, excluding an unrelated T1 across
        // the straight. Time every shorter option from its own entry gate.
        int first=linkedDepth.TryGetValue(w.Knot,out int depth)?Math.Max(0,recent.Count-1-depth):0;
        var candidate=From(recent.Count-2);
        for(int i=recent.Count-3;i>=first;i--) candidate=From(i) with {Shorter=candidate};
        if(w.Lesson.Proposal is {} saved && saved.First==candidate.First && saved.Seconds<=candidate.Seconds) return;
        w.Lesson=w.Lesson with {Proposal=candidate,Linked=null};
        RequestTrial();
        Changed?.Invoke(w.Knot,w.Lesson,$"{candidate.Label(layout)} · Section saved for a private AI test");
    }

    void ReviewSection(LinkedResult link,bool slower,string reason)
    {
        int before=windows[link.Last].Lesson.Regressions;
        string detail=$"{link.Label(layout)} · {reason}";
        if(slower || before!=0) Reviewed?.Invoke($"{detail} · {(slower?before+1:0)}/2");
        foreach(var member in windows.Values)
            if(member.Lesson.Active && member.Lesson.Linked==link) Review(member,slower,detail);
    }
}
