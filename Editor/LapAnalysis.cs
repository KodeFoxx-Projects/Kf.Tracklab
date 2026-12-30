using Godot;
using System;

namespace TrackLab;
public partial class Studio
{
    bool lapScreen,lapList,lapFull,chooseB;
    int lapOffset,lapPage=1;
    LapPlot? plot;
    LapChannel lapChannel;
    TraceMap? localMap;
    Rect2 listRect,lapTraceFocus,lapPickerFocus;
    bool SavedLaps=>dialog==Dialog.Telemetry;
    bool CanOpenLaps=>!lapScreen && !confirmExit && !ConfirmingRecovery && !deskOpen && !mixOpen &&
        (SavedLaps && detail!=null && !loadingHistory && historyLaps.Rows.Count>0 ||
         dialog==Dialog.None && view==View.Race && !race.FreeDrive && racePaused && practice==null && !pitPanel && !pauseHelp && weatherChoice<0);
    string AllLapsTitle=>usingPad?padButtons[2]==JoyButton.Y?"All laps   ›":"All laps    Y":"All laps    L";
    LapReview Browser=>SavedLaps?historyLaps:liveLaps;
    TraceMap LapMap=>localMap!;
    // At 960 × 600 the canvas still reports 1280 × 800 logical pixels.
    bool SplitLaps=>Size.Y<772 || GetWindow().Size.Y<720;
    bool LapListOnly=>SplitLaps && lapList;
    static readonly Color LapBg=new("101820"),LapGrid=new("334451");
    Color LapColor(bool b)=>paletteIndex==3?new Color(b?"007184":"ac4300"):b?AiPaint:HumanPaint;

    void OpenLapReview()
    {
        if(!SavedLaps)
        {
            liveLaps.Add(OpenLap("Current"),true);
            if(sessionMap==null) localMap??=new TraceMap(new RunInfo{Length=layout.Length,Width=track.Width,
                Turns=Gates(layout),Sectors=guide?.Sectors,Centreline=CoursePoints(layout)});
        }
        localMap??=new TraceMap((SavedLaps?historyMap:sessionMap)!);
        Browser.EnsureSelection();
        lapScreen=true;
        lapList=false;
        if(LapMap.Cursor<0) LapMap.Step(1);
        RefreshPair();
        targets.Clear();
        keyboardFocus=!usingPad;
        QueueRedraw();
    }
    void ReleaseLapReview()
    {
        ClearLapRange();
        lapScreen=lapList=chooseB=false;
        lapOffset=0;
        localMap=null;
        plot=null;
    }
    void CloseLapReview()
    {
        ClearLapRange();
        lapTraceFocus=lapPickerFocus=default;
        lapScreen=false;
        keyboardFocus=false;
        plot=null;
        targets.Clear();
        padArea=default;
        QueueRedraw();
    }
    void RefreshPair()
    {
        plot=new(Browser.Left,Browser.Right,lapChannel,lapFull,LapMap.Sectors,LapMap.Length);
        QueueRedraw();
    }
    void ShowLapList(bool show)
    {
        if(show!=lapList)
        {
            if(lapList) lapPickerFocus=padArea;
            else lapTraceFocus=padArea;
        }
        // A pointer used over the list should not move the cursor when
        // the chart reappears underneath it. Preserve its selected section.
        if(SplitLaps)
        {
            rangeDragging=false;
            plotArea=default;
            LapMap.Scrub(0);
        }
        lapList=show;
        padArea=default;
        targets.Clear();
        QueueRedraw();
    }
    void SelectSide(bool b)
    {
        chooseB=b;
        lapPickerFocus=default;
        lapOffset=Math.Max(0,(b?Browser.B:Browser.A)-1);
        ShowLapList(true);
    }
    void PinLap(int index,bool b)
    {
        Browser.Assign(b,index);
        chooseB=!b;
        RefreshPair();
    }
    void ScrollLaps(int delta)
    {
        lapOffset=Math.Clamp(lapOffset+delta,0,Math.Max(0,Browser.Rows.Count-lapPage));
        QueueRedraw();
    }
    void StepLapView(int direction)
    {
        if(LapListOnly || listRect.HasPoint(padArea.GetCenter()) && padArea!=default)
            ScrollLaps(direction*lapPage);
        else StepLapTurn(direction);
        QueueRedraw();
    }

