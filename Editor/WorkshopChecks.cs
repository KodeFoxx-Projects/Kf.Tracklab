using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace TrackLab;

public partial class Studio
{
    // --smoke --workshop-probe. Drive the controls built by the current draw,
    // including the normal save path, in the smoke run's disposable profile.
    async Task VerifyWorkshop(Func<Task> frame,Func<string,Task> capture)
    {
        if(OS.HasFeature("editor"))
            SponsorMarks.VerifyAtlas(OS.GetCmdlineUserArgs().Contains("--bake-sponsors"));
        static void Check(bool ok,string context)
        {
            if(!ok) throw new InvalidOperationException("Workshop · "+context);
        }
        void Press(Key key)
        {
            using var e=new InputEventKey {Keycode=key,Pressed=true};
            _Input(e);
        }
        void Pad(JoyButton button)
        {
            selectedPad=3;
            using var e=new InputEventJoypadButton {Device=selectedPad,ButtonIndex=button,Pressed=true};
            Check(HandlePad(e),"controller "+button);
        }
        Rect2 ControlFor(string hint)
        {
            var target=targets.Find(t=>t.Hint==hint && t.Click!=null);
            Check(target.Click!=null,"missing "+hint);
            Check(Hit(target.Area.GetCenter())?.Area==target.Area,"obscured "+hint);
            return target.Area;
        }
        void TabTo(Rect2 area)
        {
            for(int i=0;i<=targets.Count;i++)
            {
                if(keyboardFocus && padArea==area && area!=default) return;
                Press(Key.Tab);
            }
            throw new InvalidOperationException("Workshop · unreachable by Tab "+area);
        }
        async Task TabPage(int tab)
        {
            // The unlabelled tab targets immediately follow the colour mixer.
            TabTo(paintButton);
            for(int i=0;i<=tab;i++) Press(Key.Tab);
            Press(Key.Enter);
            await frame();
            Check(InWorkshop && workshopTab==tab && !mixing,"keyboard tab "+tab);
        }
        void Pointer(Vector2 position,MouseButton button,bool down)
        {
            using var e=new InputEventMouseButton {Position=position,ButtonIndex=button,Pressed=down};
            _Input(e);
            _GuiInput(e);
        }
        async Task Mouse(Rect2 area,MouseButton button=MouseButton.Left)
        {
            Pointer(area.GetCenter(),button,true);
            Pointer(area.GetCenter(),button,false);
            await frame();
        }
        Task Click(string hint)=>Mouse(ControlFor(hint));
        async Task Pan(float x,float y)
        {
            using var e=new InputEventPanGesture {Position=groupButton.GetCenter(),Delta=new(x,y)};
            _GuiInput(e);
            await frame();
        }

        Check(isolated,"requires a disposable profile");
        SetProcessInput(false);
        selectedPad=-1;
        PrepareRace();
        await frame();
        Check(dialog==Dialog.Setup && !workshopOpen,"garage launcher");
        int car=ClassId;
        TabTo(workshopButton);
        Press(Key.Enter);
        Press(Key.Enter); // No second activation before the workshop has drawn.
        await frame();
        Check(InWorkshop && !workshopHelmet && CurrentDesign<0 && Collection==0 &&
            CollectionCount*PageSize>=RaceDesigns.Count && PageSize==9,"open from keyboard without a stale selection");
        int groups=CollectionCount;

        TabTo(ControlFor("Apply "+RaceDesigns.All[0].Name));
        Press(Key.Right);
        Pad(JoyButton.A);
        await frame();
        Check(CurrentDesign==1,"arrow focus and A");
        Pad(JoyButton.RightShoulder); await frame();
        Check(Collection==1 && ClassId==car,"right shoulder pages within the same class");
        Pad(JoyButton.LeftShoulder); await frame();
        Pad(JoyButton.A); await frame();
        Check(Collection==0 && CurrentDesign==1,"left shoulder retains the selected tile");
        await Mouse(groupButton);
        Check(groupOpen,"open group picker");
        await capture("Workshop-Groups");
        Pad(JoyButton.B); await frame();
        Check(!groupOpen && InWorkshop && padArea==groupButton,"B restores group focus");

        for(int id=0;id<RaceDesigns.All.Length;id++)
        {
            if(id>0 && id%PageSize==0) { Press(Key.Pagedown); await frame(); }
            var entry=RaceDesigns.All[id];
            Check(Collection==id/PageSize && GroupName(Collection)==entry.Group,"collection "+entry.Group);
            await Click("Apply "+entry.Name);
            Check(CurrentDesign==id && garage.Scheme(car)==entry.Scheme &&
                WorkshopInk(0)==entry.Main && WorkshopInk(1)==entry.Second && WorkshopInk(2)==entry.Accent,
                "bodywork "+entry.Name);
        }
        await Mouse(groupButton,MouseButton.WheelDown);
        Check(Collection==0,"wheel wraps to first group");
        await Pan(-1,0);
        Check(Collection==0,"ignore tiny pan");
        await Pan(-2,0);
        Check(Collection==groups-1,"horizontal pan accumulates");
        await Pan(0,3);
        Check(Collection==0,"vertical pan wraps");
        const int body=4;
        await Click("Apply "+RaceDesigns.All[body].Name);
        float yaw=showroomYaw;
        Press(Key.E);
        Check(showroomYaw!=yaw,"rotate preview");
        await Click("Reset camera");
        Check(showroomYaw==yaw,"reset preview");
        await capture("Workshop-Body");

        await TabPage(1);
        Check(PartnerOrder.Value.Length==Garage.SponsorCount && SponsorMarks.Names.Length==Garage.SponsorCount,
            "matching atlas, gallery and save file");
        using(var sheet=SponsorMarks.Texture(this).GetImage())
        {
            for(int i=0;i<Garage.SponsorCount;i++)
            {
                Check(Array.IndexOf(PartnerOrder.Value,i)>=0,"partner visible "+i);
                int x=i%8*192,y=i/8*64,ink=0;
                foreach(int u in new[]{3,188})
                    foreach(int v in new[]{2,61})
                        Check(sheet.GetPixel(x+u,y+v).A<.01f,"transparent surround "+SponsorMarks.Names[i]);
                for(int u=0;u<192;u+=3)
                    for(int v=0;v<64;v+=3)
                        if(sheet.GetPixel(x+u,y+v).A>.36f) ink++;
                Check(ink>12 && ink<1200,"visible unboxed artwork "+SponsorMarks.Names[i]);
            }
            int first=Garage.SponsorCount;
            Check(sheet.GetPixel(first%8*192+4,first/8*64+3).A>.99f,"solid race number plate");
        }
        await Mouse(groupButton);
        var end=GroupArea(CollectionCount-1);
        TabTo(end);
        Press(Key.Enter); await frame();
        Check(!groupOpen && Collection==CollectionCount-1,"last group via keyboard");
        int last=PartnerOrder.Value[^1];
        await Click("Apply "+SponsorMarks.Names[last]);
        Check(CurrentBrand==last,"last sponsor");
        await Click("Clear sponsor");
        Check(CurrentBrand==-1 && CurrentDesign==body,"clear logo without changing paint");
        int[] sponsors=[54,3,4];
        for(int slot=0;slot<sponsors.Length;slot++)
        {
            await Click("Choose placement "+(slot+1));
            await Click("Apply "+SponsorMarks.Names[sponsors[slot]]);
            Check(garage.Sponsor(car,slot)==sponsors[slot],"body sponsor "+slot);
        }
        await Click("Choose placement 1");
        Check(CurrentDesign==body,"sponsors keep custom paint until requested");
        await Click("Use main sponsor colours");
        Check(CurrentDesign==RaceDesigns.ForSponsor(54) && garage.HelmetDesign(car)<0 &&
            garage.Sponsor(car,1)==3 && garage.Sponsor(car,2)==4,"Spotify with two partners");
        await capture("Workshop-Sponsors");
        await Click("Apply Mercedes");
        await Click("Use main sponsor colours");
        Check(CurrentDesign==RaceDesigns.ForSponsor(55),"black Mercedes colours");
        await capture("Workshop-Black");
        await TabPage(0);
        await Click("Apply Silver Arrows");
        Check(garage.Sponsor(car,0)==55,"silver design preserves Mercedes");
        await capture("Workshop-Silver");
        await Mouse(groupButton);
        await Mouse(GroupArea(0));
        await Click("Apply "+RaceDesigns.All[body].Name);
        await TabPage(1);
        await Click("Apply Spotify");
        await TabPage(2);
        Press(Key.Key4); Press(Key.Kp2); await frame();
        Check(garage.Number(car)==42,"keyboard number with numeric keypad");
        foreach(int digit in new[]{0,9})
        {
            await Click("Tens "+digit);
            await Click("Units "+digit);
            Check(garage.Number(car)==digit*11,"number "+digit*11);
        }
        await capture("Workshop-Number");

        Pad(JoyButton.X); await frame();
        Check(workshopHelmet && workshopTab==0 && CurrentDesign<0,"switch from number to helmet");
        TabTo(groupButton);
        Press(Key.Enter); await frame();
        Press(Key.Down); Press(Key.Enter); await frame();
        Check(!groupOpen && Collection==1,"choose helmet group by keyboard");
        const int helmet=13;
        await Click("Apply "+RaceDesigns.All[helmet].Name);
        await Click("Edit Detail");
        await Click("#"+Swatches[4].ToUpperInvariant());
        Check(CurrentDesign==helmet && garage.HelmetColour(car,2)==Swatches[4] &&
            garage.Colour(car,2)==RaceDesigns.All[body].Accent,"independent helmet colours");
        await TabPage(1);
        await Click("Choose placement 1");
        await Click("Apply "+SponsorMarks.Names[5]);
        Check(garage.Sponsor(car,0,true)==5 && garage.Sponsor(car,0)==sponsors[0],"independent helmet sponsor");
        await Click("Use main sponsor colours");
        Check(CurrentDesign==RaceDesigns.ForSponsor(5) && garage.Design(car)==body,"helmet-only sponsor paint");
        await TabPage(0);
        await Mouse(groupButton);
        await Mouse(GroupArea(helmet/PageSize));
        await Click("Apply "+RaceDesigns.All[helmet].Name);
        await capture("Workshop-Helmet");
        Pad(JoyButton.B); await frame();
        Check(!workshopOpen && !workshopHelmet && dialog==Dialog.Setup,"B returns to garage");
        await Mouse(workshopButton);
        Check(InWorkshop && !workshopHelmet && CurrentDesign==body && Collection==body/PageSize,
            "reopen on saved body design");
        Press(Key.Escape); await frame();
        Check(!workshopOpen && dialog==Dialog.Setup,"Escape returns to garage");
        var saved=new Garage(System.IO.Path.GetDirectoryName(configPath)!);
        Check(saved.Design(car)==body && saved.HelmetDesign(car)==helmet && saved.Number(car)==99 &&
            saved.HelmetColour(car,2)==Swatches[4] && saved.Sponsor(car,0,true)==5,"saved garage");
        for(int slot=0;slot<sponsors.Length;slot++)
            Check(saved.Sponsor(car,slot)==sponsors[slot],"saved body sponsor "+slot);
    }
}
