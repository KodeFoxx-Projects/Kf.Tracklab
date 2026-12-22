using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;
using V=System.Numerics.Vector2;

namespace TrackLab;

public partial class Studio
{
    async Task VerifyBoards(Func<string,Task> capture)
    {
        if(!isolated) throw new InvalidOperationException("Use an isolated profile for marker tests");
        SetProcess(false);
        muted=autopilot=hudHidden=true;
        try
        {
            foreach(var (name,vehicle) in new[]{
                ("Spa-Francorchamps",CarClass.Formula),(snetterton[0].Name,CarClass.ClioCup),
                ("Circuit Zolder",CarClass.GT),(examples[0].Name,CarClass.Truck)})
            {
                void Check(bool ok,string reason)
                {
                    if(!ok) throw new InvalidOperationException($"{name} · {vehicle} · {reason}");
                }
                bool norfolk=name==snetterton[0].Name;
                Switch((norfolk?snetterton[0]:examples.Single(t=>t.Name==name)).Copy());
                carClass=vehicle;
                StartSession();
                muted=hudHidden=true;
                controlsTime=0;
                SetBroadcast(0);
                var boards=details.Boards;
                Check(details.StripedBoards==norfolk && details.BentleyPosts==(norfolk?2:0),"wrong venue equipment");
                Check(boards.Any(b=>b.Metres==50) && boards.Any(b=>b.Metres==100),"missing braking sequence");
                // Drive until a numbered board is actually in view from chase.
                int found=-1;
                for(int step=0;step<120*380 && found<0;step++)
                {
                    race.Step(StepTime,0,0,0);
                    if(step%3!=0 || race.Surface==Surface.Pit || race.Speed<18) continue;
                    for(int i=0;i<boards.Length;i++)
                    {
                        var b=boards[i];
                        if(b.Metres!=(vehicle==CarClass.GT?50:100) || V.Dot(b.Forward,race.Forward)<.96f) continue;
                        V delta=b.Position-race.Position;
                        if(delta.LengthSquared()>28*28 || V.Dot(delta,b.Forward) is <16 or >18) continue;
                        found=i;
                        break;
                    }
                }
                Check(found>=0,"no marker on running car approach");
                var board=boards[found];
                SyncCapture();
                var focus=World(board.Position,world.HeightAt(board.Position)+.9f);
                Check(!camera.IsPositionBehind(focus) && GetViewportRect().HasPoint(camera.UnprojectPosition(focus)),
                    "chase marker outside frame");
                await capture($"Board-{vehicle}-Chase");
                // Check the reverse print from a trackside telephoto angle.
                var side=SurfaceMap.Right(board.Forward)*board.Side;
                V lens=board.Position+board.Forward*25-side*3;
                camera.SetPerspective(25,.12f,3000);
                camera.LookAtFromPosition(World(lens,world.HeightAt(lens)+3),focus.Lerp(model.Position,.32f));
                await capture($"Board-{vehicle}-Rear");
                int Hit(V dir,float speed)=>details.StrikeBoard(board.Position-dir*4,board.Position+dir*4,dir,1,2.1f,speed);
                Check(Hit(board.Forward,5)==board.Metres && details.BoardDown(found),"nudge did not break board");
                details.UpdateEquipment(2,0,false,"");
                Check(!details.DebrisOnRoad && details.FoamPieces>2,"gentle touch fabricated a hazard");
                details.ResetEquipment();
                var angle=V.Normalize(board.Forward-side*.78f);
                Check(Hit(angle,61)==board.Metres && Hit(angle,61)==0,"missed hit or broken board blocked passage");
                details.UpdateEquipment(.36f,0,false,"");
                Check(details.FoamPieces>2,"missing foam fragments");
                await capture($"Board-{vehicle}-Shatter");
                details.UpdateEquipment(2,0,false,"");
                Check(details.DebrisOnRoad,"missing debris on the road");
                details.ClearBoardDebris();
                Check(!details.DebrisOnRoad && details.FoamPieces==0 && details.BoardDown(found) &&
                    Hit(angle,61)==0,"cleanup restored a broken marker");
                details.ResetEquipment();
                Check(!details.BoardDown(found),"session reset did not restore marker");
                EndSession();
                GD.Print($"{name} · {vehicle} · {boards.Length} boards · chase, reverse, fragment and cleanup checks passed");
            }
        }
        finally { SetProcess(true); }
    }
}
