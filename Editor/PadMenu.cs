using Godot;
using System;

namespace TrackLab;

public partial class Studio
{
    bool usingPad, stickLatched, keyboardFocus;
    readonly StyleBoxFlat padOutline=new() { DrawCenter=false, BorderColor=Colors.White,
        BorderWidthLeft=3, BorderWidthTop=3, BorderWidthRight=3, BorderWidthBottom=3,
        CornerRadiusTopLeft=10, CornerRadiusTopRight=10, CornerRadiusBottomLeft=10, CornerRadiusBottomRight=10 };
    Rect2 padArea;
    // Targets are rebuilt on every draw. Never activate a callback from
    // the previous screen if another button arrives before the next draw.
    readonly record struct PadPage(Dialog Dialog, bool Home, bool Controller, bool Paused,
        bool Pit, RecoveryPrompt Prompt, bool Exit, bool Mix, bool Desk, bool Help, bool Weather, bool Forecast, VoiceList Voices,
        bool Laps,bool List,bool Recovery,int Subpage,bool Tools,PauseView Tab);
    PadPage drawnPage;
    PadPage CurrentPage => new(dialog,home,controllerOpen,view==View.Race && racePaused,
        pitPanel,recoveryPrompt,confirmExit,mixOpen,deskOpen,pauseHelp,weatherChoice>=0,forecastOpen,voiceList,
        lapScreen,lapScreen && lapList,backInPit,MenuSubpage,pauseTools,ActivePauseView);
    int MenuSubpage => sceneLab!=null ? -100 : deskOpen ? (deskTab!=0?1:InLogReport?2:0) : ReviewingCorner ? (example==null?1:2) : dialog switch {
        Dialog.Graphics=>settingsPage,
        Dialog.Library=>searchDraft!=null?int.MinValue+1:importPreview!=null?int.MinValue:revisions!=null?-1-revisionPage:page,
        Dialog.Layouts=>venuePage,
        Dialog.GhostLibrary=>deletingGhost!=null?-1:ghostPage,
        _=>0
    };
    bool PadMenuOpen => confirmExit || mixOpen || !benchmarking && (deskOpen
        ? view!=View.Race || racePaused
        : dialog!=Dialog.None || home && opening>=Sting || view==View.Race && (racePaused || backInPit || ReviewingCorner));

    bool KeyboardMenuOpen => confirmExit || (!benchmarking && !mixOpen && dialog!=Dialog.Save &&
        (PadMenuOpen || deskOpen && (view!=View.Race || racePaused)));

    bool BackToGraphics()
    {
        if(dialog!=Dialog.Graphics || controllerOpen || settingsPage<2 || deskOpen) return false;
        GraphicsPage(settingsPage==ResultDevicePage?deviceOrigin:0);
        return true;
    }

    // Keep gestures scoped to the visible list. A two-finger swipe delivers
    // many fractional events, even as the fingers come to rest.
    Rect2 menuList;
    float scrollRemainder;
    ulong lastScroll;
    PadPage scrollPage;
    int ListStep(float vertical,float threshold)
    {
        ulong now=Time.GetTicksMsec();
        if(scrollPage!=CurrentPage || now-lastScroll>320 || scrollRemainder*vertical<0)
            scrollRemainder=0;
        scrollPage=CurrentPage;
        lastScroll=now;
        scrollRemainder+=vertical;
        if(Math.Abs(scrollRemainder)<threshold) return 0;
        scrollRemainder=0;
        return Math.Sign(vertical);
    }

    bool PanMenu(InputEvent input)
    {
        if(input is not (InputEventPanGesture or InputEventMouseButton { Pressed:true,
            ButtonIndex:MouseButton.WheelDown or MouseButton.WheelUp })) return false;
        if(confirmExit || ConfirmingRecovery || mixOpen || deskOpen || drag!=Drag.None || drawnPage!=CurrentPage) return false;
        var area=lapScreen?listRect:dialog is Dialog.Library or Dialog.Layouts or Dialog.Telemetry or Dialog.GhostLibrary?menuList:default;
        if(!area.HasArea()) return false;
        int direction;
        if(input is InputEventPanGesture pan)
        {
            if(!area.HasPoint(pan.Position) || Math.Abs(pan.Delta.X)>Math.Abs(pan.Delta.Y)) return false;
            direction=ListStep(pan.Delta.Y,lapScreen?1.5f:4);
        }
        else
        {
            var click=(InputEventMouseButton)input;
            if(!area.HasPoint(click.Position)) return false;
            direction=ListStep((click.ButtonIndex==MouseButton.WheelDown?1:-1)*
                (click.Factor>0?click.Factor:1),1);
        }
        if(direction==0) return true;
        if(lapScreen) { ScrollLaps(direction); return true; }
        return PageMenu(direction);
    }

