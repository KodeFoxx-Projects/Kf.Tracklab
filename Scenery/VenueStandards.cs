using System;

namespace TrackLab;

public partial class CircuitWorld
{
    // Original civic silhouettes, drawn into a single atlas row. A pole
    // uses the same UV grid as the other flags, regardless of art complexity.
    private const int FlagWidth=120,FlagHeight=80;

    private static void PaintEmblem(Emblem emblem,byte[] pixels,int offset)
    {
        const uint gold=0xffd51d,red=0xe22134,black=0x141519,green=0x087341;
        void Run(int y,int left,int right,uint colour)
        {
            int index=offset+(y*FlagWidth+left)*3;
            for(int x=left;x<right;x++)
            {
                pixels[index++]=(byte)(colour>>16);
                pixels[index++]=(byte)(colour>>8);
                pixels[index++]=(byte)colour;
            }
        }
        // Even-odd scanline fill permits the lobes and mane to be concave.
        void Shape(uint colour,ReadOnlySpan<byte> points,bool mirror=false)
        {
            Span<int> crossings=stackalloc int[points.Length/2];
            for(int y=0;y<FlagHeight;y++)
            {
                int count=0;
                for(int i=0,j=points.Length-2;i<points.Length;j=i,i+=2)
                {
                    int ya=points[j+1],yb=points[i+1];
                    if ((ya>y)==(yb>y)) continue;
                    int x=(int)MathF.Round(points[j]+(y+.5f-ya)*(points[i]-points[j])/(yb-ya));
                    crossings[count++]=mirror?FlagWidth-x:x;
                }
                crossings[..count].Sort();
                for(int i=1;i<count;i+=2) Run(y,crossings[i-1],crossings[i],colour);
            }
        }

        if (emblem==Emblem.Antwerp)
        {
            // The city flag has three bands with heights 1 : 3 : 1.
            for(int y=0;y<FlagHeight;y++) Run(y,0,FlagWidth,y is <16 or >=64?red:0xffffff);
            return;
        }
        for(int y=0;y<FlagHeight;y++) Run(y,0,FlagWidth,gold);
        if (emblem==Emblem.HeusdenZolder)
        {
            for(int side=0;side<2;side++)
            {
                bool mirror=side!=0;
                Shape(green,[60,4,56,5,54,10,55,17,51,13,46,13,43,17,45,22,51,27,51,29,
                    43,24,38,25,36,29,39,34,48,38,49,41,43,38,39,39,39,44,43,49,52,51,
                    58,57,58,75,60,75],mirror);
                Shape(green,[60,70,43,62,31,53,33,50,45,59,60,66],mirror);
                Shape(green,[24,36,30,37,35,41,38,46,37,51,33,55,27,54,23,50,21,43],mirror);
                Shape(gold,[22,49,29,48,34,45,37,41,38,44,33,48,27,50,22,51],mirror);
                Shape(gold,[60,18,59,35,45,28,59,38,59,49,49,44,60,54],mirror);
            }
            return;
        }

        // A left-facing Flemish lion. Red tips and tongue remain distinct
        // at trackside scale. Yellow cutouts separate the mane and joints.
        Shape(black,[68,46,77,43,82,39,83,33,81,25,81,18,84,11,90,8,98,9,101,13,
            101,18,96,23,90,22,88,18,91,16,94,18,97,16,96,13,91,12,86,16,85,23,
            88,31,88,39,84,46,76,50]);
        Shape(black,[84,31,93,26,99,27,104,23,101,31,95,34,100,35,93,39,86,37]);
        Shape(black,[51,26,59,23,66,29,64,35,70,41,79,43,82,49,80,54,73,54,63,49,
            55,46,45,47,50,41,43,42,49,35]);
        Shape(black,[46,12,50,7,56,9,62,5,61,10,70,11,66,14,73,19,66,18,72,26,65,23,
            69,33,58,26,57,33,50,29,43,29,42,25,49,25,51,21,47,20,43,21,40,17,39,13]);
        Shape(gold,[46,13,54,12,50,16,48,16]);
        Shape(gold,[58,13,63,14,66,17,60,15]);
        Shape(red,[49,22,47,24,40,24,35,21,35,18,38,21,44,22]);
        Shape(black,[53,30,44,31,35,27,32,20,32,14,29,9,25,10,28,16,23,12,19,14,25,20,
            19,19,18,23,26,25,29,32,34,33,33,37,40,35,45,39,52,35]);
        Shape(red,[29,11,27,6,23,6,25,11,20,11,16,14,21,16,22,14,25,14]);
        Shape(red,[21,20,16,18,14,22,19,23]);
        Shape(black,[51,36,42,38,33,44,27,43,21,39,18,42,23,46,17,46,17,50,24,50,20,54,
            23,57,29,51,38,50,44,52,42,48,49,46,56,42]);
        Shape(red,[22,41,18,37,14,38,18,43]);
        Shape(red,[19,46,13,45,12,48,18,50]);
        Shape(red,[23,56,17,54,18,59,21,58]);
        Shape(black,[64,44,58,44,54,48,56,53,49,59,40,60,35,59,31,62,36,65,30,66,30,70,
            37,68,34,72,38,75,43,69,55,67,61,63,59,68,67,62,65,56,70,51]);
        Shape(red,[34,63,28,60,25,63,31,65,26,68,27,72,32,69]);
        Shape(red,[36,72,30,74,32,77,38,75]);
        Shape(black,[71,44,66,49,69,55,79,60,82,65,78,68,72,68,69,72,76,72,74,76,80,76,
            83,73,93,72,88,67,89,61,95,59,88,57,84,51,79,46]);
        Shape(red,[73,69,67,68,65,72,70,72,68,76,75,76,77,73]);
        Shape(gold,[58,37,62,42,69,46,62,44,57,41]);
        Shape(gold,[75,49,80,52,83,57,78,54]);
    }
}
