#if WITH_DEV_AUTOMATION_TESTS
#include "Misc/AutomationTest.h"
#include "RangeSurface.h"

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FTrackLabRangeContact, "TrackLab.Driving.RangeContact",
    EAutomationTestFlags_ApplicationContextMask | EAutomationTestFlags::ProductFilter)

bool FTrackLabRangeContact::RunTest(const FString&)
{
    using namespace TrackLab;
    for (int I=0; I<2; ++I)
    {
        const double Side = I==0 ? -1. : 1.;
        FRaceDynamics A;
        A.Reset(ERaceModel::GT,0.,Side*8.55);
        A.SetSpeed(10.);
        A.Advance(A.StepSeconds,{},nullptr,0,RangeSurface::Contacts());
        TestTrue(TEXT("One side rides the kerb"), A.Wheels[I].Surface==ERaceSurface::Kerb &&
                 A.Wheels[I].KerbHeightM==.043 && A.Wheels[1-I].Surface==ERaceSurface::Asphalt);
        A.Reset(ERaceModel::GT,40.,Side*8.55);
        A.SetSpeed(10.);
        A.Advance(.1,{},nullptr,0,RangeSurface::Contacts());
        const auto& Outer = A.Wheels[I];
        TestTrue(TEXT("Grass beyond the last block changes grip"), Outer.Surface==ERaceSurface::Grass &&
                 Outer.KerbHeightM==-.02 && Outer.Pickup.Grass>0. &&
                 Outer.GripN*A.Wheels[1-I].LoadN<A.Wheels[1-I].GripN*Outer.LoadN);
        A.Reset(ERaceModel::GT,-62.);
        RangeSurface::Contacts()(A);
        TestTrue(TEXT("Reset restores clean, level asphalt"), Outer.Surface==ERaceSurface::Asphalt &&
                 Outer.KerbHeightM==0. && Outer.RideM==0. && Outer.Pickup.Total()==0.f);
    }
    return !HasAnyErrors();
}
#endif
