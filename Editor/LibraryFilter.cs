using Godot;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace TrackLab;

public partial class Studio
{
    enum LibraryOrder { Name, Shortest, Longest }
    LibraryOrder libraryOrder;
    string libraryQuery="";
    Circuit[] libraryFiles=[],visibleVenues=[];
    readonly Dictionary<Circuit,float> savedLengths=new();
    string? searchDraft;
    bool searchCancelled;
    Rect2 searchArea;

    Layout LibraryMap(Circuit course)
    {
        if(!miniatures.TryGetValue(course.Name,out var road))
            miniatures[course.Name]=road=Geometry.Build(course);
        return road;
    }

    void FilterLibrary()
    {
        // Sort only the library view. Race and benchmark indices and the
        // original layout order at each venue stay stable.
        libraryCircuits??=[..examples,airfield[0],city[0],snetterton[0],kyalami,suzuka,kestrel[0],monza[0],fiorano[0],lommel[0],indianapolis[0],daytona[0],
            brandsHatch[0],donington[0]];
        string query=libraryQuery.Trim();
        bool Match(Circuit c)=>c.Name.Contains(query,StringComparison.OrdinalIgnoreCase) ||
            c.VenueName?.Contains(query,StringComparison.OrdinalIgnoreCase)==true;
        var venues=libraryCircuits.Where(c=>Match(c) || c.VenueId==Lommel.Id && Lommel.Pad.Contains(query,StringComparison.OrdinalIgnoreCase) || c.VenueId!=null &&
            StockCircuits.Any(route=>route.VenueId==c.VenueId && Match(route)));
        var files=libraryFiles.Where(Match);
        var names=StringComparer.OrdinalIgnoreCase;
        if(libraryOrder==LibraryOrder.Name)
        {
            visibleVenues=venues.OrderBy(c=>c.VenueName??c.Name,names).ToArray();
            libraryEntries=files.OrderBy(c=>c.Name,names).ToArray();
        }
        else
        {
            // Build off-page saved geometry only on an explicit length sort.
            // Keep just the lengths across keystrokes, never a library of meshes.
            float SavedLength(Circuit c)
            {
                if(!savedLengths.TryGetValue(c,out float length))
                    savedLengths[c]=length=Geometry.Build(c).Length;
                return length;
            }
            int sign=libraryOrder==LibraryOrder.Shortest?1:-1;
            visibleVenues=venues.OrderBy(c=>sign*LibraryMap(c).Length).ThenBy(c=>c.VenueName??c.Name,names).ToArray();
            libraryEntries=files.OrderBy(c=>sign*SavedLength(c)).ThenBy(c=>c.Name,names).ToArray();
        }
        saved=libraryEntries.Select(c=>c.Name).ToArray();
        page=0;
        libraryPageMaps.Clear();
        targets.Clear();
        QueueRedraw();
    }

    void DrawLibraryFilters(float x,float y,float right)
    {
        searchArea=new(x,y,248,34);
        bool hasText=libraryQuery.Length>0;
        Box(searchArea,Hot(searchArea)?Hover:Ink,7);
        Label(hasText?libraryQuery:"Search circuits and layouts",x+12,y+17,14,hasText?Text:Dim,medium,limit:201);
        Register(searchArea,StartLibrarySearch,"Type to search venues, layouts and saved circuits",PadFocus.Item);
        if(hasText)
        {
            var clear=new Rect2(x+214,y,34,34);
            if(Hot(clear)) Box(clear,Divider,7);
            Icon("close",clear.GetCenter(),Text,17);
            Register(clear,ClearLibrarySearch,"Clear search",
                visibleVenues.Length==0 && saved.Length==0?PadFocus.Initial:PadFocus.Item);
        }
        else Icon("next",new(x+229,y+17),Dim,15);
        string order=libraryOrder switch { LibraryOrder.Shortest=>"Shortest first",LibraryOrder.Longest=>"Longest first",_=>"Name A–Z" };
        Button(new(x+257,y,160,34),"Sort · "+order,()=>
        {
            libraryOrder=libraryOrder switch
            {
                LibraryOrder.Name=>LibraryOrder.Shortest,LibraryOrder.Shortest=>LibraryOrder.Longest,_=>LibraryOrder.Name
            };
            FilterLibrary();
        },hint:"Sort by name or length of the pictured layout");
        if(usingPad && (!choosingHotlap || !track.Closed || right-x>=1065))
            Label("LB / RB   Change circuit",x+430,y+17,12,Dim,medium);
    }