    bool LapInput(Key code,bool shift=false)
    {
        if(code is Key.Shift or Key.Ctrl or Key.Meta or Key.Alt) return false;
        if(!usingPad) keyboardFocus=true;
        if(padArea==default && drawnPage==CurrentPage) padArea=FocusedTarget().Area;
        switch(code)
        {
            case Key.Escape: BackFromLapRange(); break;
            case Key.Z: ToggleLapRange(); break;
            case Key.Enter: case Key.KpEnter: ActivateMenuFocus(); break;
            case Key.X: Browser.Swap(); RefreshPair(); break;
            case Key.Y: ShowLapList(!lapList); break;
            case Key.A: SelectSide(false); break;
            case Key.B: SelectSide(true); break;
            case Key.Q: case Key.E: StepLapView(code==Key.Q?-1:1); break;
            case Key.Pageup: case Key.Pagedown: ScrollLaps(code==Key.Pageup?-lapPage:lapPage); break;
            case Key.Left: case Key.Right:
                if(!LapListOnly) LapMap.Scrub((code==Key.Left?-1:1)*(shift?1:10)/LapMap.Length);
                else MovePadFocus(code==Key.Left?Vector2.Left:Vector2.Right);
                break;
            case Key.Up: case Key.Down: MovePadFocus(code==Key.Up?Vector2.Up:Vector2.Down); break;
            case Key.F11: return false;
        }
        QueueRedraw();
        return true;
    }
    bool LapPad(JoyButton button)
    {
        switch(button)
        {
            case JoyButton.A: ActivateMenuFocus(); break;
            case JoyButton.B: BackFromLapRange(); break;
            case JoyButton.RightStick: ToggleLapRange(); break;
            case JoyButton.X: Browser.Swap(); RefreshPair(); break;
            case JoyButton.Y: ShowLapList(!lapList); break;
            case JoyButton.LeftShoulder: case JoyButton.RightShoulder:
                StepLapView(button==JoyButton.LeftShoulder?-1:1); break;
            case JoyButton.DpadLeft: MovePadFocus(Vector2.Left); break;
            case JoyButton.DpadRight: MovePadFocus(Vector2.Right); break;
            case JoyButton.DpadUp: MovePadFocus(Vector2.Up); break;
            case JoyButton.DpadDown: MovePadFocus(Vector2.Down); break;
        }
        QueueRedraw();
        return true;
    }

