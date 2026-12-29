using System;
using V = System.Numerics.Vector2;

namespace TrackLab;

/// <summary>Fraction of the four corners touching each material, plus rubber scrub demand.</summary>
public readonly record struct TyreContact(float Kerb, float Grass, float Gravel, float Scrub, float Speed)
{
    // HalfWidth reaches the outside shoulder, not the tyre centre. The
    // inside pair can straddle the paint even with the chassis over the
    // kerb. Project each shoulder independently through turns and yaw.
    internal static bool WithinLimits(Layout layout, Vehicle car, float halfWidth, Contact road,
        V position, V forward, ReadOnlySpan<WheelDamage> wheels=default)
    {
        float boundary = SurfaceMap.TrackEdge(road.HalfWidth(halfWidth))-SurfaceMap.Inset(layout,road);
        float offset = Math.Abs(road.Offset);
        float reach = car.TyreReach;
        if (wheels.IsEmpty && offset <= boundary - reach) return true;
        if (offset > boundary + reach) return false;
        V axle = forward * (car.Wheelbase * .5f);
        V shoulder = SurfaceMap.Right(forward) * car.HalfWidth;
        for (int i = 0; i < 4; i++)
        {
            if (!wheels.IsEmpty && wheels[i] != WheelDamage.Intact) continue;
            V point = position + (i < 2 ? axle : -axle) + ((i & 1) == 0 ? -shoulder : shoulder);
            var wheel=SurfaceMap.Project(layout.Road, point, road.Index);
            if (Math.Abs(wheel.Offset) <= SurfaceMap.TrackEdge(wheel.HalfWidth(halfWidth))-SurfaceMap.Inset(layout,wheel)) return true;
        }
        return false;
    }

    // One video frame can cover many physics steps at 8x. Do not lose brief impacts.
    public TyreContact Peak(TyreContact other) => new(Math.Max(Kerb,other.Kerb),
        Math.Max(Grass,other.Grass),Math.Max(Gravel,other.Gravel),
        Math.Max(Scrub,other.Scrub),Math.Max(Speed,other.Speed));

    internal static TyreContact Sample(SurfaceMap map, Layout layout, Vehicle car, float halfWidth,
        Contact road, V position, V forward, float speed, float scrub, ReadOnlySpan<WheelDamage> wheels=default)
    {
        float kerb=0, grass=0, gravel=0, rubber=1;
        // Don't run four projections in the middle of a wide straight.
        bool nearEdge=Math.Abs(road.Offset) >= road.HalfWidth(halfWidth) - SurfaceMap.Inset(layout,road) - car.Wheelbase*.5f - car.HalfWidth;
        if (nearEdge || !wheels.IsEmpty)
        {
            V axle=forward*(car.Wheelbase*.5f);
            V shoulder=SurfaceMap.Right(forward)*car.HalfWidth;
            for (int i=0;i<4;i++)
            {
                // FL, FR, RL, RR. A bare rim can still hit a ridge or kick up
                // gravel. Only intact rubber on pavement makes a scrub sound.
                var wheel=wheels.IsEmpty?WheelDamage.Intact:wheels[i];
                if (wheel!=WheelDamage.Intact) rubber-=.25f;
                if (!nearEdge || wheel is WheelDamage.Detached or WheelDamage.Hanging) continue;
                var point=position+(i<2?axle:-axle)+((i&1)==0?-shoulder:shoulder);
                var contact=SurfaceMap.Project(layout.Road,point,road.Index);
                if (Math.Abs(contact.Offset)<=contact.HalfWidth(halfWidth)-SurfaceMap.Inset(layout,contact)) continue;
                var surface=map.At(contact,map.PitContact(point));
                if (wheel==WheelDamage.Intact && surface is Surface.Grass or Surface.Gravel) rubber-=.25f;
                switch (surface)
                {
                    case Surface.Kerb: kerb+=.25f; break;
                    case Surface.Grass: grass+=.25f; break;
                    case Surface.Gravel: gravel+=.25f; break;
                }
            }
        }
        return new(kerb,grass,gravel,scrub*rubber,speed);
    }
}

public sealed partial class HotLap
{
    private float TreadScrub => Slip*(.3f+.7f*Slip);

    public TyreContact Tyres
    {
        get
        {
            float scrub=Speed<3?0:PatchScrub();
            return TyreContact.Sample(_map,_layout,_car,_halfWidth,_road,Position,Forward,Speed,scrub,
                HasTornTyre || HasLostWheel || HasHangingWheel ? _wheels : default);
        }
    }
}
