using Godot;
using System;
using V=System.Numerics.Vector2;

namespace TrackLab;

public partial class CircuitWorld
{
    ImageTexture? _pages,_coverage;
    ShaderMaterial? _aircraftPaint;
    Vector3 _pageGrid;

    void BuildDecorations(Circuit circuit,Layout layout,bool fast)
    {
        if(circuit.Props is not {Count:>0} && circuit.Rivers is not {Count:>0})
        {
            if(_pages==null) return;
            _pageGrid=default;
            _pages.Dispose();
            _coverage!.Dispose();
            _pages=_coverage=null;
        }
        else
        {
            var field=new DecorationField(circuit,layout,fast);
            _pageGrid=new(field.Left,field.Top,field.Pitch);
            Upload(ref _pages,field.Columns,field.Rows,field.Pages);
            Upload(ref _coverage,field.Side,field.Side,field.Pixels);
        }
        ApplyDecorations(_finish);
        ApplyDecorations(_mirrorPaint);
        ApplyDecorations(_aircraftPaint);

        static void Upload(ref ImageTexture? target,int width,int height,byte[] pixels)
        {
            using var image=Image.CreateFromData(width,height,false,Image.Format.Rg8,pixels);
            if(target==null) target=ImageTexture.CreateFromImage(image);
            else if(target.GetWidth()!=width || target.GetHeight()!=height) target.SetImage(image);
            else target.Update(image);
        }
    }

    void ApplyDecorations(ShaderMaterial? material)
    {
        if(material==null) return;
        material.SetShaderParameter("scenery_grid",_pageGrid);
        material.SetShaderParameter("scenery_tiles",_pages!);
        material.SetShaderParameter("scenery_field",_coverage!);
    }

    // Only the authored props carry alpha .25. The grass shader reads the
    // same water coverage on exactly the triangles that support the tyres.
    const string DecorationShader="""
        uniform sampler2D scenery_tiles : filter_nearest, repeat_disable;
        uniform sampler2D scenery_field : filter_linear, repeat_disable;
        uniform vec3 scenery_grid;
        vec2 scenery(vec2 p) {
            vec2 tile=p/64.;
            vec2 cell=floor(tile)-scenery_grid.xy;
            vec2 bounds=vec2(textureSize(scenery_tiles,0));
            if(any(lessThan(cell,vec2(0.))) || any(greaterThanEqual(cell,bounds))) return vec2(0.);
            vec2 page=round(texture(scenery_tiles,(cell+.5)/bounds).rg*255.)-1.;
            if(page.x<0.) return vec2(0.);
            vec2 here=page*scenery_grid.z+1.+fract(tile)*(scenery_grid.z-2.);
            return texture(scenery_field,here/vec2(textureSize(scenery_field,0))).rg;
        }
        """;
}
