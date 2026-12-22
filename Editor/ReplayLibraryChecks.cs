using Godot;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace TrackLab;

public partial class Studio
{
    void VerifyReplayPayload(byte[] data)
    {
        var source=playback!;
        var decoded=ReadReplayBytes(data);
        if(decoded==null || decoded.Count!=source.Last-source.First+1)
            throw new InvalidOperationException("Replay clip range changed");
        double origin=source.Tape[source.First].At;
        for(int i=0;i<decoded.Count;i++)
        {
            int j=i+source.First;
            var expected=source.Tape[j] with {At=source.Tape[j].At-origin};
            if(decoded[i]!=expected || !decoded.Wheels(i).SequenceEqual(source.Tape.Wheels(j)) ||
                !decoded.Strikes(i).SequenceEqual(source.Tape.Strikes(j)) || !decoded.Panels(i).SequenceEqual(source.Tape.Panels(j)))
                throw new InvalidOperationException("Replay frame or moving parts changed");
        }
        int firstMark=source.Tape.FirstMark(decoded[0].MarkTick);
        if(decoded.MarkCount!=source.Tape.MarksThrough(decoded[decoded.Count-1].MarkTick)-firstMark)
            throw new InvalidOperationException("Replay mark interval changed");
        for(int i=0;i<decoded.MarkCount;i++)
            if(decoded.MarkAt(i)!=source.Tape.MarkAt(firstMark+i))
                throw new InvalidOperationException("Replay tyre mark changed");
        // TLR1 fields: signature, layout digest, variant, count, time, first basis.
        void Reject(byte[] invalid)
        {
            if(PlayReplayBytes(invalid) || playback!=source)
                throw new InvalidOperationException("Invalid tape changed live replay");
        }
        Reject(data[..^1]);
        Reject([..data,0]);
        byte[] changed=(byte[])data.Clone();
        changed[4]^=1;
        Reject(changed);
        changed[4]^=1;
        changed[36]^=1;
        Reject(changed);
        changed[36]^=1;
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(changed.AsSpan(40),ReplayTape.Capacity+1);
        Reject(changed);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(changed.AsSpan(40),decoded.Count);
        System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(changed.AsSpan(52),float.NaN);
        Reject(changed);
        GD.Print($"Replay tape verified · {decoded.Count} frames · {decoded.MarkCount} marks · {data.Length} bytes · 6 invalid inputs rejected");
    }