    void DrawLapReview()
    {
        if(plot==null) return;
        var panel=new Rect2(Vector2.Zero,Size);
        Register(panel);
        Box(panel,Panel);
        float x=Math.Clamp(Size.X*.026f,20,60),r=Size.X-x,w=r-x;
        float bottom=Size.Y-39;
        float panelEnd=SplitLaps?bottom:Math.Min(620,535+(Size.Y-772)*.3f);
        listRect=default;
        Button(new(x,10,135,34),SavedLaps?"Run history":"Pause",CloseLapReview,"back");
        bool chase=!SavedLaps && Browser.Left is { Driver:"You" or "Shared" } a && a.Stint==Browser.Stint;
        float edge=r-207;
        if(chase)
        {
            int lap=Browser.Left!.Lap.Number;
            string action=RangeActive?"Chase section":$"Chase A  ·  L{lap}";
            Button(new(edge-155,10,155,34),pushTest?.SourceLap!=null?"Stop chase":action,()=>ChaseLap(lap),
                hint:RangeActive?"Test the selected turns from lap A":"Try the clean human turns from lap A on private AI laps");
            edge-=165;
        }
        if(!LapListOnly)
        {
            Button(new(edge-123,10,123,34),RangeActive?"Full track":"Zoom line",ToggleLapRange,
                hint:"Drag across the graph or zoom around the cursor");
            edge-=133;
        }
        float badge=SavedLaps?0:TrackBadge(x+155,27);
        Label(SavedLaps?detail!.Info.Track:track.DisplayTitle,x+155+badge,27,21,Text,bold,0,edge-x-285-badge);
        Label(SavedLaps?detail!.Info.Car:CarNames[ClassId],edge-5,27,14,Dim,bold,1,112);
        Button(new(r-197,10,78,34),"Swap",Browser.B>=0?()=>{Browser.Swap(); RefreshPair();}:null);
        Button(new(r-110,10,110,34),"You vs AI",()=>{Browser.Reset();RefreshPair();},hint:"Reset to the fastest eligible pair");
        // Inspect the graph before drawing the cards so weather and splits
        // reflect the same cursor distance, even when the pointer stops.
        var (sampleA,sampleB)=LapListOnly?(AtMetres(plot.A,LapMap.Cursor),AtMetres(plot.B,LapMap.Cursor)):
            DrawLapPlot(x,r,255,panelEnd,plot);
        void Card(float l,bool b,ReviewLap? row)
        {
            var area=new Rect2(l,55,(w-12)/2,57);
            var tint=LapColor(b);
            Box(area,Hot(area)?Divider:Hover,8);
            Box(new(l+12,68,31,31),tint,5);
            Label(b?"B":"A",l+27,84,17,paletteIndex==3?White:Shade,bold,.5f);
            string title=row==null?"Select a lap":$"{row.Driver}    /    Stint {row.Stint}    /    Lap {row.Lap.Number}";
            Label(title,l+57,73,16,Text,bold,0,area.Size.X-165);
            Label(row?.Status??"—",area.End.X-14,73,13,tint,bold,1,100);
            var sample=b?sampleB:sampleA;
            string sub=row==null?"Complete another lap":sample?.Compound??row.Tyre;
            if(row!=null && row.WeatherAt(sample) is {Length:>0} weather) sub+="   ·   "+weather;
            if(row!=null && row.Trace.IsEmpty) sub+=!SavedLaps && runId==""?"   ·   Recording off":"   ·   No samples";
            if(sample is {} at)
            {
                if(at.TrackTempC.HasValue) sub+=$"   ·   Track {at.TrackTempC:F1} °C";
                if(at.Rainfall.HasValue) sub+=$"   ·   Rain {at.Rainfall*100:F0}%";
                if(at.LocalWater.HasValue) sub+=$"   ·   Water {at.LocalWater*100:F0}%";
                sub+=$"   ·   Wear {at.Wear*100:F0}%";
            }
            Label(sub,l+57,96,13,Dim,medium,0,area.Size.X-103);
            Label("›",area.End.X-13,96,20,Text,bold,1);
            Register(area,()=>SelectSide(b),"Choose another lap for "+(b?"B":"A"),!b && !lapList?PadFocus.Initial:PadFocus.Item);
        }
        Card(x,false,Browser.Left);
        Card(x+(w+12)/2,true,Browser.Right);
        DrawLapTimes(x,r,sampleA,sampleB,plot);
        if(SplitLaps)
            Button(new(r-132,121,132,31),lapList?"Show trace":"All laps",()=>ShowLapList(!lapList));
        if(!SplitLaps || lapList) DrawLapList(x,r,SplitLaps?255:panelEnd+4,bottom);
        Line(x,bottom+4,r,bottom+4,Divider);
        string view=SplitLaps?"Y   Trace / Laps     ":"";
        string zoom=LapListOnly?"":usingPad?"Press RS   Zoom     ":"Drag / Z   Zoom     ";
        string hints=usingPad?"B   Back     "+view+zoom+"X   Swap     LB / RB   Turn or page     Right stick   Scrub     A   Select":
            "Esc   Back     "+view+zoom+"A / B   Pick lap     X   Swap     Q / E   Turn     ← →   Scrub     Tab   Focus     Enter   Select";
        Label(hints,x,bottom+21,13,Dim,medium,0,w);
    }
    void DrawLapTimes(float x,float r,TracePoint? sampleA,TracePoint? sampleB,LapPlot data)
    {
        var a=Browser.Left;
        var b=Browser.Right;
        string why(ReviewLap? row)=>row?.Status switch {
            "Timed"=>"", "Current"=>"Lap in progress", "Shared"=>"Shared · No solo credit",
            "Invalid"=>"Invalid · No record", "Weather"=>"Weather practice · Review only · No records or lessons",
            "Partial" or "Pit / reset" or "Pit"=>"Incomplete · Gaps excluded",
            null=>"Choose two laps for gaps", _=>row.Status+" · No record" };
        string note=why(a);
        if(note!=why(b) && why(b)!="") note+=(note!=""?"   /   ":"")+why(b);
        string differences=a!=null && b!=null?a.Differences(b,sampleA,sampleB):"";
        if(differences!="") note+=(note==""?"":"   /   ")+differences;
        if(note=="") note="Timed laps   ·   Best sectors are shown separately in "+(SavedLaps?"Run history":"Pause");
        Label(note,x,136,13,Dim,medium,0,r-x-(SplitLaps?150:0));
        float w=(r-x-30)/4;
        for(int i=0;i<4;i++)
        {
            float l=x+(w+10)*i;
            var frame=new Rect2(l,158,w,84);
            Box(frame,Dark,7);
            float av=a?.Time(i)??0,bv=b?.Time(i)??0;
            long delta=ClockMs(bv)-ClockMs(av);
            bool both=av>0 && bv>0;
            bool excluded=data.PartsA[i].Compromised || data.PartsB[i].Compromised;
            string gap=!both?"—":excluded?"No comparison":delta==0?"Even":$"{(delta>0?"A":"B")}  {Math.Abs(delta)/1000f:F3} s";
            Label(i==0?"LAP":$"S{i}",l+13,176,14,Dim,bold);
            Label(gap,l+w-13,176,14,!both || excluded || delta==0?Dim:LapColor(delta<0),bold,1);
            void Value(float value,float y,bool right)
            {
                Label(right?"B":"A",l+13,y,14,LapColor(right),bold);
                var part=(right?data.PartsB:data.PartsA)[i];
                if(value>0) Label(part.Label,l+36,y,13,part.Compromised?Text:Dim,medium,0,w-138);
                string label=i==0 && value>0?TimeLabel(value):SplitLabel(value);
                Label(label,l+w-13,y,16,Text,bold,1);
            }
            Value(av,202,false); Value(bv,226,true);
        }
    }

