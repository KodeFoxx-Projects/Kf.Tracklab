using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace TrackLab;

public partial class Studio
{
    async Task VerifyPracticeLesson(Action<bool,string> check,Func<string,Task> capture)
    {
        if(!isolated) throw new InvalidOperationException("Private practice profile required");
        void KeyPress(Key key,bool shift=false)
        {
            using var e=new InputEventKey{Keycode=key,Pressed=true,ShiftPressed=shift};
            _Input(e);
        }
        void Pad(JoyButton button)
        {
            using var e=new InputEventJoypadButton{Device=selectedPad,ButtonIndex=button,Pressed=true};
            check(HandlePad(e),"lesson gamepad dispatch");
        }
        void Finish()
        {
            for(int i=0;i<1200 && !practice!.Finished;i++) TickSession(.1);
            check(ReviewingCorner && practice!.Valid && !practice.Lesson!.Rejected,"complete guided pass");
        }
        var savedPad=selectedPad;
        Switch(examples.Single(t=>t.Name=="Circuit Zolder").Copy());
        selected=5;
        carClass=CarClass.Formula;
        int history=(await telemetry!.Runs()).Length;
        await capture("Lesson-Design");
        KeyPress(Key.U);
        check(practice?.Lesson!=null && coach==null && runId=="" && race.IsPractice,"isolated guided start");
        TickSession(.1);
        await capture("Lesson-Approach");
        Finish();
        var pair=practice!.Lesson!;
        check(pair.Reference!=null && pair.Other==null && !practice.HasReference,"private baseline only");
        lessonChoice=LineChoice.Compromise;
        KeyPress(Key.Tab);
        await capture("Lesson-Reference");
        check(keyboardFocus && FocusedTarget().Hint=="Watch matched drive","keyboard default");
        KeyPress(Key.Enter);
        check(!practice.Finished && practice.Choice==LineChoice.Compromise && !practice.Manual,"start B");
        await capture("Lesson-Second");
        Finish();
        check(pair.Comparison && pair.Reference!.Path[0].Speed==pair.Other!.Path[0].Speed &&
            Math.Abs(pair.Other.Path[^1].Time-pair.Other.Gate)<.001f,"aligned comparison");
        int at=lessonCursor;
        KeyPress(Key.Right,true);
        check(lessonCursor==at+1,"keyboard scrub");
        selectedPad=933;
        Pad(JoyButton.LeftShoulder);
        check(lessonCursor==at,"shoulder scrub");
        await capture("Lesson-Compare");
        void Click(Vector2 point)
        {
            using var press=new InputEventMouseButton{Position=point,ButtonIndex=MouseButton.Left,Pressed=true};
            _GuiInput(press);
        }
        var source=practice;
        var car=race;
        var entry=targets.First(t=>t.Hint=="Predict the quicker approach").Area.GetCenter();
        Click(entry);
        await capture("Lesson-Predict");
        check(example?.Kind==PracticeExample.Bend.Hairpin && prediction==-1,"example chooser");
        var origin=(Size-new Vector2(920,556))/2+new Vector2(20,0);
        Click(origin+new Vector2(245,144));
        check(prediction==0 && ExplainExample(example!.Formula).StartsWith("Exit drive"),"earlier drive evidence");
        await capture("Lesson-Hairpin");
        KeyPress(Key.Right);
        KeyPress(Key.Enter);
        check(example!.Kind==PracticeExample.Bend.Crest && prediction==-1,"keyboard example choice");
        await capture("Lesson-Crest-Approach");
        Click(origin+new Vector2(450,144));
        check(prediction==1 && ExplainExample(example!.Formula).StartsWith("Less than") &&
            ExplainExample(example.Clio).StartsWith("A kept"),"crest near tie and class difference");
        await capture("Lesson-Crest");
        Click(origin+new Vector2(798,65));
        Click(origin+new Vector2(495,65));
        await capture("Lesson-Linked-Approach");
        Click(origin+new Vector2(730,144));
        check(exampleCar==1 && prediction==2 && ExplainExample(example!.Clio).StartsWith("Positioning"),
            "linked exit evidence");
        var linked=example!.Clio;
        var excluded=new CornerPractice.Pair{Reference=linked.Reference,Other=linked.Other! with {Manual=true}};
        check(ExplainExample(excluded).StartsWith("The passes do not match"),"shared sample excluded");
        excluded.Other=linked.Other! with {Finish=linked.Reference!.Finish+.1f};
        check(ExplainExample(excluded).StartsWith("The gate and finish"),"conflicting evidence");
        await capture("Lesson-Linked");
        KeyPress(Key.Escape);
        await capture("Lesson-Return");
        check(example==null && lessonCursor==at && race==car && practice==source &&
            practice.Lesson==pair && pair.Comparison && carClass==CarClass.Formula,"restored comparison");
        Click(entry);
        await capture("Lesson-Examples-Pad");
        Pad(JoyButton.DpadRight);
        Pad(JoyButton.A);
        check(example?.Kind==PracticeExample.Bend.Crest,"pad example choice");
        await capture("Lesson-Crest-Pad");
        Pad(JoyButton.DpadDown);
        Pad(JoyButton.A);
        check(prediction>=0,"pad prediction");
        Pad(JoyButton.B);
        await capture("Lesson-Return-Pad");
        check(example==null && FocusedTarget().Hint=="Predict the quicker approach","pad back focus");
        var pos=targets.First(t=>t.Hint=="Drive a matched attempt").Area.GetCenter();
        using var click=new InputEventMouseButton{Position=pos,ButtonIndex=MouseButton.Left,Pressed=true};
        _GuiInput(click);
        check(practice.Manual && !practice.Finished && pair.Other==null,"mouse takes manual attempt");
        while(!practice.Running && !practice.Finished) TickSession(.05);
        check(practice.Running && !race.AutoDrive,"manual after approach");
        await capture("Lesson-Manual");
        race.AutoDrive=true;
        TickSession(.05);
        check(!practice.Valid && pair.Other==null && !practice.HasReference,"mixed attempt rejected");
        await capture("Lesson-Invalid");
        KeyPress(Key.R);
        check(!practice.Finished && practice.Manual && practice.Valid,"manual retry");
        KeyPress(Key.Escape);
        check(practice==null && view==View.Plan,"cancel lesson");
        Pad(JoyButton.RightShoulder);
        check(selected!=5 && CornerPractice.CanStart(layout,selected),"select next rounded corner");
        KeyPress(Key.Left);
        check(selected==5,"previous corner by keyboard");
        Pad(JoyButton.A);
        check(practice?.Lesson!=null,"pad launch");
        Finish();
        await capture("Lesson-Pad");
        Pad(JoyButton.B);
        selectedPad=savedPad;
        check(practice==null && (await telemetry.Runs()).Length==history &&
            !System.IO.File.Exists(timingFile),"private lesson and cancellation leave records untouched");
        GD.Print("Private examples passed · Formula and Clio Cup, hairpin, crest, linked turns, prediction, conflicting evidence and focus");
        GD.Print("Guided corner lesson passed · matched comparison, manual drive, input switching, retry and cancellation");
    }
}
