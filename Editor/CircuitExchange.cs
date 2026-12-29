using Godot;
using System;
using System.IO;

namespace TrackLab;

public partial class Studio
{
    ProjectStore.Revision[]? revisions;
    (Circuit design, Layout layout)? importPreview;
    int revisionPage;
    const int RevisionsPerPage=6;

    void ChooseCircuitFile(bool export)
    {
        var picker=new FileDialog
        {
            Access=FileDialog.AccessEnum.Filesystem,
            FileMode=export?FileDialog.FileModeEnum.SaveFile:FileDialog.FileModeEnum.OpenFile,
            Title=export?"Export current circuit to a new file":"Preview a TrackLab circuit",
            Filters=["*.tracklab ; TrackLab circuit"],
            UseNativeDialog=true
        };
        AddChild(picker);
        picker.CurrentDir=OS.GetSystemDir(OS.SystemDir.Documents);
        if (export) picker.CurrentFile="Circuit.tracklab";
        picker.Canceled+=picker.QueueFree;
        picker.FileSelected+=path=>
        {
            picker.QueueFree();
            if (closing || dialog!=Dialog.Library) return;
            try
            {
                if (export)
                {
                    if (!path.EndsWith(".tracklab",StringComparison.OrdinalIgnoreCase)) path+=".tracklab";
                    if (File.Exists(path)) { Notify("Choose a new file name to keep the original safe"); return; }
                    ProjectStore.ExportCircuit(track,path);
                    playtest?.Write("design","Exported one portable layout");
                    Notify("Circuit exported  ·  Only the design is included");
                }
                else PreviewCircuit(ProjectStore.PreviewImport(path));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
            {
                Notify(export?"Could not export. Try a new file name or folder.":"Choose a valid TrackLab file of at most 1 MiB");
            }
        };
        picker.PopupCenteredClamped(new Vector2I(740,480));
    }

    void PreviewCircuit(Circuit source)
    {
        importPreview=(source,Geometry.Build(source));
        toastTime=0;
        QueueRedraw();
    }

    void ViewRevisions()
    {
        FinishSessionSave();
        revisions=store.ListRevisions();
        revisionPage=0;
        QueueRedraw();
    }

    void DrawExchange()
    {
        const int rows=RevisionsPerPage;
        Vector2 size=new(650,522);
        Rect2 body=new((Size-size)/2,size);
        Register(body);
        FloatBox(body,15);
        Box(body,Panel,15);
        float x=body.Position.X+26,y=body.Position.Y,r=body.End.X-26;
        bool historyOpen=revisions!=null;
        IconButton(new(x,y+21,36,36),"back",CancelDialog,"Back  ·  Esc");
        Label(importPreview==null?"Autosaves":historyOpen?"Restore as a copy":"Import circuit",x+46,y+39,22,Text,bold);
        if (importPreview is { } preview)
        {
            var c=preview.design;
            var l=preview.layout;
            Label(c.Name==""?"Untitled":c.Name,x,y+87,18,Text,bold,0,r-x);
            var map=new Rect2(x,y+108,r-x,204);
            Box(map,Ink,10);
            if (l.Length>0) MiniMap(l,map.Grow(-22));
            else Center("Draft",map,16,Dim,bold);
            Label($"{Number(l.Length/1000,"0.000")} km    ·    {l.Corners} turns    ·    {Number(c.Width)} m wide    ·    {c.Points.Count} points",
                x,y+340,15,Text,bold);
            string pit=c.PitSegment<0?"Automatic pit":$"Pinned pit after {c.PitSegment+1:00}";
            string kerbs=c.AutoKerbs?"Automatic kerbs":"Manual kerbs";
            string state=c.Closed?"Closed":"Open draft";
            Label($"{state}    ·    {pit}    ·    {kerbs}",x,y+368,14,Dim);
            if (l.Conflict is { } problem) Label(ConflictAdvice(problem),x,y+402,14,Warning,bold);
            else Label("Choose a new name next. Existing files will stay unchanged.",x,y+402,14,Dim);
            Button(new(r-279,y+451,94,42),"Cancel",CancelDialog,bare:true);
            Button(new(r-175,y+451,175,42),historyOpen?"Restore a copy":"Import a copy",()=>CopyTrack(c),primary:true);
            return;
        }
        var entries=revisions!;
        menuList=new(x,y+101,r-x,394);
        Label("Choose a local version to preview. Restoring it creates a separate circuit.",x,y+82,14,Dim);
        for (int i=0;i<rows && revisionPage*rows+i<entries.Length;++i)
        {
            var entry=entries[revisionPage*rows+i];
            var c=entry.Circuit;
            var row=new Rect2(x,y+108+i*55,r-x,49);
            float mid=row.GetCenter().Y;
            Box(row,Hot(row)?Hover:Ink,7);
            Label(entry.SavedUtc.ToLocalTime().ToString("dd MMM yyyy  HH:mm:ss"),x+14,mid,13,Dim);
            Label(c.Name==""?"Untitled":c.Name,x+198,mid,15,Text,bold,0,r-x-346);
            Label($"{c.Points.Count} points",r-47,mid,13,Dim,medium,1);
            Icon("next",new(r-22,mid),Dim,18);
            Register(row,()=>PreviewCircuit(c),"Preview this autosave");
        }
        if (entries.Length==0)
            Center("Your first edit will appear here after autosave.",new(x,y+108,r-x,314),16,Dim);
        else
        {
            int pages=(entries.Length+rows-1)/rows;
            string keys=usingPad?"LB / RB":"PgUp / PgDn";
            Label($"Newest first    ·    Page {revisionPage+1} of {pages}    ·    {keys} to change page",x,y+470,14,Dim);
            IconButton(new(r-88,y+450,40,40),"back",revisionPage>0?()=>PageMenu(-1):null,"Newer autosaves");
            IconButton(new(r-40,y+450,40,40),"next",revisionPage+1<pages?()=>PageMenu(1):null,"Older autosaves");
        }
    }
}
