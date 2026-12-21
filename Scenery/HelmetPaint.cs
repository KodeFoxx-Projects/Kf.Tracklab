using Godot;
using System.Collections.Generic;

namespace TrackLab;

public partial class RaceCar
{
    internal void SetHelmetPaint(int scheme,Color coat,Color band,Color trim)
    {
        static Vector3 Ink(Color value)=>new(value.R,value.G,value.B);
        _paint.SetShaderParameter("helmet_scheme",scheme);
        _paint.SetShaderParameter("helmet_main",Ink(coat));
        _paint.SetShaderParameter("helmet_band",Ink(band));
        _paint.SetShaderParameter("helmet_trim",Ink(trim));
    }

    // Isolate only the showroom driver. The head retains its materials and
    // decals. Returning restores the exact set of visible car nodes.
    readonly List<Node3D> _hiddenForHelmet=[];
    internal void ShowHelmetOnly(bool isolate)
    {
        if(!isolate)
        {
            foreach(var part in _hiddenForHelmet)
                if(IsInstanceValid(part)) part.Visible=true;
            _hiddenForHelmet.Clear();
            return;
        }
        if(_hiddenForHelmet.Count!=0 || _pilot==null || GetViewport() is not SubViewport) return;
        void HideBody(Node3D owner,Node3D keep)
        {
            foreach(var item in owner.GetChildren())
                if(item is Node3D part && part!=keep && part.Visible)
                {
                    _hiddenForHelmet.Add(part);
                    part.Visible=false;
                }
        }
        HideBody(this,_pilot);
        HideBody(_pilot,_head);
    }
}
