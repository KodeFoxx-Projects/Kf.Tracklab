using Godot;
using System;
using System.IO;
using System.Threading.Tasks;

namespace TrackLab;

public partial class Studio
{
    // Isolated --smoke --garage-reel. Use the actual class tabs, turntable,
    // model labels and paint controls from the hotlap setup screen.
    async Task CaptureGarage()
    {
        if(!isolated || DisplayServer.GetName()=="headless")
            throw new InvalidOperationException("Garage capture requires an isolated graphical window");
        string folder=ProjectSettings.GlobalizePath("res://Builds/Showroom");
        Directory.CreateDirectory(folder);

        (CarClass type,int model,int paintA,int paintB)[] shots=[
            (CarClass.Formula,0,0,4),
            (CarClass.GT,1,5,3),
            (CarClass.Truck,2,1,2)
        ];
        const int frames=60; // Five seconds at 12 FPS. Do not duplicate the loop seam.
        for(int i=0;i<frames;i++)
        {
            var shot=shots[i/20];
            if(i%20==0)
            {
                garage.SelectVariant((int)shot.type,shot.model);
                garage.SelectPattern((int)shot.type,shot.paintA);
                if(i==0)
                {
                    carClass=shot.type;
                    PrepareRace();
                    if(dialog!=Dialog.Setup) throw new InvalidOperationException("Garage setup did not open");
                }
                else ShowCar(shot.type);
                GD.Print($"Garage reel · {CurrentModel} · {Patterns[shot.paintA]} / {Patterns[shot.paintB]}");
            }
            if(i%20==10)
            {
                garage.SelectPattern(ClassId,shot.paintB);
                Repaint(false);
            }

            // Cross head-on and tail-on views a little quicker, holding the
            // broad profiles. The orbit continues through each model change.
            float phase=.64f+MathF.Tau*i/frames;
            showroomYaw=phase+.13f*MathF.Sin(phase*2);
            showroomPitch=(shot.type==CarClass.Truck?.28f:.37f)-.061f*MathF.Cos(phase*2);
            AimShowroom();
            pointer=new(-1,-1);
            QueueRedraw();
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            RenderingServer.ForceDraw(false);

            // The setup panel is centred. Preserve the native pixels with
            // sixteen units of panel padding around the 548-wide preview.
            using var image=GetViewport().GetTexture().GetImage();
            float scale=image.GetWidth()/Size.X;
            int width=(int)MathF.Round(580*scale),height=(int)MathF.Round(398*scale);
            var crop=new Rect2I(image.GetWidth()/2-(int)MathF.Round(501*scale),
                image.GetHeight()/2-(int)MathF.Round(265*scale),width,height);
            using var panel=image.GetRegion(crop);
            if(panel.SavePng(Path.Combine(folder,$"{i:D3}.png"))!=Error.Ok)
                throw new InvalidOperationException($"Could not save showroom frame {i}");
        }
        Open(Dialog.None);
        GD.Print($"Garage reel · {frames} frames · 12 fps");
    }
}
