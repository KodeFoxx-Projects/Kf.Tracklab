using Godot;
using System;

namespace TrackLab;

public partial class RaceCar
{
    /// <summary>Fold a local corner of the shell on impact. Wheel is optional for centre hits.</summary>
    public void Crush(float side,float speed,int wheel=-1)
    {
        if(_wheelStates.Count!=4 || speed<=0 || !float.IsFinite(speed) || !float.IsFinite(side)) return;
        float force=Math.Clamp(speed/46,.035f,1);
        CrushAmount=1-(1-CrushAmount)*(1-force);
        var half=_model switch
        {
            CarClass.Formula=>new Vector2(.88f,2.51f),
            CarClass.Truck=>new Vector2(1.18f,2.87f),
            CarClass.ClioCup=>new Vector2(.9f,2.025f),
            CarClass.M2CS=>new Vector2(.927f,2.23f),
            _=>new Vector2(.95f,2.27f)
        };
        bool rear=wheel is 2 or 3;
        float hitZ=rear?1:-1;
        float x=Math.Clamp(side,-1,1);
        if((uint)wheel<4 && Math.Abs(x)>.2f)
            x=MathF.CopySign(Math.Max(.57f,Math.Abs(x)),_wheelStates[wheel].Seat.X);
        var centre=new Vector2(half.X*x,half.Y*hitZ*(1-.28f*Math.Abs(x)));
        float roof=_model==CarClass.Truck?1.36f:_model==CarClass.Formula?.79f:.865f;
        using var arrays=_chassis.Mesh.SurfaceGetArrays(0);
        using var sourceVertices=arrays[(int)Mesh.ArrayType.Vertex];
        using var sourceNormals=arrays[(int)Mesh.ArrayType.Normal];
        using var sourceColors=arrays[(int)Mesh.ArrayType.Color];
        var vertices=sourceVertices.AsVector3Array();
        var normals=sourceNormals.AsVector3Array();
        var colors=sourceColors.AsColorArray();

        // Subtract a smooth dent and buckle the centre into smaller folds.
        // Match identical vertices deterministically, including shared seams.
        for(int i=0;i<vertices.Length;i++)
        {
            var p=vertices[i];
            float dx=(p.X-centre.X)/(half.X*1.32f);
            float dz=(p.Z-centre.Y)/(half.Y*.61f);
            float dent=force*(1-Mathf.SmoothStep(0,1.14f,dx*dx+dz*dz));
            dent*=1-Mathf.SmoothStep(roof*.69f,roof*1.06f,p.Y);
            if(dent<.001f) continue;
            float fold=MathF.Sin(14.1f*p.Z+5.4f*p.X+8.8f*p.Y);
            vertices[i]=p+new Vector3(-x*.52f+.116f*fold,.131f+.154f*fold,
                -hitZ*(.867f-.343f*Math.Abs(x)+.082f*fold))*dent;
            colors[i].A*=Math.Clamp(1-dent*(.68f+.41f*fold),.075f,1);
        }
        // Only damage events allocate a mesh. Keep the clean mesh for repair.
        for(int i=0;i<vertices.Length;i+=3)
        {
            // Undamaged car panels retain the smooth normals from Blender.
            if(colors[i].A==1 && colors[i+1].A==1 && colors[i+2].A==1) continue;
            var n=(vertices[i+1]-vertices[i]).Cross(vertices[i+2]-vertices[i]).Normalized();
            if(n.LengthSquared()>.9f) normals[i]=normals[i+1]=normals[i+2]=n;
        }
        using Variant dentedVertices=vertices;
        using Variant dentedNormals=normals;
        using Variant dentedColors=colors;
        arrays[(int)Mesh.ArrayType.Vertex]=dentedVertices;
        arrays[(int)Mesh.ArrayType.Normal]=dentedNormals;
        arrays[(int)Mesh.ArrayType.Color]=dentedColors;
        var body=new ArrayMesh();
        body.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles,arrays);
        _chassis.Mesh=body;
        foreach(var (lens,mount) in _lamps)
            if(mount==null) lens.Locate(vertices,colors);
    }
}
