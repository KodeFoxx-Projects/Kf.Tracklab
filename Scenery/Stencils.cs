using Godot;
using V = System.Numerics.Vector2;

namespace TrackLab;

// Five rows of three dots, most significant bit at the top left. The pit
// clock and the signs share one alphabet without loading fonts or textures.
internal static class TrackStencil
{
    internal static int Glyph(char c) => char.ToUpperInvariant(c) switch {
        '0'=>0b111_101_101_101_111, '1'=>0b010_110_010_010_111, '2'=>0b111_001_111_100_111,
        '3'=>0b111_001_111_001_111, '4'=>0b101_101_111_001_001, '5'=>0b111_100_111_001_111,
        '6'=>0b111_100_111_101_111, '7'=>0b111_001_010_010_010, '8'=>0b111_101_111_101_111,
        '9'=>0b111_101_111_001_111, ':'=>0b000_010_000_010_000, '.'=>0b000_000_000_000_010,
        'A'=>0b010_101_111_101_101, 'B'=>0b110_101_110_101_110, 'C'=>0b011_100_100_100_011,
        'D'=>0b110_101_101_101_110, 'E'=>0b111_100_110_100_111, 'F'=>0b111_100_110_100_100,
        'G'=>0b011_100_101_101_011, 'H'=>0b101_101_111_101_101, 'I'=>0b111_010_010_010_111,
        'J'=>0b001_001_001_101_010, 'K'=>0b101_101_110_101_101, 'L'=>0b100_100_100_100_111,
        'M'=>0b101_111_111_101_101, 'N'=>0b101_111_111_111_101, 'O'=>0b010_101_101_101_010,
        'P'=>0b110_101_110_100_100, 'Q'=>0b010_101_101_111_011, 'R'=>0b110_101_110_101_101,
        'S'=>0b011_100_010_001_110, 'T'=>0b111_010_010_010_010, 'U'=>0b101_101_101_101_111,
        'V'=>0b101_101_101_101_010, 'W'=>0b101_101_111_111_101, 'X'=>0b101_101_010_101_101,
        'Y'=>0b101_101_010_010_010, 'Z'=>0b111_001_010_100_111, '/'=>0b001_001_010_100_100,
        '<'=>0b001_010_100_010_001, '>'=>0b100_010_001_010_100, ' '=>0, _=>0b000_000_111_000_000
    };
}

public partial class CircuitWorld
{
    // View is the observer's gaze. Use a horizontal centre and lower edge for
    // a wall, or the centre of the painted rectangle for a ground marking.
    private void Stencil(V p,V view,float bottom,float height,string text,uint ink,bool flat=false)
    {
        float unit=height*.2f;
        var right=Right(view)*unit;
        V origin=p-right*((text.Length*4-1)*.5f);
        Vector3 Dot(int x,int y) => flat
            ? _batch.Aligned(origin+right*x+view*((2.5f-y)*unit),bottom)
            : _batch.Aligned(origin+right*x,bottom+(5-y)*unit);
        foreach (char c in text)
        {
            // Merge adjoining painted dots into strokes. A large T is two
            // quads and adds no new material or draw to the circuit batch.
            int dots=TrackStencil.Glyph(c);
            for (int y=0;y<5 && dots!=0;y++)
            for (int x=0;x<3;x++)
            {
                int bit=1<<(14-y*3-x);
                if ((dots&bit)==0) continue;
                int w=1,h=1,row=bit;
                while (x+w<3 && (dots&(bit>>w))!=0)
                {
                    row|=bit>>w;
                    w++;
                }
                dots&=~row;
                while (y+h<5 && (dots&(row>>3))==(row>>3))
                {
                    row>>=3;
                    dots&=~row;
                    h++;
                }
                _batch.Quad(Dot(x,y),Dot(x+w,y),Dot(x+w,y+h),Dot(x,y+h),ink);
            }
            origin+=right*4;
        }
    }
}