    void DrawLapList(float x,float r,float top,float bottom)
    {
        float w=r-x,cols=w-135;
        int n=Browser.Rows.Count;
        listRect=new(x,top,w,bottom-top);
        lapPage=Math.Max(1,(int)((bottom-top-43)/40));
        lapOffset=Math.Min(lapOffset,Math.Max(0,n-lapPage));
        Label("STINT   /   LAP",x+8,top+18,12,Dim,bold);
        Label("DRIVER",x+.15f*cols,top+18,12,Dim,bold);
        Label("TYRE",x+.265f*cols,top+18,12,Dim,bold);
        Label("STATUS",x+.38f*cols,top+18,12,Dim,bold);
        float End(int col)=>x+cols*(.705f+col*.098f);
        for(int i=0;i<4;i++) Label(i==0?"TIME":$"S{i}",End(i),top+18,12,Dim,bold,1);
        Button(new(r-118,top+3,33,30),"‹",lapOffset>0?()=>ScrollLaps(-lapPage):null,hint:"Previous laps");
        Label($"{lapOffset+1}/{n}",r-59,top+18,12,Dim,bold,.5f,48);
        Button(new(r-33,top+3,33,30),"›",lapOffset+lapPage<n?()=>ScrollLaps(lapPage):null,hint:"Next laps");
        for(int j=0;j<lapPage && lapOffset+j<n;j++)
        {
            int index=lapOffset+j;
            var row=Browser.Rows[index];
            float y=top+57+40*j;
            bool a=index==Browser.A,b=index==Browser.B;
            var area=new Rect2(x,y-19,w,38);
            if(a || b || Hot(area)) Box(area,a || b?new Color(LapColor(b),.10f):Hover,5);
            else if(j%2==0) Box(area,Dark,5);
            Label(row.Key,x+9,y,14,Text,bold);
            Label(row.Driver,x+cols*.15f,y,14,Text,bold);
            Label(row.Tyre,x+cols*.265f,y,14,Dim,medium,0,.11f*cols);
            Label(row.Status,x+cols*.38f,y,14,Dim,medium,0,.16f*cols);
            Label(row.Time(0)>0?TimeLabel(row.Time(0)):row.Progress>0?$"{row.Progress:0} m":"—",End(0),y,14,Text,bold,1);
            for(int i=1;i<=3;i++) Label(SplitLabel(row.Time(i)),End(i),y,14,Text,medium,1);
            Register(area,()=>PinLap(index,chooseB));
            void Pin(float l,bool right,bool active)
            {
                var cell=new Rect2(l,y-15,52,30);
                Box(cell,active?LapColor(right):Hot(cell)?Divider:Hover,5);
                Center(right?"B":"A",cell,14,active?(paletteIndex==3?White:Shade):Text,bold);
                bool focus=lapList && chooseB==right && index==Math.Max(0,right?Browser.B:Browser.A);
                Register(cell,()=>PinLap(index,right),$"Pin lap {row.Lap.Number} as {(right?"B":"A")}",focus?PadFocus.Initial:PadFocus.Item);
            }
            Pin(r-118,false,a); Pin(r-57,true,b);
        }
    }
}
