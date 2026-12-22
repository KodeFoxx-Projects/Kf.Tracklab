using System.Collections.Generic;
using Godot;

namespace TrackLab;

public partial class CircuitWorld
{
    private const int FlagWidth=120,FlagHeight=80;
    private readonly Dictionary<Emblem,byte[]> _civicRows=new();

    // Import each SVG as an Image, so the atlas is the only texture sent to
    // the GPU. Keep a small raster row per design across edits and layouts.
    private void PaintEmblem(Emblem emblem,byte[] pixels,int offset)
    {
        if(emblem==Emblem.Snetterton)
        {
            PaintSnettertonFlag(pixels,offset);
            return;
        }
        if(!_civicRows.TryGetValue(emblem,out var row))
        {
            string file=emblem==Emblem.HeusdenZolder?"Heusden-Zolder":emblem.ToString();
            string path=$"res://Assets/Flags/{file}.svg";
            using var image=ResourceLoader.Load<Image>(path,cacheMode:ResourceLoader.CacheMode.Ignore);
            if(image==null || image.IsEmpty())
            {
                GD.PushWarning($"Cannot read {path}. Using plain flag colours.");
                row=FallbackFlag(emblem);
            }
            else
            {
                // Both Antwerp designs have straight boundaries on whole
                // pixels. Keep those colours exact and filter finer charges.
                var filter=emblem is Emblem.AntwerpCity or Emblem.AntwerpProvince ?
                    Image.Interpolation.Nearest:Image.Interpolation.Lanczos;
                image.Resize(FlagWidth,FlagHeight,filter);
                image.Convert(Image.Format.Rgb8);
                row=image.GetData();
            }
            _civicRows.Add(emblem,row);
        }
        row.CopyTo(pixels,offset);
    }

    private static byte[] FallbackFlag(Emblem emblem)
    {
        var row=new byte[FlagWidth*FlagHeight*3];
        for(int y=0;y<FlagHeight;y++)
        for(int x=0;x<FlagWidth;x++)
        {
            int colour=emblem switch {
                Emblem.AntwerpCity=>y is <16 or >=64?0xda121a:0xffffff,
                Emblem.AntwerpProvince=>System.Math.Abs(x/20-y/20-1) switch {
                    1=>0xd81e05,2=>0xf9dd16,3=>0x0038a8,_=>0xffffff },
                Emblem.Europe=>0x003399,
                _=>0xfcdd04
            };
            int i=(y*FlagWidth+x)*3;
            row[i]=(byte)(colour>>16);
            row[i+1]=(byte)(colour>>8);
            row[i+2]=(byte)colour;
        }
        return row;
    }
}
