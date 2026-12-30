using System;
using V = System.Numerics.Vector2;

namespace TrackLab;

// Gameplay tuning, not measured crash-test parameters. A finite stroke can
// soften a modest strike, then bottoms out as incident energy increases.
internal readonly record struct BarrierResponse(float Stroke,float Capacity,float Rebound,float Friction)
{
    internal static BarrierResponse For(BarrierMaterial material)=>material switch
    {
        BarrierMaterial.SteelRail => new(.28f,47_000,.24f,.21f),
        BarrierMaterial.BeltedTyres => new(.76f,135_000,.16f,.48f),
        BarrierMaterial.Modular => new(1f,195_000,.08f,.32f),
        BarrierMaterial.SteelFoam => new(.62f,148_000,.13f,.18f),
        BarrierMaterial.PitEnd => new(1.25f,230_000,.05f,.42f),
        BarrierMaterial.Concrete => new(0,0,.19f,.29f),
        _=>throw new ArgumentOutOfRangeException(nameof(material))
    };

    internal BarrierImpact Resolve(BarrierContact hit,V centre,V incoming,float yaw,float mass,float inertia,
        float wetness,int corner,out float load)
    {
        V arm=hit.Point-centre,n=hit.Normal;
        float leverage=V.Dot(SurfaceMap.Right(arm),n);
        float speed=V.Dot(incoming,n);
        float closing=hit.IsJumpBar?hit.EdgeSpeed:Math.Max(0,-speed-yaw*leverage);
        float energy=.5f*mass*closing*closing;
        float fraction=Capacity>0?Math.Min(1,energy/Capacity):0;
        float absorbed=Math.Min(energy*.40f,Capacity*.36f);
        load=MathF.Sqrt(Math.Max(0,closing*closing-2*absorbed/mass));
        float bounce=Rebound*closing*(1-.45f*fraction);
        // Friction opposes the motion at the contact patch. A dragging
        // corner can turn the car even if its centre has no lateral slip.
        // Tangential scraping through bodywork couples less strongly to
        // the chassis than the normal blow. Limit friction to sticking.
        V tangent=SurfaceMap.Right(n);
        float armAlongNormal=V.Dot(arm,n);
        float along=V.Dot(incoming,tangent);
        float slip=along+yaw*armAlongNormal;
        float scrape=.12f*armAlongNormal/inertia;
        float friction=Friction*(1-.32f*wetness)*closing;
        float impulse=Math.Clamp(-slip/(1+armAlongNormal*scrape),-friction,friction);
        V outgoing=tangent*(along+impulse)+Math.Max(speed,bounce)*n;
        float turn=Math.Clamp(yaw*.56f+leverage*closing*.34f/inertia+impulse*scrape,-3.6f,3.6f);
        if(hit.Edge.Y>0)
        {
            // Only the horizontal projection arrests travel on a skim.
            float push=(closing+bounce)*hit.Edge.X;
            outgoing=incoming+n*push;
            turn=Math.Clamp(yaw+leverage*push*.34f/inertia,-3.6f,3.6f);
        }
        // Cap combined translational and rotational energy even when the
        // contact is driven primarily by yaw. Inertia here is I / mass.
        float before=incoming.LengthSquared()+inertia*yaw*yaw;
        float after=outgoing.LengthSquared()+inertia*turn*turn;
        if(after>before)
        {
            float scale=MathF.Sqrt(before/after);
            outgoing*=scale;
            turn*=scale;
        }
        float stroke=hit.IsJumpBar?Math.Min(2*JumpBar.HalfDepth,Stroke):Stroke;
        return new(hit.Point,n,hit.Material,incoming,outgoing,closing,stroke*fraction,corner,turn) { IncomingYaw=yaw };
    }
}
