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
        EnsureStockCards();
        var originals=StockCircuits.ToArray();
        foreach(var course in originals)
        {
            ulong key=PostcardCache.Key(course);
            if(!bakeCards) Check(ResourceLoader.Exists(StockCardPath(key)) &&
                (headless || stockCards.ContainsKey(key)),"missing or stale built-in preview "+course.Name);
        }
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
        // Include cold and warm opens with no saved projects, then repeat
        // with a synthetic project. Never enumerate a real player's library.
        for(int pass=0;pass<2;pass++)
        {
            Open(Dialog.Library);
            await Draw("Circuit-Empty-"+pass);
            await frame();
            Check(libraryOpened==0,"empty library timings");
            Open(Dialog.None);
            await frame();
        }
        store.Save(copy);
        Open(Dialog.Library);
        if(!headless && StageFirstPostcard)
        {
            ulong deadline=Time.GetTicksMsec()+15000;
            foreach(byte phase in new byte[]{2,7})
            {
                while(cardBuild?.Current!=phase && PostcardRenders==0 && Time.GetTicksMsec()<deadline)
                    await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                Check(cardBuild?.Current==phase && !drawingCard && cardWriter==null &&
                    !cardImages.ContainsKey(PostcardCache.Key(copy)),$"preview phase {phase} remains private");
            }
        }
        await Draw("Circuit-Library");
        await frame();
        Check(libraryOpened==0,"populated library timings");
        Open(Dialog.None);
        await frame();
        Open(Dialog.Library);
        await Draw("Circuit-Warm");
        await frame();
        Check(libraryOpened==0,"warm library timings");
        var cards=targets.Where(t=>t.Hint.StartsWith("Open circuit  ·  ",StringComparison.Ordinal) ||
            t.Hint.StartsWith("Explore ",StringComparison.Ordinal)).ToArray();
        Check(cards.Length==21 && cards.All(t=>GetViewportRect().Encloses(t.Area) &&
            t.Area.Size==cards[0].Area.Size) &&
            cards.GroupBy(t=>t.Area.Position.Y).Select(row=>row.Count()).SequenceEqual(new[]{7,7,7}) &&
            cards.All(t=>!cards.Any(other=>t.Area!=other.Area && t.Area.Intersects(other.Area))) &&
            cards.Any(c=>c.Hint=="Open circuit  ·  Suzuka"),"twenty-one equal-size venue cards in three rows");
        Check(targets.Count(t=>t.Hint.StartsWith("Copy track  ·  ",StringComparison.Ordinal))==examples.Length+2,
            "copy available for each single circuit");
        void KeyPress(Key key)
        {
            using var input=new InputEventKey{Keycode=key,Pressed=true};
            _Input(input);
        }
        var norfolk=cards.Single(t=>t.Hint.StartsWith("Explore Snetterton",StringComparison.Ordinal));
        for(int i=0;i<targets.Count && (!keyboardFocus || padArea!=norfolk.Area);i++) KeyPress(Key.Tab);
        Check(keyboardFocus && padArea==norfolk.Area,"keyboard reaches Snetterton");
        KeyPress(Key.Enter);
        await Draw("Circuit-Snetterton");
        Check(venueRoutes.Length==3 && venueRoutes.Select(v=>v.Design.Name).SequenceEqual(
            new[]{"Snetterton 300","Snetterton 200","Snetterton 100"}),"Snetterton route order");
        KeyPress(Key.Escape);
        await frame();
        Check(dialog==Dialog.Library && keyboardFocus && padArea==norfolk.Area,"Back restores Snetterton");
        foreach(var routes in new[]{monza,fiorano,lommel,indianapolis,daytona,brandsHatch,donington})
        {
            string venue=routes[0].VenueName!;
            var tile=cards.Single(t=>t.Hint.StartsWith("Explore "+venue,StringComparison.Ordinal));
            for(int i=0;i<targets.Count && (!keyboardFocus || padArea!=tile.Area);i++) KeyPress(Key.Tab);
            Check(keyboardFocus && padArea==tile.Area,"keyboard reaches "+venue);
            KeyPress(Key.Enter);
            await Draw("Circuit-"+routes[0].VenueId);
            Check(venueRoutes.Where(v=>!Lommel.IsTestGround(v.Design)).Select(v=>v.Design).SequenceEqual(routes),venue+" route order");
            if(routes==lommel)
                Check(venueRoutes.Length==3 && Lommel.IsTestGround(venueRoutes[2].Design),"test ground follows both timed layouts");
            if(routes.Length>RoutesPerPage)
            {
                KeyPress(Key.Pagedown);
                await Draw("Circuit-"+routes[0].VenueId+"-2");
                Check(venuePage==1 && venueMaps.ContainsKey(routes[^1]),"last layout accessible");
            }
            KeyPress(Key.Escape);
            await frame();
            Check(dialog==Dialog.Library && keyboardFocus && padArea==tile.Area,"Back restores "+venue);
        }
        var ridge=cards.Single(t=>t.Hint=="Explore Kestrel Ridge GP and Club");
        for(int i=0;i<targets.Count && padArea!=ridge.Area;i++) KeyPress(Key.Tab);
        Check(padArea==ridge.Area,"keyboard reaches Kestrel Ridge");
        KeyPress(Key.Enter);
        await Draw("Circuit-Kestrel");
        Check(venueRoutes.Select(v=>v.Design).SequenceEqual(kestrel),"Kestrel Ridge route order");
        KeyPress(Key.Escape);
        await frame();
        Check(dialog==Dialog.Library && keyboardFocus && padArea==ridge.Area,"Back restores Kestrel Ridge");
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
        Check(cards[0].Area==antwerp.Area,"A–Z starts at Antwerp");
        PadMenuButton(JoyButton.DpadRight);
        Check(padArea==cards[1].Area && FocusedTarget().Hint.StartsWith("Explore Brands Hatch",StringComparison.Ordinal),"D-pad reaches Brands Hatch");
        int next=2;
        foreach(var card in cards.Skip(next).Concat(cards.Take(next)))
        {
            PadMenuButton(JoyButton.RightShoulder);
            Check(padArea==card.Area && page==0,"RB cycles built-in circuits in grid order");
        }
        PadMenuButton(JoyButton.LeftShoulder);
        Check(padArea==antwerp.Area,"LB returns to Antwerp");
        for(int i=0;i<cards.Length && padArea!=norfolk.Area;i++) PadMenuButton(JoyButton.LeftShoulder);
        Check(padArea==norfolk.Area,"LB wraps to Snetterton");
        PadMenuButton(JoyButton.A);
        await frame();
        Check(dialog==Dialog.Layouts && venueRoutes.Select(v=>PostcardCache.Key(v.Design)).Distinct().Count()==3,
            "unique Snetterton layouts");
        foreach(int i in new[]{1,2,0})
        {
            PadMenuButton(JoyButton.RightShoulder);
            Check(FocusedTarget().Hint=="Open layout  ·  "+venueRoutes[i].Design.Name,"RB cycles layout actions");
        }
        PadMenuButton(JoyButton.LeftShoulder);
        Check(FocusedTarget().Hint=="Open layout  ·  Snetterton 100","LB wraps layouts");
        PadMenuButton(JoyButton.B);
        await frame();
        Check(dialog==Dialog.Library && padArea==norfolk.Area,"Back restores Snetterton pad focus");
        for(int i=0;i<cards.Length && padArea!=antwerp.Area;i++) PadMenuButton(JoyButton.RightShoulder);
        PadMenuButton(JoyButton.DpadDown);
        Check(padArea==cards[7].Area,"D-pad moves to the next row");
        PadMenuButton(JoyButton.DpadRight);
        PadMenuButton(JoyButton.DpadRight);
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
        Check(headless || rendered==(bakeCards?originals.Length+1:1),"only custom layouts need rendering");
        PadMenuButton(JoyButton.RightShoulder);
        await Draw("Circuit-Saved");
        Check(venuePage==1 && FocusedTarget().Hint=="Open layout  ·  "+copy.Name,"RB reaches saved layouts");
        PadMenuButton(JoyButton.LeftShoulder);
        await Draw("Circuit-Return");
        Check(venuePage==0,"LB restores the stock layout page");
        Check(PostcardRenders==rendered,"unchanged page rendered twice");
        if(!headless)
        {
            // Evict the texture to force the same PNG path as a fresh launch.
            if(bakeCards)
            {
                foreach(var course in originals)
                {
                    ulong id=PostcardCache.Key(course);
                    Check(!course.PrivatePreview && cardImages.ContainsKey(id),"stock preview missing");
                    using var png=cardImages[id].texture.GetImage();
                    Check(png.SavePng(ProbePath($"Builds/CircuitCards/circuit-{id:x16}.png"))==Error.Ok,"bake preview");
                    GD.Print($"Stock card circuit-{id:x16}.png · {course.Name}");
                }
            }
            ulong key=PostcardCache.Key(copy);
            ShowRoutePage(1);
            Check(cardImages.Remove(key,out var item),"missing cached layout");
            item.texture.Dispose();
            await Draw("Circuit-Disk");
            Check(PostcardRenders==rendered && cardImages.ContainsKey(key),"disk cache miss");
            ShowRoutePage(0);
            var changed=airfield[0].Copy();
            changed.Width+=1;
            ShowVenue(changed,true);
            await Draw("Circuit-Edit");
            Check(PostcardRenders==rendered+1,"only the edited layout should render");
            if(!bakeCards)
            {
                // Simulate the resource being absent without modifying the
                // installation. Unaffected layouts must keep their textures.
                ulong original=PostcardCache.Key(airfield[0]);
                Check(stockCards.Remove(original),"remove one bundled card");
                ShowVenue(airfield[0]);
                await Draw("Circuit-Fallback");
                Check(PostcardRenders==rendered+2 && cardImages.ContainsKey(original) &&
                    stockCards.Count==originals.Length-1,"missing resource fallback");
                GD.Print("Card fallback passed · 1 custom, 1 edit, 1 missing resource");
            }
        }
        Open(Dialog.None);
        Welcome();
        await frame();
        padArea=aboutButton;
        PadMenuButton(JoyButton.A);
        await frame();
        Check(dialog==Dialog.About && FocusedTarget().Hint=="Done","About selects Done");
        PadMenuButton(JoyButton.A);
        await frame();
        Check(dialog==Dialog.None && home && padArea==aboutButton,"Done returns to About");
        KeyPress(Key.A);
        await frame();
        KeyPress(Key.Tab);
        Check(keyboardFocus && FocusedTarget().Hint=="Done","Tab reaches Done");
        KeyPress(Key.Enter);
        await frame();
        Check(dialog==Dialog.None && home && padArea==aboutButton,"Enter returns to About");
        GD.Print($"Circuit cards passed · built-in={originals.Length} loaded={stockCards.Count} renders={PostcardRenders}");
    }
}