    bool PageMenu(int direction)
    {
        if(drawnPage!=CurrentPage) return false;
        if(deskOpen)
        {
            if(deskTab!=0 || InLogReport) return false;
            ScrollLog(direction*rowCount);
            return true;
        }
        if(lapScreen) return false;
        if(dialog==Dialog.Paving) { StepPaving(direction); return true; }
        if(dialog==Dialog.GhostLibrary) { StepGhostPage(direction); return true; }
        if(dialog==Dialog.Telemetry)
        {
            int next=runIndex+direction;
            if(!loadingHistory && next>=0 && next<runHistory.Length)
            {
                targets.Clear();
                SelectRun(next);
            }
            return true;
        }
        if(dialog==Dialog.Layouts)
        {
            int next=venuePage+direction;
            if(next>=0 && next*RoutesPerPage<venueRoutes.Length)
            {
                targets.Clear();
                ShowRoutePage(next);
            }
            return true;
        }
        if(dialog!=Dialog.Library || importPreview!=null || searchDraft!=null) return false;
        if(revisions!=null)
            revisionPage=Math.Clamp(revisionPage+direction,0,Math.Max(0,(revisions.Length-1)/RevisionsPerPage));
        else page=Math.Clamp(page+direction,0,Math.Max(0,(saved.Length-1)/3));
        if(drawnPage!=CurrentPage) targets.Clear();
        QueueRedraw();
        return true;
    }

    // The log and flag guide draw on top of a still-clickable page. Limit
    // keyboard focus to the controls registered after the desk background.
    int FirstMenuTarget()
    {
        if(!deskOpen || confirmExit) return 0;
        var area=DeskArea;
        for(int i=targets.Count-1;i>=0;i--)
            if(targets[i].Area==area) return i+1;
        return targets.Count;
    }

    Target FocusedTarget()
    {
        Target best=default;
        // Keyboard starts at Open designer and the first driver voice.
        // A connected pad retains its one-press Hotlap shortcut.
        bool first=keyboardFocus && voiceList==VoiceList.Closed && !confirmExit && !deskOpen && !mixOpen &&
            (dialog==Dialog.Setup && !workshopOpen || home && dialog==Dialog.None);
        for(int i=FirstMenuTarget();i<targets.Count;i++)
        {
            var target=targets[i];
            if(target.Pad==PadFocus.None) continue;
            if(target.Area==padArea) return target;
            if(best.Click==null || !first && target.Pad>best.Pad) best=target;
        }
        return best;
    }