    async Task VerifyReplayLibrary(Func<Task> frame,Func<string,Task> capture)
    {
        static void Check(bool ok,string part)
        {
            if(!ok) throw new InvalidOperationException("Saved replays · "+part);
        }
        Check(isolated && ReplayDuration>0,"private profile with selected interval");
        SetProcessInput(false);
        void KeyDown(Key key,uint code=0)
        {
            using var e=new InputEventKey{Keycode=key,Pressed=true,Unicode=code};
            _Input(e);
        }
        void Pad(JoyButton button)
        {
            using var e=new InputEventJoypadButton {Device=Math.Max(0,selectedPad),ButtonIndex=button,Pressed=true};
            _Input(e);
        }
        Rect2 Control(string hint)
        {
            var t=targets.Find(t=>t.Hint==hint && t.Click!=null);
            Check(t.Click!=null && Hit(t.Area.GetCenter())?.Area==t.Area,"unreachable "+hint);
            return t.Area;
        }
        void Click(string hint)
        {
            using var e=new InputEventMouseButton{Position=Control(hint).GetCenter(),Pressed=true,ButtonIndex=MouseButton.Left};
            _Input(e);
        }
        void TabTo(string hint)
        {
            var goal=Control(hint);
            for(int i=0;i<targets.Count && padArea!=goal;i++) KeyDown(Key.Tab);
            Check(padArea==goal,"focus "+hint);
        }
        var before=padArea;
        int previousPad=selectedPad;
        selectedPad=3;
        OpenReplayLibrary(false);
        await frame();
        Check(FrameScene=="ReplayLibrary" && fpsText.IsVisibleInTree(),"FPS in replay library");
        Check(libraryOpen && clipRows.Count==0 && targets.Count(t=>t.Click!=null)==1,"empty library");
        Pad(JoyButton.B);
        Check(!libraryOpen && padArea==before,"empty back restores focus");
        OpenReplayLibrary(true);
        await frame();
        Check(clipView==ClipView.Save,"save interval");
        KeyDown(Key.A,'a'); KeyDown(Key.B,'b');
        await frame();
        Check(clipName=="ab","keyboard enters a name");
        Pad(JoyButton.DpadUp);
        Check(padArea!=Control("Commit replay name"),"pad leaves default");
        Click("Replay character C");
        await frame();
        Check(clipName=="abC","mouse enters a character");
        TabTo("Commit replay name");
        await capture("Replay-Name");
        Pad(JoyButton.A); Pad(JoyButton.A);
        await frame();
        Check(libraryOpen && clipRows.Count==1 && ChosenClip?.Info?.Name=="abC","one save per activation");
        var first=ChosenClip!;
        var profile=Path.GetDirectoryName(configPath)!;
        var reopened=new ReplayClips(profile);
        void Reject(Action operation,string label)
        {
            try { operation(); }
            catch(Exception e) when(ReplayClips.CanReadError(e)) { return; }
            throw new InvalidOperationException("Saved replays · "+label);
        }
        var found=reopened.Browse().Single();
        var payload=reopened.Load(found);
        Check(found.Id==first.Id && payload.Length==found.Info!.Bytes && MatchClip(found.Info),
            "fresh store reopens exact payload");
        VerifyReplayPayload(payload);
        Click("Rename saved replay"); await frame();
        TabTo("Replay character Z"); Pad(JoyButton.A);
        Check(clipName=="Z","pad types");
        TabTo("Commit replay name"); KeyDown(Key.Enter);
        await frame();
        var renamed=reopened.Browse().Single();
        Check(renamed.Id==first.Id && renamed.Info?.Name=="Z" && renamed.Info.Digest==first.Info!.Digest,"atomic rename");
        Reject(()=>reopened.Delete(first),"stale delete");
        Click("Delete saved replay"); await frame();
        Check(padArea==Control("Keep saved replay"),"deletion defaults to keep");
        KeyDown(Key.Enter); await frame();
        Check(clipRows.Count==1 && clipView==ClipView.Browse,"cancel delete");
        var second=reopened.Save("Second",clipLayout,"Test venue",CarNames[ClassId],Variant+1,"Other car",2,[1]);
        RefreshClips(second); await frame();
        Check(ChosenClip?.Info is {} other && !MatchClip(other) &&
            targets.All(t=>t.Hint!="Play saved replay" || t.Click==null),"incompatible variant unavailable");
        Click("Delete saved replay"); await frame();
        TabTo("Confirm replay deletion"); Pad(JoyButton.A); await frame();
        Check(clipRows.Count==1 && clipRows[0].Id==first.Id,"confirm deletes selected clip only");
        for(int i=0;i<ClipsPerPage;i++)
            reopened.Save("Trial "+i,new string('0',64),"Alternate layout",CarNames[ClassId],Variant,CurrentModel,3,[4,5]);
        RefreshClips(); await frame();
        Check(ChosenClip?.Info is {} alternate && !MatchClip(alternate),"incompatible layout");
        using(var swipe=new InputEventPanGesture {Position=clipBounds.GetCenter(),Delta=Vector2.Down*7})
            _Input(swipe);
        await frame();
        Check(clipRow==ClipsPerPage && ChosenClip?.Id==first.Id,"trackpad paging");
        Pad(JoyButton.LeftShoulder); await frame();
        Check(clipRow==0,"pad paging");
        var bad=ChosenClip!;
        string FileFor(ReplayClips.Entry entry)=>Path.Combine(profile,"Replays",entry.Id.ToString("N")+".tlclip");
        var damaged=File.ReadAllBytes(FileFor(bad));
        damaged[^1]^=1; File.WriteAllBytes(FileFor(bad),damaged);
        Reject(()=>reopened.Load(bad),"corrupt payload");
        damaged[4]=255;
        File.WriteAllBytes(FileFor(bad),damaged);
        RefreshClips(bad.Id);
        Check(ChosenClip?.Info==null && ChosenClip?.Error.Contains("version")==true,"unrecognised version");
        File.WriteAllBytes(FileFor(bad),[0]);
        RefreshClips(bad.Id);
        Check(ChosenClip?.Info==null && ChosenClip?.Error.Length>0,"truncated file");
        foreach(var entry in reopened.Browse().Where(c=>c.Id!=first.Id)) reopened.Delete(entry);
        var missing=reopened.Save("Removed",clipLayout,"Test venue",CarNames[ClassId],Variant,CurrentModel,3,[2]);
        RefreshClips(missing); await frame();
        reopened.Delete(ChosenClip!);
        Click("Play saved replay"); await frame();
        Check(libraryOpen && clipRows.Count==1 && clipNotice!="","missing file stays in library");
        RefreshClips(first.Id); await frame();
        TabTo("Play saved replay");
        await capture("Replay-Library");
        Check(padArea==Control("Play saved replay"),"library focus survives playback HUD redraw");
        Pad(JoyButton.A);
        Check(!libraryOpen,"play reopened recording");
        selectedPad=previousPad;
        GD.Print("Saved replay library passed · keyboard, pad, mouse, trackpad, save, reopen, rename, delete, incompatible, corrupt and missing clips");
    }
}