    void StartLibrarySearch()
    {
        searchDraft=libraryQuery;
        searchCancelled=false;
        targets.Clear();
        QueueRedraw();
    }

    void ClearLibrarySearch()
    {
        libraryQuery="";
        padArea=searchArea;
        FilterLibrary();
    }

    // Typing narrows the grid immediately. The same field can be operated
    // without a physical keyboard, including mixed mouse and gamepad input.
    bool LibrarySearchKey(InputEventKey key)
    {
        if(DisplayKey(key)) return false;
        if((key.CtrlPressed || key.MetaPressed) && key.Keycode==Key.F && searchDraft==null)
        {
            keyboardFocus=true;
            StartLibrarySearch();
            return true;
        }
        if(key.CtrlPressed || key.MetaPressed || key.AltPressed) return false;
        if(key.Keycode==Key.Backspace) EditLibrarySearch("");
        else if(key.Keycode==Key.Escape && searchDraft==null && libraryQuery.Length>0)
            ClearLibrarySearch();
        else if(key.Unicode is >=32 and <=0x10ffff and not (>=0xd800 and <=0xdfff) &&
            (key.Unicode!=32 || searchDraft!=null || libraryQuery.Length>0))
            EditLibrarySearch(char.ConvertFromUtf32((int)key.Unicode));
        else return false;
        if(searchDraft!=null)
        {
            keyboardFocus=true;
            padArea=default;
        }
        return true;
    }

    void EditLibrarySearch(string glyph)
    {
        string value=searchDraft??libraryQuery;
        if(glyph.Length==0)
            value=value.Length==0?"":value[..StringInfo.ParseCombiningCharacters(value)[^1]];
        else if(value.Length+glyph.Length<=ProjectStore.EditorNameLimit) value+=glyph;
        if(searchDraft!=null)
        {
            searchDraft=value;
            QueueRedraw();
            return;
        }
        libraryQuery=value;
        keyboardFocus=true;
        padArea=default;
        FilterLibrary();
    }

    void AcceptLibrarySearch()
    {
        libraryQuery=searchDraft!.Trim();
        searchDraft=null;
        FilterLibrary();
    }

    void DrawLibrarySearch()
    {
        Rect2 body=new(Size/2-new Vector2(396,202),new Vector2(792,404));
        Register(body);
        FloatBox(body,15);
        Box(body,Panel,15);
        float x=body.Position.X+26,y=body.Position.Y+23;
        Label("Search circuits and layouts",x,y+12,21,Text,bold);
        Box(new(x,y+42,740,42),Dark,6);
        Label(searchDraft==""?"Type or choose a character":searchDraft!,x+14,y+63,17,Text,medium,limit:708);
        const string keys="ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-+.!_#";
        for(int i=0;i<keys.Length;i++)
        {
            string glyph=keys[i].ToString();
            Button(new(x+i%14*53,y+99+i/14*48,48,40),glyph,()=>EditLibrarySearch(glyph),hint:"Search character "+glyph);
        }
        Button(new(x,y+245,190,40),"Clear",()=>{searchDraft="";QueueRedraw();});
        Button(new(x+202,y+245,336,40),"Space",()=>EditLibrarySearch(" "));
        Button(new(x+550,y+245,190,40),"Backspace",()=>EditLibrarySearch(""));
        Button(new(x,y+315,145,44),"Cancel",CancelDialog);
        Button(new(x+562,y+315,178,44),"Search",AcceptLibrarySearch,primary:true,padDefault:true,hint:"Apply search");
    }
}