    void DrawPadFocus()
    {
        // The live lab shows menu focus without turning the steering stick into a menu stick.
        bool live=sceneLab is { Live:true };
        if(usingPad || !KeyboardMenuOpen && !mixOpen && !live) keyboardFocus=false;
        var page=CurrentPage;
        // Arrive in History ready to scrub, even from a focused launcher.
        if(page.Dialog==Dialog.Telemetry && !page.Laps && drawnPage.Dialog!=Dialog.Telemetry) keyboardFocus=false;
        if (drawnPage!=page)
        {
            var previousArea=padArea;
            padArea=drawnPage.Laps && page.Laps && drawnPage.List!=page.List
                ? (page.List?lapPickerFocus:lapTraceFocus)
                : drawnPage.Voices!=VoiceList.Closed && page.Voices==VoiceList.Closed &&
                page.Dialog==Dialog.Setup && !confirmExit && !mixOpen && !deskOpen
                ? VoiceField(drawnPage.Voices) : default;
            if(page.Paused && drawnPage.Paused && drawnPage.Tools && !page.Tools) padArea=PauseToolsButton;
            if(page.Paused && drawnPage.Paused && drawnPage.Tab!=page.Tab && page.Tools==drawnPage.Tools)
                padArea=previousArea;
            if(page.Dialog==Dialog.Setup && drawnPage.Dialog is Dialog.StartWeather or Dialog.StartReview)
                padArea=weatherButton;
            if(page.Dialog==Dialog.StartReview && drawnPage.Dialog==Dialog.GhostLibrary)
                padArea=ghostPickerButton;
            if(page.Dialog==Dialog.GhostLibrary && drawnPage.Dialog==Dialog.GhostLibrary && drawnPage.Subpage==-1)
                padArea=ghostReturnArea;
            if(drawnPage.Prompt!=RecoveryPrompt.None && page.Prompt==RecoveryPrompt.None && page.Paused)
            {
                padArea=drawnPage.Prompt==RecoveryPrompt.Tow?PauseTowButton:PauseCrashButton;
                keyboardFocus=!usingPad;
            }
            if(drawnPage.Subpage==-100 && page.Paused && !confirmExit && sceneLab==null)
            {
                padArea=PauseLabButton;
                if(!drawnPage.Paused) keyboardFocus=!usingPad;
            }
            if(page.Dialog==Dialog.None && drawnPage.Dialog==Dialog.FirstDrive && (page.Home || page.Paused))
                padArea=firstDriveButton;
            if(drawnPage.Pit && !page.Pit && page.Paused && page.Dialog==Dialog.None)
                foreach(var target in targets) if(target.Click==TogglePitPanel) padArea=target.Area;
            if(page.Home && page.Dialog==Dialog.None && drawnPage.Dialog==Dialog.About)
                padArea=aboutButton;
            if(page.Dialog==Dialog.Library && drawnPage.Dialog==Dialog.Library && page.Subpage>=0 &&
                drawnPage.Subpage>=0 && page.Subpage!=drawnPage.Subpage)
                padArea=firstSavedCircuit;
            if(page.Dialog==Dialog.Library && drawnPage.Dialog==Dialog.Landscape)
            {
                foreach(var target in targets) if(target.Click==BlankCircuit) padArea=target.Area;
                keyboardFocus=!usingPad;
            }
            if(page.Dialog==Dialog.Layouts && drawnPage.Paused)
            {
                foreach(var target in targets) if(target.Click==StartTestGround) padArea=target.Area;
                keyboardFocus=!usingPad;
            }
            if(page.Dialog==Dialog.Library && page.Subpage>=0 && drawnPage.Subpage==int.MinValue+1 && searchCancelled)
            {
                padArea=searchArea;
                keyboardFocus=!usingPad;
            }
            if(page.Home && page.Dialog==Dialog.None && drawnPage.Dialog==Dialog.Library && returnToHotlap)
            {
                padArea=chosenMode==SessionMode.Hotlap?hotlapButton:practiceDayButton;
                keyboardFocus=!usingPad;
                returnToHotlap=false;
            }
            if(ReviewingCorner && example==null && drawnPage is {Dialog:Dialog.None,Subpage:2,Desk:false})
                padArea=examplesButton;
            if(page.Dialog==Dialog.Graphics && drawnPage.Dialog==Dialog.Graphics)
            {
                if(drawnPage.Subpage==DevicePage && page.Subpage==0)
                    padArea=graphicsDeviceButton;
                if(drawnPage.Subpage==ResultDevicePage && page.Subpage==deviceOrigin)
                    padArea=deviceButton;
            }
            if(drawnPage.Dialog==Dialog.Layouts && page.Dialog==Dialog.Library && venueOriginArea.HasArea())
            {
                padArea=venueOriginArea;
                keyboardFocus=!usingPad;
            }
        }
        drawnPage=page;
        if (!keyboardFocus && (selectedPad<0 || !PadMenuOpen && !live)) { padArea=default; return; }
        if(EditingPaint)
        {
            padArea=paintButton;
            if(usingPad || keyboardFocus) DrawStyleBox(padOutline,toneArea.Merge(hueRail).Grow(7));
            return;
        }
        var best=FocusedTarget();
        padArea=best.Area;
        if ((!usingPad && !keyboardFocus) || best.Click==null || controllerOpen && (bindAction>=0 || padTesting)) return;
        DrawStyleBox(padOutline,padArea.Grow(padArea.Size.Y<34?2:4));
        // Distinguish keyboard focus from the currently pinned lap or channel.
        if(keyboardFocus && lapScreen && !confirmExit && !deskOpen && !mixOpen)
            Box(new(padArea.Position.X+6,padArea.End.Y-5,padArea.Size.X-12,3),High,1);
    }

