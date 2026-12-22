using Godot;
using System;
using System.Collections.Generic;

namespace TrackLab;

/// <summary>Adult standing portrait, facing -Z, with the soles on the origin.</summary>
public partial class DriverPortrait : Node3D
{
    const string ScenePath="res://Assets/Driver/Portrait.glb";
    PackedScene? scene;
    readonly List<MeshInstance3D> pieces=new();
    readonly Dictionary<string,StandardMaterial3D> wardrobe=new();

    internal static Color Tint(string slot,DriverLook look)
    {
        Color skin=new(look.Skin), hair=new(look.HairColour);
        Color suit=new(look.Primary), secondary=new(look.Secondary), accent=new(look.Accent);
        return slot switch
        {
            "Skin"=>skin,
            "Fold"=>skin.Darkened(.32f),
            "White"=>new("e6dfcf"),
            "Light"=>Colors.White,
            "Liner"=>new("311d22"),
            "Pupil"=>new("141524"),
            "Iris"=>new(look.Eyes),
            "Brow"=>hair.Darkened(.26f),
            "Lip"=>skin.Lerp(new("812f32"),.54f),
            "Blush"=>skin.Lerp(new("c35854"),.42f),
            "Hair"=>hair,
            "Gloss"=>hair.Lightened(.072f),
            "Secondary"=>secondary,
            "Accent"=>accent,
            "Stripe"=>look.Suit==1?secondary:suit,
            "Seam"=>look.Suit==0?secondary:accent,
            "Yoke"=>look.Suit==2?accent:suit,
            "Flank"=>look.Suit==2?secondary:suit.Darkened(.14f),
            "Glove"=>suit.Darkened(.36f),
            "Zip"=>new("232635"),
            _=>suit
        };
    }

    public void Setup(DriverLook look)
    {
        if(scene==null)
        {
            scene=GD.Load<PackedScene>(ScenePath);
            var figure=scene.Instantiate<Node3D>();
            AddChild(figure);
            foreach(MeshInstance3D piece in figure.FindChildren("*","MeshInstance3D",true,false))
            {
                pieces.Add(piece);
                for(int i=0;i<piece.Mesh.GetSurfaceCount();i++)
                {
                    string slot=piece.Mesh.SurfaceGetMaterial(i).ResourceName;
                    if(!wardrobe.TryGetValue(slot,out var paint))
                    {
                        paint=new StandardMaterial3D
                        {
                            CullMode=BaseMaterial3D.CullModeEnum.Disabled,
                            Roughness=slot is "White" or "Iris" or "Light"?.34f:.83f
                        };
                        wardrobe.Add(slot,paint);
                    }
                    piece.SetSurfaceOverrideMaterial(i,paint);
                }
            }
        }
        foreach(var (slot,paint) in wardrobe) paint.AlbedoColor=Tint(slot,look);
        string prefix=look.Female?"F":"M";
        float height=(1.64f+.12f*look.Height)/1.76f;
        Scale=Vector3.One*height;
        foreach(var piece in pieces)
        {
            string name=piece.Name;
            bool jacket=name==prefix+"Jacket";
            bool suit=jacket || name==prefix+"Suit";
            piece.Visible=suit || name==prefix+"Face" || name==prefix+"Hair"+look.Hair;
            if(!piece.Visible) continue;
            float build=look.Build-1;
            if(!suit)
            {
                if(name==prefix+"Face")
                {
                    piece.SetBlendShapeValue(piece.FindBlendShapeByName("Round"),look.Face==1?1:0);
                    piece.SetBlendShapeValue(piece.FindBlendShapeByName("Defined"),look.Face==2?1:0);
                }
                // Scale the face and hair about the crown so the selected
                // height stays exact and the chin still clears the collar.
                piece.Scale=new(1.105f+.015f*build,1.075f,1.075f);
                piece.Position=Vector3.Up*(1.76f*(1-piece.Scale.Y));
                continue;
            }
            piece.Scale=new(.94f+.07f*build,.98f,.97f+.096f*build);
            if(!jacket) continue;
            piece.SetBlendShapeValue(piece.FindBlendShapeByName("Tapered"),look.Chest==0?1:0);
            piece.SetBlendShapeValue(piece.FindBlendShapeByName("Roomy"),look.Chest==2?1:0);
        }
    }
}
