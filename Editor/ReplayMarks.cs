using Godot;
using System;

namespace TrackLab;

public partial class Studio
{
    readonly record struct TreadMark(int Tick,Transform3D Pose,float Opacity,int Surface);

    // Store mark births, never a copy of the complete visible field per frame.
    // Mark age follows simulation ticks even at 8x and during recovery.
    sealed partial class ReplayTape
    {
        internal const int StampLimit=32768;
        readonly TreadMark[] stamps=new TreadMark[StampLimit];
        int stampCursor;
        internal int MarkCount { get; private set; }
        internal ref readonly TreadMark MarkAt(int i)=>ref stamps[(stampCursor+StampLimit-MarkCount+i)%StampLimit];

        internal void Stamp(in TreadMark mark)
        {
            stamps[stampCursor]=mark;
            stampCursor=(stampCursor+1)%StampLimit;
            MarkCount=Math.Min(MarkCount+1,StampLimit);
        }

        internal int MarksThrough(int tick)
        {
            int lo=0,hi=MarkCount;
            while(lo<hi)
            {
                int mid=(lo+hi)/2;
                if(MarkAt(mid).Tick<=tick) lo=mid+1;
                else hi=mid;
            }
            return lo;
        }

        internal int FirstMark(int tick)=>Math.Max(MarksThrough(tick-38*120),MarksThrough(tick)-MarkLimit);
    }

    MultiMeshInstance3D? replayRubber;
    MultiMesh replayPatches=null!;
    ShaderMaterial replayTread=null!;
    ReplayTape? shownMarks;
    int shownThrough,shownMarkTick;
    bool liveRubberVisible;

    void ShowReplayMarks(ReplayTape tape,int tick)
    {
        if(shownMarks==tape && shownMarkTick==tick) return;
        if(shownMarks==null)
        {
            liveRubberVisible=rubber.Visible;
            rubber.Hide();
        }
        if(replayRubber==null)
        {
            replayTread=new ShaderMaterial { Shader=markMaterial.Shader };
            replayPatches=new MultiMesh {
                TransformFormat=MultiMesh.TransformFormatEnum.Transform3D,UseCustomData=true,
                Mesh=new PlaneMesh { Size=Vector2.One,Material=replayTread },
                InstanceCount=MarkLimit, VisibleInstanceCount=0
            };
            replayRubber=new MultiMeshInstance3D { Name="ReplayTyreMarks",Multimesh=replayPatches };
            AddChild(replayRubber);
        }
        shownMarkTick=tick;
        int end=tape.MarksThrough(tick);
        // On a backward seek replace the old window, including overwritten slots.
        // Continuous playback uploads only the marks added since the last frame.
        int first=Math.Max(0,end-MarkLimit);
        if(shownMarks==tape && end>=shownThrough) first=Math.Max(first,shownThrough);
        for(int i=first;i<end;i++)
        {
            ref readonly var mark=ref tape.MarkAt(i);
            int slot=i%MarkLimit;
            replayPatches.SetInstanceTransform(slot,mark.Pose);
            replayPatches.SetInstanceCustomData(slot,TreadData(mark.Tick,mark.Opacity,mark.Surface));
        }
        replayTread.SetShaderParameter(markClock,tick);
        replayPatches.VisibleInstanceCount=Math.Min(end,MarkLimit);
        replayRubber.Visible=end>0;
        shownMarks=tape;
        shownThrough=end;
    }

    void HideReplayMarks()
    {
        if(shownMarks==null) return;
        replayRubber!.Hide();
        rubber.Visible=liveRubberVisible;
        shownMarks=null;
        shownThrough=shownMarkTick=0;
    }
}