    void CycleMenuFocus(bool backwards)
    {
        int first=FirstMenuTarget();
        int index=first;
        while(index<targets.Count && targets[index].Area!=padArea) index++;
        if(index==targets.Count) return;
        for(int i=first;i<targets.Count;i++)
        {
            index+=backwards?-1:1;
            if(index<first) index=targets.Count-1;
            if(index==targets.Count) index=first;
            if(targets[index].Pad==PadFocus.None) continue;
            padArea=targets[index].Area;
            PlayCue(Cue.Focus);
            return;
        }
    }

    bool LiveLabKey(Key code)
    {
        if(code is not (Key.Bracketleft or Key.Bracketright or Key.Pageup or Key.Pagedown or Key.Enter or Key.KpEnter))
            return false;
        usingPad=false;
        keyboardFocus=true;
        if(code is Key.Enter or Key.KpEnter) ActivateMenuFocus();
        else StepLabFocus(code is Key.Bracketleft or Key.Pageup);
        QueueRedraw();
        return true;
    }

    void StepLabFocus(bool backwards)
    {
        if(drawnPage!=CurrentPage || targets.Count==0) return;
        if(padArea==default) padArea=FocusedTarget().Area;
        else CycleMenuFocus(backwards);
    }

    bool MenuKey(InputEventKey key)
    {
        if(dialog==Dialog.Library && !confirmExit && !deskOpen && !mixOpen && revisions==null && importPreview==null &&
            LibrarySearchKey(key)) return true;
        if(!KeyboardMenuOpen || drag!=Drag.None || key.CtrlPressed || key.MetaPressed || key.AltPressed) return false;
        if(!confirmExit && controllerOpen && (padTesting || bindAction>=0 || tuneDrag>=0)) return false;
        var code=key.Keycode;
        if(WorkshopKey(key)) return true;
        if(!confirmExit && !ConfirmingRecovery)
        {
            if(ReviewingCorner && key.ShiftPressed && code is Key.Left or Key.Right)
            { MoveLessonCursor(code==Key.Left?-1:1); return true; }
            if(code==Key.Escape && deskOpen && InLogReport) { CloseReport(); return true; }
            if(code==Key.Escape && BackToGraphics()) return true;
            if(code is Key.Pageup or Key.Pagedown && PageMenu(code==Key.Pageup?-1:1)) return true;
        }
        // Tab uses the regular menu path on both live and saved lap screens.
        // A pointer can hide focus even when a connected pad retains an area.
        if(lapScreen && !confirmExit && !deskOpen && !mixOpen && code!=Key.Tab)
            return LapInput(code,key.ShiftPressed);
        if(sceneLab==null && code==Key.L && CanOpenLaps) { OpenLapReview(); return true; }
        if(EditingPaint) return PaintKey(code,key.ShiftPressed);
        if(code==Key.Escape)
        {
            if(!confirmExit && !deskOpen && voiceList!=VoiceList.Closed) { SetVoiceList(VoiceList.Closed); return true; }
            bool back=keyboardFocus && dialog==Dialog.None && !confirmExit && !ConfirmingRecovery && !deskOpen;
            if(dialog is not (Dialog.StartWeather or Dialog.StartTyres or Dialog.StartReview or Dialog.GhostLibrary))
                keyboardFocus=false;
            QueueRedraw();
            if(back && view==View.Race && racePaused && weatherChoice<0 && (pitPanel || pauseHelp || pauseTools))
                return PadMenuButton(JoyButton.B);
            return back && home;
        }
        if(code==Key.Space && keyboardFocus && !confirmExit && !ConfirmingRecovery)
        {
            ActivateMenuFocus();
            return true;
        }
        if(code is not (Key.Tab or Key.Left or Key.Right or Key.Up or Key.Down or Key.Enter or Key.KpEnter))
            return false;
        if(!confirmExit && !ConfirmingRecovery && !deskOpen)
        {
            // Timing views own their shortcuts. In History, Up/Down moves
            // focus to controls and Tab returns to the graph.
            if(dialog==Dialog.Telemetry && !lapScreen && detail!=null && !loadingHistory)
            {
                if(code==Key.Tab) { keyboardFocus=false; return false; }
                if(code is Key.Left or Key.Right && (!keyboardFocus || key.ShiftPressed)) return false;
            }
            if(sceneLab==null && dialog==Dialog.None && view==View.Race && racePaused && !pitPanel && !pauseHelp && !forecastOpen)
            {
                if(weatherChoice<0 && code is (Key.Left or Key.Right) &&
                    (!keyboardFocus || key.ShiftPressed || !pauseTools && !PauseTabs.HasPoint(padArea.GetCenter()) && padArea!=PauseWeatherButton && padArea!=PauseLabButton &&
                        padArea!=PauseBoxButton && padArea!=PauseTowButton)) return false;
                if(weatherChoice>=0 && code is (Key.Left or Key.Right or Key.Enter or Key.KpEnter) &&
                    (!keyboardFocus || drawnPage==CurrentPage && FocusedTarget().Pad==PadFocus.Initial)) return false;
            }
        }
        if(code is Key.Enter or Key.KpEnter)
        {
            if(!keyboardFocus) return false;
            ActivateMenuFocus();
            return true;
        }
        bool starting=!keyboardFocus;
        keyboardFocus=true;
        QueueRedraw();
        if(drawnPage!=CurrentPage || targets.Count==0) return true;
        if(starting) padArea=default;
        padArea=FocusedTarget().Area;
        if(code==Key.Tab)
        {
            if(!starting || key.ShiftPressed) CycleMenuFocus(key.ShiftPressed);
        }
        else MovePadFocus(code switch {
            Key.Left=>Vector2.Left, Key.Right=>Vector2.Right, Key.Down=>Vector2.Down, _=>Vector2.Up
        });
        return true;
    }

