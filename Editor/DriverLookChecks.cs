using Godot;
using System;
using System.Threading.Tasks;

namespace TrackLab;

public partial class Studio
{
    async Task VerifyDriverLook(Func<Task> frame,Func<string,Task> capture)
    {
        static void Check(bool ok,string context)
        {
            if(!ok) throw new InvalidOperationException("Driver look · "+context);
        }
        Check(isolated,"requires a disposable profile");
        void CheckLighting()
        {
            if(DisplayServer.GetName()=="headless") return;
            using var image=showroom.GetTexture().GetImage();
            int visible=0,lit=0;
            for(int y=0;y<image.GetHeight();y+=6)
            for(int x=0;x<image.GetWidth();x+=6)
            {
                var colour=image.GetPixel(x,y);
                if(colour.A<.5f) continue;
                visible++;
                if(colour.Luminance>.09f) lit++;
            }
            Check(visible>450 && lit>visible*.15f,"visible, lit portrait");
        }
        SetProcessInput(false);
        void KeyDown(Key key)
        {
            using var e=new InputEventKey{Keycode=key,Pressed=true};
            _Input(e);
        }
        void Pad(JoyButton button)
        {
            selectedPad=3;
            using var e=new InputEventJoypadButton{Device=3,ButtonIndex=button,Pressed=true};
            Check(HandlePad(e),"controller "+button);
        }
        Rect2 Control(string hint)
        {
            var t=targets.Find(t=>t.Hint==hint && t.Click!=null);
            Check(t.Click!=null && Hit(t.Area.GetCenter())?.Area==t.Area,"unreachable "+hint);
            return t.Area;
        }
        void TabTo(Rect2 area)
        {
            for(int i=0;i<=targets.Count;i++)
            {
                if(keyboardFocus && padArea==area && area!=default) return;
                KeyDown(Key.Tab);
            }
            throw new InvalidOperationException("Driver look · unreachable by Tab");
        }
        async Task Click(Rect2 area)
        {
            foreach(bool pressed in new[]{true,false})
            {
                using var e=new InputEventMouseButton{Position=area.GetCenter(),ButtonIndex=MouseButton.Left,Pressed=pressed};
                _Input(e);
                _GuiInput(e);
            }
            await frame();
        }
        Rect2 Option(int row,int column,int total)
        {
            var point=GaragePanel.Position+new Vector2(523+474*(column+.5f)/total,174+115*row);
            return Hit(point)?.Area??throw new InvalidOperationException("Driver option missing");
        }
        femaleDriver=true;
        garage.SelectHelmetDesign(ClassId,5);
        garage.PaintHelmet(ClassId,1,"f1c277");
        Check(garage.Save(),"legacy garage");
        PrepareRace();
        await frame();
        Check(garage.Driver==null && DriverIdentity.Female && previewCar!.CurrentDriver==DriverIdentity,"legacy female driver");
        await Click(workshopButton);
        Pad(JoyButton.X); await frame();
        Check(workshopHelmet,"open from helmet editor");
        TabTo(driverButton); KeyDown(Key.Enter); await frame();
        Check(driverDraft==DriverIdentity && portrait!=null && !previewCar!.Visible,"draft and portrait");
        await Click(Option(0,0,2));
        Check(driverDraft is {Female:false} && DriverIdentity.Female,"no early write");
        KeyDown(Key.Escape); await frame();
        Check(driverDraft==null && portrait==null && previewCar!.Visible && workshopHelmet && padArea==driverButton,
            "cancel restores the helmet editor and focus");
        await Click(driverButton);
        TabTo(Option(1,2,3)); Pad(JoyButton.A); await frame();
        await Click(Option(2,0,3));
        await Click(Option(3,2,3));
        Check(driverDraft is {Female:true,Build:2,Chest:0,Height:2},"independent body controls");
        await capture("Driver-Build");
        CheckLighting();
        var oldYaw=showroomYaw;
        KeyDown(Key.E); await frame();
        Check(showroomYaw!=oldYaw,"keyboard turntable");
        Pad(JoyButton.RightShoulder); await frame();
        Check(driverPage==1 && faceView,"face preview");
        await Click(Control("Skin #482A20"));
        await Click(Control("Eyes #6292B5"));
        await Click(Option(2,2,4));
        await Click(Control("Hair colour #984C2E"));
        Check(driverDraft is {Skin:"482a20",Eyes:"6292b5",Hair:2,HairColour:"984c2e"},"face controls");
        await capture("Driver-Face");
        CheckLighting();
        Pad(JoyButton.X); await frame();
        Check(!faceView && workshopHelmet,"portrait toggle keeps workshop surface");
        KeyDown(Key.Pagedown); await frame();
        Check(driverPage==2,"suit page");
        await Click(Option(0,2,3));
        await Click(Control("Main fabric #187BFF"));
        await Click(Control("Secondary #131627"));
        await Click(Control("Accent #FFDC13"));
        Check(driverDraft is {Suit:2,Primary:"187bff",Secondary:"131627",Accent:"ffdc13"},"suit controls");
        var look=driverDraft!;
        await capture("Driver-Suit");
        CheckLighting();
        TabTo(Control("Save driver appearance")); KeyDown(Key.Enter); await frame();
        Check(driverDraft==null && previewCar!.CurrentDriver==look && workshopHelmet,"saved driver preview");
        var saved=new Garage(System.IO.Path.GetDirectoryName(configPath)!);
        Check(saved.Driver==look && saved.HelmetDesign(ClassId)==5 && saved.HelmetColour(ClassId,1)=="f1c277",
            "reopened identity and legacy helmet");
        garage=saved;
        await Click(driverButton);
        Check(driverDraft==look,"reopened profile");
        await Click(Option(1,0,3));
        await Click(Option(0,0,2));
        KeyDown(Key.Pagedown); await frame();
        await Click(Control("Skin #F4D0B4"));
        await Click(Control("Eyes #38231E"));
        await Click(Option(2,1,4));
        await Click(Control("Hair colour #D9B979"));
        await capture("Driver-LightFace");
        CheckLighting();
        KeyDown(Key.Pagedown); await frame();
        await Click(Control("Main fabric #F6F7FB"));
        await capture("Driver-LightSuit");
        CheckLighting();
        Pad(JoyButton.B); await frame();
        Check(driverDraft==null && garage.Driver==look && workshopHelmet,"B cancels changes");
        Pad(JoyButton.B); await frame();
        PickSpeaker(0,true);
        Check(!femaleDriver && DriverIdentity==look && previewCar!.CurrentDriver==look,"voice independent of appearance");
        StartSession();
        Check(view==View.Race && model.CurrentDriver==look,"in-car identity");
        EndSession();
        VerifySeatedDrivers();
        GD.Print("Driver look passed · legacy helmet, build, face, suit, save, reopen, cancel, radio and cockpit");
    }
}
