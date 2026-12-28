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
            var point=GaragePanel.Position+new Vector2(523+474*(column+.5f)/total,174+(driverPage==1?92:115)*row);
            return Hit(point)?.Area??throw new InvalidOperationException("Driver option missing");
        }
        femaleDriver=true;
        garage.SelectVoices(DriverSpeaker,EngineerSpeaker);
        int originalVoice=DriverSpeaker;
        CrewLook OriginalMember(int i)=>i==CrewLook.Engineer?Garage.DefaultEngineer(EngineerSpeaker):CrewLook.Default(i);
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
        await Click(Option(2,4,5));
        await Click(Option(4,1,3));
        await Click(Control("Hair colour #984C2E"));
        Check(driverDraft is {Skin:"482a20",Eyes:"6292b5",Hair:4,Face:1,HairColour:"984c2e"},"face controls");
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
        saved.SelectVoices(DriverSpeaker,EngineerSpeaker);
        Check(saved.Driver==look && saved.HelmetDesign(ClassId)==5 && saved.HelmetColour(ClassId,1)=="f1c277",
            "reopened identity and legacy helmet");
        garage=saved;
        await Click(driverButton);
        Check(driverDraft==look,"reopened profile");
        foreach(int shape in new[]{1,2,0})
        {
            await Click(Option(2,shape,3));
            Check(driverDraft==look with{Chest=shape},"independent chest shape");
            if(shape==1) Check(MathF.Abs(showroomYaw)>.45f,"turn to show jacket shape");
            await capture("Driver-Chest"+shape);
        }
        await Click(Option(1,0,3));
        await Click(Option(0,0,2));
        KeyDown(Key.Pagedown); await frame();
        await Click(Control("Skin #F4D0B4"));
        await Click(Control("Eyes #38231E"));
        await Click(Option(2,1,5));
        await Click(Option(4,2,3));
        await Click(Control("Hair colour #D9B979"));
        await capture("Driver-LightFace");
        CheckLighting();
        KeyDown(Key.Pagedown); await frame();
        await Click(Control("Main fabric #F6F7FB"));
        await capture("Driver-LightSuit");
        CheckLighting();
        Pad(JoyButton.B); await frame();
        Check(driverDraft==null && garage.Driver==look && workshopHelmet,"B cancels changes");
        await capture("Driver-Workshop");
        TabTo(Control("Edit pit crew")); KeyDown(Key.Enter); await frame();
        Check(crewDraft!=null && crewPreview!=null && !previewCar!.Visible,"crew draft");
        for(int i=0;i<CrewLook.Count;i++)
        {
            Check(crewMember==i && crewPreview!.Member==i && crewDraft![i]==OriginalMember(i),"legacy member "+i);
            Pad(JoyButton.RightShoulder); await frame();
        }
        Check(crewMember==0 && workshopHelmet,"roster wrap");
        await Click(Control("Taller by 1 cm"));
        Check(crewDraft![0].Height==177 && garage.Crew(0).Height==176,"no early crew write");
        KeyDown(Key.Escape); await frame();
        Check(crewDraft==null && crewPreview==null && previewCar!.Visible && workshopHelmet && padArea==crewButton,
            "cancel crew restores helmet editor and focus");
        await Click(crewButton);
        Check(crewDraft![0]==CrewLook.Default(0),"discard crew changes");
        Rect2 CrewOption(int y,int column,int total)
        {
            var point=GaragePanel.Position+new Vector2(523+474*(column+.5f)/total,y);
            return Hit(point)?.Area??throw new InvalidOperationException("Crew option missing");
        }
        TabTo(CrewOption(156,3,4)); Pad(JoyButton.A); await frame();
        await Click(Control("Shorter by 1 cm"));
        await Click(Control("Skin #482A20"));
        await Click(Control("Hair colour #984C2E"));
        await capture("Crew-Body");
        CheckLighting();
        Pad(JoyButton.X); await frame();
        Check(crewClose && workshopHelmet,"crew view");
        foreach(int shape in new[]{0,1,2})
        {
            await Click(CrewOption(249,shape,3));
            Check(crewDraft![0]==new CrewLook(3,175,shape,"482a20","984c2e"),"independent crew shape");
            foreach(bool low in new[]{false,true})
            {
                if(low)
                {
                    crewPreview!.Setup(true,PaintAt(0),PaintAt(1),PaintAt(2));
                    AimCrew();
                }
                var uniform=(MeshInstance3D)crewPreview!.FindChild("UniformEndurance",true,false);
                float flat=uniform.GetBlendShapeValue(uniform.FindBlendShapeByName("Flat"));
                float full=uniform.GetBlendShapeValue(uniform.FindBlendShapeByName("Full"));
                Check(flat==(shape==0?1:0) && full==(shape==2?1:0),"crew mesh shape "+shape);
                await capture((low?"Crew-Low":"Crew-Shape")+shape);
                CheckLighting();
            }
            PreviewCrew();
        }
        var firstMember=crewDraft![0];
        KeyDown(Key.Pageup); await frame();
        Check(crewMember==CrewLook.Count-1,"keyboard previous member");
        await Click(CrewOption(249,2,3));
        await Click(Control("Reset this member"));
        Check(crewDraft![crewMember]==CrewLook.Default(crewMember),"individual reset");
        await Click(Control("Taller by 1 cm"));
        await Click(Control("Next crew member"));
        Check(crewMember==0 && crewDraft![0]==firstMember,"member changes retained");
        TabTo(Control("Save pit crew")); Pad(JoyButton.A); await frame();
        Check(crewDraft==null && crewPreview==null && garage.Driver==look && padArea==crewButton,"save crew");
        garage=new Garage(System.IO.Path.GetDirectoryName(configPath)!);
        garage.SelectVoices(DriverSpeaker,EngineerSpeaker);
        for(int i=0;i<CrewLook.Count;i++)
        {
            var expected=i==0?firstMember:OriginalMember(i);
            if(i==CrewLook.Count-1) expected=expected with{Height=expected.Height+1};
            Check(garage.Crew(i)==expected,"reopened crew member "+i);
        }
        await Click(crewButton);
        await Click(Control("Reset this member"));
        Pad(JoyButton.B); await frame();
        Check(garage.Crew(0)==firstMember && garage.Driver==look && workshopHelmet,"B cancels crew reset");
        Pad(JoyButton.B); await frame();
        PickSpeaker(0,true);
        Check(!femaleDriver && DriverIdentity==Garage.DefaultDriver(0) && previewCar!.CurrentDriver==DriverIdentity,
            "new voice uses its own portrait");
        PickSpeaker(originalVoice,true);
        Check(DriverIdentity==look && previewCar!.CurrentDriver==look,"voice restores customized appearance");
        StartSession();
        Check(view==View.Race && model.CurrentDriver==look && model.CrewGarage?.Crew(0)==firstMember,"in-car identity and crew");
        EndSession();
        VerifySeatedDrivers();
        GD.Print($"Driver look passed · legacy helmet, build, face, suit, save, reopen, cancel, radio, cockpit and {CrewLook.Count} crew slots plus six shape/detail combinations");
    }
}