    void ActivateMenuFocus()
    {
        if(drawnPage!=CurrentPage || padArea==default) return;
        var target=FocusedTarget();
        if(target.Area!=padArea || target.Click==null) return;
        Activate(target);
        QueueRedraw();
    }

    void MovePadFocus(Vector2 direction)
    {
        if (padArea==default || drawnPage!=CurrentPage) return;
        if(voiceList!=VoiceList.Closed && !confirmExit && !mixOpen && !deskOpen && direction.X!=0)
        {
            var role=direction.X<0?VoiceList.Driver:VoiceList.Engineer;
            if(role!=voiceList) { SetVoiceList(role); PlayCue(Cue.Focus); }
            return;
        }
        var next=NextMenuFocus(padArea,direction);
        if (next!=padArea) PlayCue(Cue.Focus);
        padArea=next;
        QueueRedraw();
    }

    Rect2 NextMenuFocus(Rect2 current,Vector2 direction)
    {
        float score=float.PositiveInfinity;
        var next=current;
        // A split row must not pull Down past a nearer full-width button.
        bool pauseColumn=direction.Y!=0 && view==View.Race && racePaused && dialog==Dialog.None &&
            !confirmExit && !ConfirmingRecovery && !mixOpen && !deskOpen && !pitPanel && !lapScreen &&
            !forecastOpen && weatherChoice<0 && sceneLab==null && current.End.X<=PauseLeft+264;
        for(int i=FirstMenuTarget();i<targets.Count;i++)
        {
            var target=targets[i];
            if (target.Pad==PadFocus.None) continue;
            if(pauseColumn && target.Area.End.X>PauseLeft+264) continue;
            var delta=target.Area.GetCenter()-current.GetCenter();
            float forward=delta.Dot(direction);
            if (forward<1) continue;
            // Prefer a neighbour in the same row or column even for wide buttons.
            float side=Math.Abs(delta.Cross(direction));
            // These panels mix wide and narrow rows. Left/right stays on a
            // single row. Up/down visits the next row, then the closest column.
            bool rows=home && dialog==Dialog.None && !mixOpen && !confirmExit && !deskOpen &&
                (current==hotlapButton || current==practiceDayButton || target.Area==hotlapButton || target.Area==practiceDayButton) ||
                direction.X!=0 && racePaused && (current==PauseBoxButton || current==PauseTowButton ||
                    dialog==Dialog.None && !pitPanel && !lapScreen && !pauseHelp && weatherChoice<0 &&
                    !confirmExit && !ConfirmingRecovery && !deskOpen && !mixOpen && sceneLab==null &&
                    PauseTabs.HasPoint(current.GetCenter())) ||
                !mixOpen && (!confirmExit && (playback!=null || libraryOpen) ||
                dialog is Dialog.KerbPaint or Dialog.Barriers or Dialog.Paving or Dialog.StartReview or Dialog.GhostLibrary
                    or Dialog.ObjectTools ||
                dialog==Dialog.Graphics && !controllerOpen ||
                weatherChoice>=0 && dialog==Dialog.None && !confirmExit && !deskOpen);
            if(rows && direction.X!=0 && side>=1) continue;
            float cost=forward+(rows || pauseColumn?side/Math.Max(1f,Size.X):side*2);
            if (cost>=score) continue;
            score=cost;
            next=target.Area;
        }
        return next;
    }

