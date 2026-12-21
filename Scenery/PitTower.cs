using System;
using Godot;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class CircuitWorld
{
    internal Transform3D? PitDisplay { get; private set; }

    // Keep the tower on the garage roof, behind the service marks. The clock
    // faces approaching drivers, the opposite grandstand and pit exit.
    private void TimingTower(V p,V f,V r)
    {
        Box(p,f,6,6,8.5f,11,Glass);
        Box(p,f,10,10,10.8f,11.4f,_venue.Accent);
        Box(p,f,9.6f,9.6f,11.4f,18.6f,0x151f2c);
        Box(p,f,10,10,18.6f,19.1f,_venue.Trim);
        Box(p,f,10.6f,10.6f,19.1f,19.55f,Alloy);
        // Local +Z points at the circuit. Side panels face both ways.
        PitDisplay = new Transform3D(new Basis(At(Right(r),0),Vector3.Up,At(-r,0)),_batch.Aligned(p,15));
    }
}

public partial class Trackside
{
    const int PanelWidth=60, PanelHeight=39;
    private readonly byte[] _panelPixels=new byte[PanelWidth*PanelHeight*3];
    private readonly Image _panelImage=new();
    private ImageTexture? _clockTexture;
    private MultiMesh? _clockFaces;
    private (int Lap,int Seconds,float Last,float Best) _clockState=(-1,0,0,0);

    private void PositionClock(Transform3D? mount)
    {
        if (mount==null)
        {
            if (_clockFaces!=null) _clockFaces.VisibleInstanceCount=0;
            return;
        }
        if (_clockFaces==null)
        {
            PaintClock(0,0,0,0);
            var skin=new StandardMaterial3D {
                AlbedoTexture=_clockTexture, ShadingMode=BaseMaterial3D.ShadingModeEnum.Unshaded,
                TextureFilter=BaseMaterial3D.TextureFilterEnum.NearestWithMipmaps
            };
            _clockFaces=Instances("TimingTower",new QuadMesh { Size=new Vector2(9.37f,6.65f), Material=skin });
            _clockFaces.InstanceCount=3;
        }
        _clockFaces.VisibleInstanceCount=3;
        for (int i=-1;i<=1;i++)
        {
            var yaw=new Basis(Vector3.Up,i*Mathf.Pi*.5f);
            _clockFaces.SetInstanceTransform(i+1,mount.Value*new Transform3D(yaw,yaw.Z*4.92f));
        }
    }

    // One small mipmapped texture for all three faces. No fonts or label
    // nodes. Only refresh on a whole second, a lap result or a reset.
    internal void UpdateClock(HotLap? run)
    {
        if (_clockFaces==null || _clockFaces.VisibleInstanceCount==0) return;
        PaintClock(run?.Lap??0,(int)(run?.LapTime??0),run?.LastLap??0,run?.BestLap??0);
    }

    private void PaintClock(int lap,int seconds,float last,float best)
    {
        if (_clockState==(lap,seconds,last,best)) return;
        _clockState=(lap,seconds,last,best);
        Array.Fill(_panelPixels,(byte)18);
        Span<char> line=stackalloc char[12];
        Print(2,3,"LAP",0x8cbed7);
        if (lap==0) Print(24,3,"OUT",0xffc94b);
        else if (lap.TryFormat(line,out int written)) Print(24,3,line[..written],0xffc94b);
        Print(2,12,"LIVE",0x8cbed7);
        if (line.TryWrite(System.Globalization.CultureInfo.InvariantCulture,$"{seconds/60}:{seconds%60:00}",out int count))
            Print(24,12,line[..count],0xffffff);
        Print(2,21,"LAST",0x8cbed7);
        Print(20,21,LapClock.Label(last),0xffc94b);
        Print(2,30,"BEST",0x8cbed7);
        Print(20,30,LapClock.Label(best),0x6fffba);
        _panelImage.SetData(PanelWidth,PanelHeight,false,Image.Format.Rgb8,_panelPixels);
        _panelImage.GenerateMipmaps();
        if (_clockTexture==null) _clockTexture=ImageTexture.CreateFromImage(_panelImage);
        else _clockTexture.Update(_panelImage);
    }

    private void Print(int x,int y,ReadOnlySpan<char> text,uint colour)
    {
        foreach (char c in text)
        {
            if (x+3>PanelWidth) break;
            int dots=c switch {
                '0'=>0b111_101_101_101_111, '1'=>0b010_110_010_010_111, '2'=>0b111_001_111_100_111,
                '3'=>0b111_001_111_001_111, '4'=>0b101_101_111_001_001, '5'=>0b111_100_111_001_111,
                '6'=>0b111_100_111_101_111, '7'=>0b111_001_010_010_010, '8'=>0b111_101_111_101_111,
                '9'=>0b111_101_111_001_111, ':'=>0b000_010_000_010_000, '.'=>0b000_000_000_000_010,
                'A'=>0b010_101_111_101_101, 'B'=>0b110_101_110_101_110, 'E'=>0b111_100_110_100_111,
                'I'=>0b111_010_010_010_111, 'L'=>0b100_100_100_100_111, 'O'=>0b010_101_101_101_010,
                'P'=>0b110_101_110_100_100, 'S'=>0b011_100_010_001_110, 'T'=>0b111_010_010_010_010,
                'U'=>0b101_101_101_101_111, 'V'=>0b101_101_101_101_010, _=>0b000_000_111_000_000
            };
            for (int n=0;n<15;++n)
            {
                if ((dots & (1<<(14-n)))==0) continue;
                int i=((y+n/3)*PanelWidth+x+n%3)*3;
                _panelPixels[i]=(byte)(colour>>16);
                _panelPixels[i+1]=(byte)(colour>>8);
                _panelPixels[i+2]=(byte)colour;
            }
            x+=4;
        }
    }
}
