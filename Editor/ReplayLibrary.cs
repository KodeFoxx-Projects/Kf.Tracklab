using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace TrackLab;

public partial class Studio
{
    enum ClipView { Browse, Save, Rename, Delete }
    const int ClipsPerPage=5;
    bool libraryOpen,replaceClipName;
    ClipView clipView;
    string clipLayout="",clipName="",clipNotice="";
    ReplayClips clips=null!;
    List<ReplayClips.Entry> clipRows=[];
    int clipRow;
    Rect2 clipOrigin,clipBounds;
    ReplayClips.Entry? ChosenClip=>clipRows.ElementAtOrDefault(clipRow);
    bool MatchClip(ReplayClips.Header info)=>info.Layout==clipLayout && info.Car==CarNames[ClassId] && info.Variant==Variant;

    void OpenReplayLibrary(bool save)
    {
        if(libraryOpen) return;
        libraryOpen=true;
        clips=new ReplayClips(Path.GetDirectoryName(configPath)!);
        clipOrigin=padArea;
        clipLayout=LapRecords.Key(track,layout,carClass);
        clipRow=0;
        clipRows.Clear();
        if(!save) { RefreshClips(); return; }
        ClipPage(ClipView.Browse);
        if(ReplayDuration is not (>0 and <=ReplayClips.MaxSeconds)) clipNotice="Choose an interval to save in replay.";
        else
        {
            try
            {
                if(!clips.Full()) { ClipPage(ClipView.Save); return; }
                RefreshClips();
                if(clipNotice=="") clipNotice="The library is full. Delete a clip to make room.";
            }
            catch(Exception e) when(ReplayClips.CanReadError(e)) { clipNotice="Could not read the replay library."; }
        }
    }

    void CloseReplayLibrary()
    {
        if(!libraryOpen) return;
        libraryOpen=false;
        targets.Clear();
        clipRows.Clear();
        padArea=clipOrigin;
        QueueRedraw();
    }

    void ClipPage(ClipView next)
    {
        clipView=next;
        clipNotice="";
        if(next==ClipView.Rename) clipName=ChosenClip!.Info!.Name;
        if(next==ClipView.Save) clipName=$"{CarNames[ClassId]} {DateTime.Now:yyyy-MM-dd HH-mm-ss}";
        replaceClipName=true;
        padArea=default;
        targets.Clear();
        QueueRedraw();
    }

    void RefreshClips(Guid? select=null)
    {
        ClipPage(ClipView.Browse);
        try { clipRows=clips.Browse(); }
        catch(Exception e) when(ReplayClips.CanReadError(e))
        {
            clipRows.Clear();
            clipNotice="Could not read the replay library.";
        }
        if(select.HasValue) clipRow=clipRows.FindIndex(c=>c.Id==select);
        clipRow=Math.Clamp(clipRow,0,Math.Max(0,clipRows.Count-1));
    }

    void ClipBack()
    {
        if(clipView is ClipView.Browse or ClipView.Save) CloseReplayLibrary();
        else ClipPage(ClipView.Browse);
    }

    void ChangeClipPage(int delta)
    {
        if(clipView!=ClipView.Browse || delta==0) return;
        int next=(clipRow/ClipsPerPage+delta)*ClipsPerPage;
        if(next<0 || next>=clipRows.Count) return;
        clipRow=next;
        ClipPage(ClipView.Browse);
    }

    void PlayClip()
    {
        if(ChosenClip is not {Info:{} info} entry || !MatchClip(info)) return;
        try
        {
            if(!PlayReplayBytes(clips.Load(entry))) clipNotice="This clip cannot be played in this version.";
        }
        catch(Exception e) when(ReplayClips.CanReadError(e))
        {
            RefreshClips(entry.Id);
            clipNotice="The clip is missing or damaged.";
        }
        QueueRedraw();
    }