    bool PadMotion(InputEventJoypadMotion motion)
    {
        if (controllerOpen) QueueRedraw();
        if (motion.Axis is not (JoyAxis.LeftX or JoyAxis.LeftY)) return controllerOpen;
        // A held steering input must not scroll through a newly opened menu.
        if (Math.Abs(motion.AxisValue)<.3f)
        {
            var other=motion.Axis==JoyAxis.LeftX?JoyAxis.LeftY:JoyAxis.LeftX;
            if (Math.Abs(Input.GetJoyAxis(selectedPad,other))<.3f) stickLatched=false;
            return controllerOpen;
        }
        if (stickLatched || Math.Abs(motion.AxisValue)<.65f) return controllerOpen;
        stickLatched=true;
        if (!PadMenuOpen || controllerOpen || drag!=Drag.None) return controllerOpen;
        usingPad=true;
        if((mixOpen && !confirmExit) || EditingPaint)
        {
            var key=motion.Axis==JoyAxis.LeftX ? motion.AxisValue>0?Key.Right:Key.Left :
                motion.AxisValue>0?Key.Down:Key.Up;
            return EditingPaint?PaintKey(key,FinePaint):NavigateMix(key);
        }
        MovePadFocus((motion.Axis==JoyAxis.LeftX?Vector2.Right:Vector2.Down)*Math.Sign(motion.AxisValue));
        return true;
    }

    void RotateGarageCar(float dt)
    {
        if (selectedPad<0 || !focused || isolated || drag!=Drag.None || confirmExit || mixOpen || deskOpen) return;
        float x=Input.GetJoyAxis(selectedPad,JoyAxis.RightX), y=Input.GetJoyAxis(selectedPad,JoyAxis.RightY);
        var stick=new Vector2(x,y).LimitLength();
        if (stick.Length()<=stickDead) return;
        usingPad=true;
        showroomYaw+=stick.X*dt*2.7f;
        showroomPitch=Math.Clamp(showroomPitch+stick.Y*dt*1.6f,.06f,1.53f);
        AimShowroom();
        QueueRedraw();
    }

    bool FinePaint=>!isolated && selectedPad>=0 && Input.IsJoyButtonPressed(selectedPad,JoyButton.X);

