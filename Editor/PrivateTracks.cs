using Godot;
using System;
using System.IO;
using System.Linq;

namespace TrackLab;

public partial class Studio
{
    string[] testTracks=[];
    bool testTracksEnabled;
    int testTrackIndex;
    static bool IsTestBuild(string version) =>
        version.StartsWith("Development ",StringComparison.Ordinal) ||
        version.StartsWith("Beta ",StringComparison.Ordinal);

    // Nothing is registered in the public library or loaded from the game pack.
    void DiscoverTestTracks(string folder,string version)
    {
        testTracks=[];
        testTrackIndex=0;
        testTracksEnabled=false;
        if(!IsTestBuild(version)) return;
        if(!System.IO.Path.IsPathFullyQualified(folder) || !Directory.Exists(folder)) return;
        try
        {
            testTracks=new DirectoryInfo(folder).EnumerateFiles()
                .Where(f=>f.Extension.ToLowerInvariant() is ".json" or ".tracklab")
                .Where(f=>(f.Attributes & FileAttributes.ReparsePoint)==0 && f.Length is >0 and <=1048576)
                .OrderBy(f=>f.Name,StringComparer.OrdinalIgnoreCase).Take(32).Select(f=>f.FullName).ToArray();
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) { }
    }

    void LoadTestTrack(bool drive)
    {
        if(!testTracksEnabled || testTracks.Length==0) return;
        try
        {
            var copy=ProjectStore.PreviewImport(testTracks[testTrackIndex]);
            if(saveDelay>=0 && !track.PrivatePreview) FlushSession();
            if(saveFailed) return;
            copy.PreviewTitle=copy.Name;
            copy.Name=$"Private circuit {testTrackIndex+1}";
            Switch(copy);
            if(drive) PrepareRace();
        }
        catch(Exception ex) when(ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Notify("Could not read this test circuit.");
        }
    }

    void DrawTestTracks()
    {
        var panel=new Rect2((Size-new Vector2(560,326))/2,new(560,326));
        Register(panel);
        FloatBox(panel,15);
        Box(panel,Panel,15);
        float x=panel.Position.X+24,y=panel.Position.Y;
        Label("Private test circuits",x,y+40,23,Text,bold);
        Button(new(x+424,y+18,88,40),"Back",CancelDialog);
        Toggle(x,y+94,512,"Enable for this launch",testTracksEnabled,()=>testTracksEnabled=!testTracksEnabled);
        Label("Temporary copy. Save to your library to keep edits.",x,y+132,14,Dim);
        if(!testTracksEnabled) return;
        var index=testTrackIndex;
        Button(new(x,y+162,44,40),"‹",index>0?()=>testTrackIndex--:null);
        Button(new(x+468,y+162,44,40),"›",index+1<testTracks.Length?()=>testTrackIndex++:null);
        Label(System.IO.Path.GetFileNameWithoutExtension(testTracks[index]),x+61,y+182,18,Text,bold,0,390);
        Label($"Circuit {index+1} of {testTracks.Length}",x,y+226,13,Dim);
        Button(new(x,y+250,247,48),"Open in designer",()=>LoadTestTrack(false),"draw");
        Button(new(x+259,y+250,253,48),"Set up hotlap",()=>LoadTestTrack(true),"flag",true);
    }
}
