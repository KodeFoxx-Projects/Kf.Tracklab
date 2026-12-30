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
            CarClass.MonsterTruck=>new Vector2(1.20f,2.82f),
            CarClass.StadiumTruck=>new Vector2(1.10f,2.31f),
            CarClass.ClioCup=>new Vector2(.9f,2.025f),
            CarClass.M2CS=>new Vector2(.927f,2.23f),
            CarClass.FunCup=>new Vector2(.87f,1.925f),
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

    // Clip the torn end at the fold and down the centreline. Taking whole
    // triangles by their centroid peels long bonnet stripes into spikes.
    readonly record struct SkinPoint(Vector3 P,Vector3 N,Color Tint,Vector2 Style,float Depth);

    static int ClipSkin(ReadOnlySpan<SkinPoint> source,Span<SkinPoint> result,bool side,bool positive)
    {
        int count=0;
        var a=source[^1];
        float da=side?a.P.X:a.Depth;
        foreach(var b in source)
        {
            float db=side?b.P.X:b.Depth;
            if(da*db<0)
            {
                float t=da/(da-db);
                result[count++]=new(a.P.Lerp(b.P,t),a.N.Lerp(b.N,t).Normalized(),
                    a.Tint.Lerp(b.Tint,t),a.Style.Lerp(b.Style,t),0);
            }
            if(positive?db>=0:db<=0) result[count++]=b;
            a=b;
            da=db;
        }
        return count;
    }

    private void FoldSurface(Panel? panel,Vector2 half,float x,float hitZ,float force,float speed)
    {
        var target=panel?.Current??_currentBody;
        bool rear=hitZ>0;
        var centre=new Vector2(half.X*x,half.Y*hitZ*(1-.23f*Math.Abs(x)));
        float roof=_model switch {
            CarClass.Truck=>1.36f, CarClass.Formula=>.79f,
            CarClass.MonsterTruck=>2.48f,CarClass.StadiumTruck=>1.47f,_=>.96f
        };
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
            Span<SkinPoint> face=stackalloc SkinPoint[3],cut=stackalloc SkinPoint[4],part=stackalloc SkinPoint[5];
            var extra=new System.Collections.Generic.List<SkinPoint>();
            void Keep(int index,SkinPoint q)
            {
                vertices[index]=q.P;
                normals[index]=q.N;
                colors[index]=q.Tint;
                style[index]=q.Style;
            }
            void ShedPoint(Coachwork sheet,SkinPoint point)
            {
                var q=point.P;
                float crease=MathF.Sin(12*q.Z+6*q.X)*MathF.Abs(q.X);
                q.Y+=crease*.085f;
                q.Z-=hitZ*(.07f+.16f*MathF.Abs(crease));
                var tint=point.Tint;
                tint.A*=.74f;
                sheet.ImpactVertex(q,point.N,tint,point.Style);
            }
            for(int i=0;i<vertices.Length;i+=3)
            {
                var p=(vertices[i]+vertices[i+1]+vertices[i+2])/3;
                if(p.Y<.095f || p.Y>roof*1.04f || colors[i].A==0) continue;
                if(Math.Max(vertices[i].Z*hitZ,Math.Max(vertices[i+1].Z*hitZ,vertices[i+2].Z*hitZ))<start-.076f)
                    continue;
                for(int j=0;j<3;j++)
                {
                    var q=vertices[i+j];
                    float seam=start+.076f*MathF.Sin(17*q.X+6*q.Y)+.19f*MathF.Max(0,-q.X*x);
                    face[j]=new(q,normals[i+j],colors[i+j],style[i+j],q.Z*hitZ-seam);
                }
                int removed=ClipSkin(face,cut,false,true);
                if(removed<3) continue;
                for(int side=0;side<2;side++)
                {
                    int count=ClipSkin(cut[..removed],part,true,side==1);
                    var sheet=side==0?left:right;
                    for(int j=2;j<count;j++)
                    {
                        ShedPoint(sheet,part[0]);
                        ShedPoint(sheet,part[j-1]);
                        ShedPoint(sheet,part[j]);
                    }
                }
                // Keep the first retained triangle in its original lamp slot.
                int kept=ClipSkin(face,cut,false,false);
                if(kept<3)
                {
                    for(int j=i;j<i+3;j++)
                    {
                        vertices[j]=p;
                        colors[j].A=0;
                    }
                    continue;
                }
                for(int j=0;j<3;j++) Keep(i+j,cut[j]);
                if(kept==4)
                {
                    extra.Add(cut[0]);
                    extra.Add(cut[2]);
                    extra.Add(cut[3]);
                }
            }
            int original=vertices.Length;
            if(extra.Count>0)
            {
                // Regenerate Godot's derived tangents for the expanded vertex stream.
                arrays[(int)Mesh.ArrayType.Tangent]=default;
                Array.Resize(ref vertices,original+extra.Count);
                Array.Resize(ref normals,vertices.Length);
                Array.Resize(ref colors,vertices.Length);
                Array.Resize(ref style,vertices.Length);
                for(int j=0;j<extra.Count;j++) Keep(original+j,extra[j]);
            }
            using Variant retainedStyle=style;
            arrays[(int)Mesh.ArrayType.TexUV]=retainedStyle;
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
