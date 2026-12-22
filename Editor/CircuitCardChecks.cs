using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace TrackLab;

public partial class Studio
{
    async Task VerifyCards(Func<Task> frame,Func<string,Task> capture)
    {
        if(!isolated) throw new InvalidOperationException("Requires an isolated profile");
        SetProcessInput(false);
        bool headless=DisplayServer.GetName()=="headless";
        void Check(bool ok,string detail)
        {
            if(!ok) throw new InvalidOperationException("Circuit cards · "+detail);
        }
        async Task Draw(string title)
        {
            QueueRedraw(); await frame();
            ulong deadline=Time.GetTicksMsec()+15000;
            while(!PostcardsReady && Time.GetTicksMsec()<deadline) await frame();
            Check(PostcardsReady && failedCards.Count==0,title+" draw");
            await capture(title);
        }
        var copy=ProjectStore.NewLayout(airfield[1]);
        copy.Name="Apron sprint";
        var first=PostcardCache.Key(copy);
        copy.Name="Apron sprint revised";
        Check(first==PostcardCache.Key(copy),"metadata reuse");
        copy.Width+=2;
        Check(first!=PostcardCache.Key(copy),"width change");
        var node=copy.Points[1];
        copy.Points[1]=node with { Elevation=node.Elevation+3 };
        store.Save(copy);
        Open(Dialog.Library);
        await Draw("Circuit-Library");
        var cards=targets.Where(t=>t.Hint.StartsWith("Open circuit  ·  ",StringComparison.Ordinal) ||
            t.Hint.StartsWith("Explore ",StringComparison.Ordinal)).ToArray();
        Check(cards.Length==10 && cards.All(t=>GetViewportRect().Encloses(t.Area) &&
            t.Area.Size==cards[0].Area.Size) && cards.Select(t=>t.Area.Position.X).Distinct().Count()==5 &&
            cards.Select(t=>t.Area.Position.Y).Distinct().Count()==2,"ten venue cards in two rows");
        Check(targets.Count(t=>t.Hint.StartsWith("Copy track  ·  ",StringComparison.Ordinal))==examples.Length,
            "copy available for each single circuit");
        void KeyPress(Key key)
        {
            using var input=new InputEventKey{Keycode=key,Pressed=true};
            _Input(input);
        }
        var antwerp=cards.Single(t=>t.Hint.StartsWith("Explore Antwerp",StringComparison.Ordinal));
        for(int i=0;i<targets.Count && (!keyboardFocus || padArea!=antwerp.Area);i++) KeyPress(Key.Tab);
        Check(keyboardFocus && padArea==antwerp.Area,"keyboard reaches Antwerp");
        KeyPress(Key.Enter);
        Check(dialog==Dialog.Layouts,"keyboard opens Antwerp");
        await Draw("Circuit-Antwerp");
        Check(venueRoutes.Length==3 && venueRoutes.Select(v=>PostcardCache.Key(v.Design)).Distinct().Count()==3,
            "unique Antwerp layouts");
        KeyPress(Key.Escape);
        await frame();
        Check(dialog==Dialog.Library && keyboardFocus && padArea==antwerp.Area,"Back restores Antwerp focus");
        selectedPad=3;
        usingPad=true;
        PadMenuButton(JoyButton.DpadLeft);
        Check(FocusedTarget().Hint.StartsWith("Explore Heathrow",StringComparison.Ordinal),"D-pad reaches Heathrow");
        var heathrow=padArea;
        PadMenuButton(JoyButton.A);
        await Draw("Circuit-Heathrow");
        Check(dialog==Dialog.Layouts && venueRoutes.Length==4,"custom layout present");
        PadMenuButton(JoyButton.B);
        await frame();
        Check(dialog==Dialog.Library && padArea==heathrow,"Back restores Heathrow focus");
        PadMenuButton(JoyButton.A);
        await frame();
        int rendered=PostcardRenders;
        Check(headless || rendered>=14,"background renders");
        ShowRoutePage(1);
        await Draw("Circuit-Saved");
        ShowRoutePage(0);
        await Draw("Circuit-Return");
        Check(PostcardRenders==rendered,"unchanged page rendered twice");
        if(!headless)
        {
            // Evict the texture to force the same PNG path as a fresh launch.
            ulong key=PostcardCache.Key(airfield[0]);
            Check(cardImages.Remove(key,out var item),"missing cached layout");
            item.texture.Dispose();
            await Draw("Circuit-Disk");
            Check(PostcardRenders==rendered && cardImages.ContainsKey(key),"disk cache miss");
            var changed=airfield[0].Copy();
            changed.Width+=1;
            ShowVenue(changed,true);
            await Draw("Circuit-Edit");
            Check(PostcardRenders==rendered+1,"only the edited layout should render");
        }
        GD.Print($"Circuit cards passed · renders={PostcardRenders}");
    }
}