    void WriteClip()
    {
        if(!ReplayClips.ValidName(clipName)) { ClipError("Enter a name without slashes or colons."); return; }
        try
        {
            Guid id;
            if(clipView==ClipView.Save)
            {
                double duration=ReplayDuration;
                var data=SaveReplayBytes();
                if(data.Length==0) { ClipError("Choose an interval with recorded frames."); return; }
                var title=track.DisplayTitle.Replace('/','·').Replace('\\','·').Replace(':','·');
                id=clips.Save(clipName,clipLayout,title,CarNames[ClassId],Variant,CurrentModel,duration,data,
                    $"{(race.FixedConsumables?"Hotlap":"Practice Day")} · {race.StartingFuel:P0} · {race.TimeOfDay} · {Ownership} · Aids {race.Assist} · v07b");
            }
            else if(clipView==ClipView.Rename && ChosenClip is {Info:not null} entry)
            {
                clips.Rename(entry,clipName);
                id=entry.Id;
            }
            else return;
            RefreshClips(id);
            if(clipNotice=="") clipNotice="Saved on this computer.";
        }
        catch(Exception e) when(ReplayClips.CanReadError(e) || e is InvalidOperationException)
        { ClipError("Could not save this clip. Check space and access, then try again."); }
    }

    void ClipError(string message)
    {
        clipNotice=message;
        QueueRedraw();
    }

    void DeleteClip()
    {
        if(clipView!=ClipView.Delete || ChosenClip is not {} entry) return;
        try { clips.Delete(entry); RefreshClips(); }
        catch(Exception e) when(ReplayClips.CanReadError(e))
        {
            RefreshClips(entry.Id);
            ClipError("Could not delete the clip. It may have moved.");
        }
    }

    void EditClipName(string text)
    {
        if(text=="")
            clipName=replaceClipName || clipName.Length==0?"":clipName[..^1];
        else
        {
            var next=replaceClipName?text:clipName+text;
            if(!ReplayClips.ValidName(next) && next!=" ") { ClipError("Use up to 32 characters without slashes or colons."); return; }
            clipName=next;
        }
        replaceClipName=false;
        clipNotice="";
        QueueRedraw();
    }

    void DrawReplayLibrary()
    {
        targets.Clear();
        Box(new Rect2(Vector2.Zero,Size),new Color("080b11c9"));
        clipBounds=new Rect2((Size-new Vector2(796,548))*.5f,new(796,548));
        FloatBox(clipBounds,16);
        Box(clipBounds,Panel,16);
        float x=clipBounds.Position.X+28,y=clipBounds.Position.Y;
        string title=clipView switch {
            ClipView.Save=>"Save replay", ClipView.Delete=>"Delete replay?",
            ClipView.Rename=>"Rename replay", _=>"Saved replays" };
        Label(title,x,y+36,25,Text,bold);
        Label("ON THIS COMPUTER",x+740,y+36,12,Dim,bold,1);
        Line(x,y+64,x+740,y+64,Divider);
        if(clipView==ClipView.Browse) DrawClipRows(x,y);
        else if(clipView==ClipView.Delete)
        {
            Label(ChosenClip?.Info?.Name??"Unavailable clip",x,y+133,21,Text,bold,limit:728);
            Label("This permanently removes the local recording.",x,y+184,16,Dim);
            Button(new(x,y+464,174,44),"Keep replay",ClipBack,padDefault:true,hint:"Keep saved replay");
            Button(new(x+558,y+464,182,44),"Delete replay",DeleteClip,hint:"Confirm replay deletion");
        }
        else DrawClipName(x,y);
        if(clipNotice!="") Label(clipNotice,x,y+433,14,Warning,bold,limit:740);
        Label(usingPad?"D-pad    Move       A    Choose       B    Back":"Arrows / Tab    Move       Enter    Choose       Esc    Back",
            x,y+526,12,Dim);
        padArea=FocusedTarget().Area;
        if(padArea.HasArea() && (usingPad || keyboardFocus)) DrawStyleBox(padOutline,padArea.Grow(3));
    }