    bool PadMenuButton(JoyButton button)
    {
        if(!confirmExit && sceneLab!=null && button is not (JoyButton.A or JoyButton.DpadLeft or
            JoyButton.DpadRight or JoyButton.DpadUp or JoyButton.DpadDown))
        {
            if(button==JoyButton.B || button==padButtons[2]) CloseLab(false);
            return true;
        }
        if(ReviewingCorner && button is JoyButton.LeftShoulder or JoyButton.RightShoulder)
        { MoveLessonCursor(button==JoyButton.LeftShoulder?-1:1); return true; }
        if(WorkshopButton(button)) return true;
        if(!confirmExit && !deskOpen && dialog==Dialog.Library && revisions==null && importPreview==null)
        {
            if(searchDraft!=null)
            {
                if(button==JoyButton.X) { EditLibrarySearch(""); return true; }
                if(button==JoyButton.Start) { AcceptLibrarySearch(); return true; }
                if(button is JoyButton.LeftShoulder or JoyButton.RightShoulder) return true;
            }
            else if(button==JoyButton.B && libraryQuery.Length>0) { ClearLibrarySearch(); return true; }
        }
        if(!confirmExit && !ConfirmingRecovery && button is JoyButton.LeftShoulder or JoyButton.RightShoulder &&
            (deskOpen || dialog is Dialog.Library or Dialog.Layouts or Dialog.Paving or Dialog.GhostLibrary))
        {
            int step=button==JoyButton.LeftShoulder?-1:1;
            if(dialog is Dialog.Library or Dialog.Layouts && StepCircuitFocus(step) || PageMenu(step)) return true;
        }
        if(deskOpen && !confirmExit && button is not (JoyButton.A or JoyButton.DpadLeft or JoyButton.DpadRight or JoyButton.DpadUp or JoyButton.DpadDown))
            return false; // The controller maps B and Pause before forwarding other desk controls.
        if(lapScreen && !confirmExit && !deskOpen && !mixOpen) return LapPad(button);
        if(button==JoyButton.Y && padButtons[2]!=button && CanOpenLaps) { OpenLapReview(); return true; }
        if(EditingPaint)
        {
            PaintKey(button switch {
                JoyButton.DpadLeft=>Key.Left, JoyButton.DpadRight=>Key.Right,
                JoyButton.DpadUp=>Key.Up, JoyButton.DpadDown=>Key.Down,
                JoyButton.LeftShoulder=>Key.Q, JoyButton.RightShoulder=>Key.E,
                JoyButton.A or JoyButton.B=>Key.Enter, _=>Key.None
            },FinePaint);
            return true;
        }
        if(controllerOpen && !padBindings && !assistOptions && button is JoyButton.LeftShoulder or JoyButton.RightShoulder)
        {
            SelectTuneAxis((tuneAxis+(button==JoyButton.LeftShoulder?2:1))%3);
            return true;
        }
        if (button==JoyButton.B)
        {
            if (confirmExit) CancelExit();
            else if (ConfirmingRecovery) DismissRecoveryPrompt();
            else if (controllerOpen && driftAxis>=0) ClearPadTest();
            else if (controllerOpen) ControllerOptions();
            else if (dialog==Dialog.Graphics) { if(!BackToGraphics()) GraphicsOptions(); }
            else if (voiceList!=VoiceList.Closed) SetVoiceList(VoiceList.Closed);
            else if (dialog!=Dialog.None) CancelDialog();
            else if (forecastOpen) OpenForecast(false);
            else if (weatherChoice>=0) PreviewWeather(-1);
            else if (pitPanel) pitPanel=false;
            else if (view==View.Race && pauseTools) pauseTools=false;
            else if (view==View.Race && pauseHelp) pauseHelp=false;
            else if (ReviewingCorner && example!=null) CloseExamples();
            else if (ReviewingCorner) EndSession();
            else if (view==View.Race && backInPit && !racePaused) EndSession();
            else if (view==View.Race) PauseRace(false);
            else return false;
            return true;
        }
        if(!confirmExit && !ConfirmingRecovery && dialog==Dialog.None && weatherChoice>=0 &&
            button is JoyButton.LeftShoulder or JoyButton.RightShoulder)
        {
            if(!forecastOpen) StepWeather(button==JoyButton.LeftShoulder?-1:1);
            return true;
        }
        if(!confirmExit && !ConfirmingRecovery && !pitPanel && !pauseHelp && practice==null &&
            dialog==Dialog.None && view==View.Race && racePaused && sessionMap!=null &&
            button is JoyButton.LeftShoulder or JoyButton.RightShoulder)
        {
            RevealTrace();
            sessionMap.Step(button==JoyButton.LeftShoulder?-1:1,coach);
            return true;
        }
        if(!confirmExit && dialog==Dialog.Telemetry && !loadingHistory && detail!=null &&
            button is JoyButton.LeftShoulder or JoyButton.RightShoulder)
        {
            SetReview((ReviewTab)(((int)reviewTab+(button==JoyButton.LeftShoulder?3:1))%4));
            return true;
        }
        if (!confirmExit && dialog==Dialog.Setup && !mixing && voiceList==VoiceList.Closed)
        {
            if(button==JoyButton.X)
            {
                SetVoiceList(padArea==VoiceField(VoiceList.Engineer)?VoiceList.Engineer:VoiceList.Driver);
                return true;
            }
            if (button==JoyButton.Y) { autopilot=!autopilot; return true; }
            if (button is JoyButton.LeftShoulder or JoyButton.RightShoulder)
            {
                int step=button==JoyButton.LeftShoulder?-1:1;
                ShowCar(ClassOrder[(ClassTab+step+ClassOrder.Length)%ClassOrder.Length]);
                return true;
            }
        }
        if (button==JoyButton.A)
        {
            ActivateMenuFocus();
            return true;
        }
        var direction=button switch {
            JoyButton.DpadLeft=>Vector2.Left, JoyButton.DpadRight=>Vector2.Right,
            JoyButton.DpadUp=>Vector2.Up, JoyButton.DpadDown=>Vector2.Down, _=>Vector2.Zero
        };
        if (direction==Vector2.Zero) return false;
        MovePadFocus(direction);
        return true;
    }
}
