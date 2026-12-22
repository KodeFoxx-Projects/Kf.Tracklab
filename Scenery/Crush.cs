using Godot;
using System;

namespace TrackLab;

public partial class RaceCar
{
    /// <summary>Fold a local corner of the shell on impact. Wheel is optional for centre hits.</summary>
    public void Crush(float side,float speed,int wheel=-1)
    {
        if(_wheelStates.Count!=4 || speed<=0 || !float.IsFinite(speed) || !float.IsFinite(side)) return;
        float force=Math.Clamp(speed/(_model switch
        {
            CarClass.Formula=>40,CarClass.GT=>46,CarClass.Truck=>58,_=>51
        }),.035f,1);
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
        FoldSurface(null,half,x,hitZ,force,speed);
        // A slower strike can buckle the wing, bumper and lights while
        // they stay attached. Subsequent contacts act on the folded mesh.
        for(int i=0;i<_intactCount;i++)
        {
            var part=_parts[i];
            if(part.Detached || part.Corner>=0 || part.Side!=0 || part.Rear!=rear) continue;
            FoldSurface(part,half,x,hitZ,force,speed);
        }
    }

    private void FoldSurface(Panel? panel,Vector2 half,float x,float hitZ,float force,float speed)
    {
        var target=panel?.Current??_currentBody;
        bool rear=hitZ>0;
        var centre=new Vector2(half.X*x,half.Y*hitZ*(1-.23f*Math.Abs(x)));
        float roof=_model==CarClass.Truck?1.36f:_model==CarClass.Formula?.79f:.96f;
        float scrape=Mathf.SmoothStep(.44f,.98f,Math.Abs(x));
        using var arrays=target.SurfaceGetArrays(0);
        using var sourceVertices=arrays[(int)Mesh.ArrayType.Vertex];
        using var sourceNormals=arrays[(int)Mesh.ArrayType.Normal];
        using var sourceColors=arrays[(int)Mesh.ArrayType.Color];
        using var sourceStyle=arrays[(int)Mesh.ArrayType.TexUV];
        var vertices=sourceVertices.AsVector3Array();
        var normals=sourceNormals.AsVector3Array();
        var colors=sourceColors.AsColorArray();

        ref var bay=ref (rear?ref _rearBay:ref _frontBay);
        if(panel==null && force>.76f && bay?.Visible!=true)
        {
            // Peel the struck end into two pieces. Keep all body indices
            // stable because working lamps attach to specific triangles.
            var style=sourceStyle.AsVector2Array();
            var left=new Coachwork();
            var right=new Coachwork();
            float start=half.Y*(.78f-.24f*force);
            for(int i=0;i<vertices.Length;i+=3)
            {
                var p=(vertices[i]+vertices[i+1]+vertices[i+2])/3;
                float seam=start+.076f*MathF.Sin(17*p.X+6*p.Y)+.19f*MathF.Max(0,-p.X*x);
                if(p.Z*hitZ<seam || p.Y<.095f || p.Y>roof*1.04f) continue;
                var sheet=p.X<0?left:right;
                for(int j=i;j<i+3;j++)
                {
                    var q=vertices[j];
                    float crease=MathF.Sin(12*q.Z+6*q.X)*MathF.Abs(q.X);
                    q.Y+=crease*.085f;
                    q.Z-=hitZ*(.07f+.16f*MathF.Abs(crease));
                    var tint=colors[j]; tint.A*=.74f;
                    sheet.ImpactVertex(q,normals[j],tint,style[j]);
                    vertices[j]=p;
                    colors[j].A=0;
                }
            }
            if(!left.Empty || !right.Empty)
            {
                Shed(left,-1,rear,speed*.85f);
                Shed(right,1,rear,speed*.77f);
                bay??=FitBay(rear);
                bay.Show();
            }
        }

        // Subtract a smooth dent and buckle the centre into smaller folds.
        // Match identical vertices deterministically, including shared seams.
        bool changed=false;
        for(int i=0;i<vertices.Length;i++)
        {
            var p=vertices[i];
            if(colors[i].A==0) continue;
            float dx=(p.X-centre.X)/(half.X*1.32f);
            float dz=(p.Z-centre.Y)/(half.Y*.61f);
            float corner=1-Mathf.SmoothStep(0,1.14f,dx*dx+dz*dz);
            // A glancing scrape continues down the sill and door skin.
            float side=scrape*Mathf.SmoothStep(.39f,.8f,p.X*x/half.X);
            side*=1-Mathf.SmoothStep(.28f,.9f,Math.Abs(p.Z/half.Y-hitZ*.22f));
            float dent=force*Math.Max(corner,side);
            if(panel==null) dent*=1-Mathf.SmoothStep(roof*.69f,roof*1.06f,p.Y);
            if(dent<.001f) continue;
            changed=true;
            float fold=MathF.Sin(14.1f*p.Z+5.4f*p.X+8.8f*p.Y);
            float crease=MathF.Sin(32*p.Y+2.3f*p.Z);
            float depth=dent*(.25f+.75f*colors[i].A);
            vertices[i]=p+new Vector3(-x*(.53f+.17f*crease)+.116f*fold,.113f+.143f*fold,
                -hitZ*(.867f-.343f*Math.Abs(x)+.082f*fold)*(1-.73f*side))*depth;
            colors[i].A*=Math.Clamp(1-dent*(1.15f+.61f*fold+.56f*crease),.075f,1);
        }
        if(!changed && bay?.Visible!=true) return;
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
        var body=CircuitWorld.TriangleMesh(arrays);
        if(panel==null)
        {
            _chassis.Mesh=body;
            _currentBody=body;
        }
        else panel.Shape(body);
        foreach(var (lens,mount) in _lamps)
            if(mount==panel) lens.Locate(vertices,colors);
    }
}