    void DrawClipRows(float x,float y)
    {
        int page=clipRow/ClipsPerPage,start=page*ClipsPerPage;
        Label($"{clipRows.Count} / {ReplayClips.Capacity} clips",x,y+96,15,Dim,bold);
        Button(new(x+440,y+79,90,34),"Previous",page>0?()=>ChangeClipPage(-1):null);
        Label($"{page+1} / {Math.Max(1,(clipRows.Count+ClipsPerPage-1)/ClipsPerPage)}",x+590,y+96,14,Dim,bold,.5f);
        Button(new(x+650,y+79,90,34),"Next",start+ClipsPerPage<clipRows.Count?()=>ChangeClipPage(1):null);
        if(clipRows.Count==0)
        {
            Label("No saved replays",x,y+205,22,Text,bold);
            Label("Watch a replay, choose an interval and select Save.",x,y+247,16,Dim);
        }
        for(int i=start;i<Math.Min(start+ClipsPerPage,clipRows.Count);i++)
        {
            int row=i;
            var clip=clipRows[row]; var info=clip.Info;
            var rect=new Rect2(x,y+125+(row-start)*52,740,46);
            Box(rect,row==clipRow?Active:Hot(rect)?Hover:Dark,7);
            Label(info?.Name??clip.Error,x+12,rect.GetCenter().Y,15,Text,bold,limit:290);
            if(info!=null)
            {
                Label(info.Track,x+316,rect.GetCenter().Y,14,Dim,limit:200);
                Label(info.Car,x+526,rect.GetCenter().Y,14,Dim,limit:116);
                Label(ReplayTime(info.Duration),x+726,rect.GetCenter().Y,14,Dim,bold,1);
            }
            Register(rect,()=>{clipRow=row;padArea=rect;clipNotice="";QueueRedraw();},
                "Select replay "+(row+1),row==clipRow?PadFocus.Initial:PadFocus.Item);
        }
        var selected=ChosenClip;
        bool play=selected?.Info is {} h && MatchClip(h);
        if(selected?.Info is {} meta)
        {
            string reason=play?$"{meta.CreatedUtc.ToLocalTime():yyyy-MM-dd HH:mm}    ·    {meta.Model}  {meta.Session}"
                :$"To play, load the same layout of {meta.Track} with {meta.Model}.";
            Label(reason,x,y+404,14,play?Dim:Warning,medium,limit:740);
        }
        Button(new(x,y+464,120,44),"Back",ClipBack,hint:"Close saved replays");
        Button(new(x+308,y+464,121,44),"Delete",selected!=null?()=>ClipPage(ClipView.Delete):null,hint:"Delete saved replay");
        Button(new(x+441,y+464,121,44),"Rename",selected?.Info!=null?()=>ClipPage(ClipView.Rename):null,hint:"Rename saved replay");
        Button(new(x+574,y+464,166,44),"Play",play?PlayClip:null,primary:play,hint:"Play saved replay");
    }

    void DrawClipName(float x,float y)
    {
        string subtitle=clipView==ClipView.Save?$"{CurrentModel}   ·   {track.DisplayTitle}   ·   {ReplayTime(ReplayDuration)}"
            :"Change the name of this local clip.";
        Label(subtitle,x,y+94,15,Dim,limit:730);
        Box(new(x,y+123,740,51),Dark,6);
        Label(clipName==""?"Enter a clip name":clipName,x+14,y+148,18,replaceClipName?High:Text,bold,limit:610);
        Label($"{clipName.Length} / {ReplayClips.NameLength}",x+725,y+148,13,Dim,bold,1);
        Label(replaceClipName?"Type or choose a character to replace the current name.":"Type or choose a character below.",
            x,y+199,14,Dim);
        const string keys="ABCDEFGHIJKLMN"+"OPQRSTUVWXYZ01"+"23456789-+.!_#";
        for(int i=0;i<keys.Length;i++)
        {
            string glyph=keys[i].ToString();
            Button(new(x+i%14*53,y+224+i/14*48,48,40),glyph,()=>EditClipName(glyph),hint:"Replay character "+glyph);
        }
        Button(new(x,y+371,190,40),"Clear",()=>{replaceClipName=true;EditClipName("");});
        Button(new(x+202,y+371,336,40),"Space",()=>EditClipName(" "));
        Button(new(x+550,y+371,190,40),"Backspace",()=>EditClipName(""));
        Button(new(x,y+464,145,44),"Cancel",ClipBack,hint:"Cancel replay name");
        Button(new(x+562,y+464,178,44),clipView==ClipView.Save?"Save":"Rename",ReplayClips.ValidName(clipName)?WriteClip:null,
            primary:ReplayClips.ValidName(clipName),padDefault:true,hint:"Commit replay name");
    }
}
