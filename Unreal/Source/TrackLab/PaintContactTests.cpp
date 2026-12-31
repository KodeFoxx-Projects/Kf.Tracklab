#if WITH_DEV_AUTOMATION_TESTS
#include "Misc/AutomationTest.h"
#include "RaceDynamics.h"

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FTrackLabPaintContact, "TrackLab.Driving.PaintContact",
    EAutomationTestFlags_ApplicationContextMask | EAutomationTestFlags::ProductFilter)

bool FTrackLabPaintContact::RunTest(const FString&)
{
    using namespace TrackLab;
    constexpr double H=FRaceDynamics::StepSeconds;
    FRaceDynamics A,B;
    for (double Side : {-1.,1.}) for (double Speed : {-12.,12.})
    {
        A.Reset();
        A.SetSpeed(Speed);
        A.RightMps=Side*.65;
        const FRaceBarrier Rail{71,0.,Side*(A.Spec.HalfWidth+.18),80.,.18,0.,true};
        B=A;
        A.Advance(H,{},&Rail,1);
        const auto& R=A.Rubs[0];
        TestTrue(TEXT("A low-normal-speed slide marks paint without triggering crash damage"),
            A.RubCount>0 && A.Impacts.empty() && R.WorkJ>0. && R.BarrierId==71 && !R.bVehicle);
        TestTrue(TEXT("The rail runs backwards across a forward-moving car on either side"),
            R.DirX*Speed<0. && R.OutY*Side>.99 && R.LocalY*Side>1. && R.HalfSpanM>2.);
        B.RightMps*=-1.;
        B.Advance(H,{},&Rail,1);
        A.Advance(.5*H,{});
        TestTrue(TEXT("Separating or unstepped bodies cannot repeat the stroke"),!A.RubCount && !B.RubCount);
    }

    A.Reset();
    B.Reset(ERaceModel::FunCup);
    B.Y=A.Spec.HalfWidth+B.Spec.HalfWidth;
    A.SetSpeed(14.);
    B.SetSpeed(5.);
    A.RightMps=.7;
    FRaceDynamics::AdvancePair(H,A,{},B,{});
    TestTrue(TEXT("Adjacent cars see opposite relative motion"),
        A.RubCount>0 && B.RubCount>0 && A.Rubs[0].bVehicle && B.Rubs[0].bVehicle &&
        A.Rubs[0].DirX<-.99 && B.Rubs[0].DirX>.99);
    double WorkA=0., WorkB=0.;
    for (int I=0; I<A.RubCount; ++I) WorkA+=A.Rubs[I].WorkJ;
    for (int I=0; I<B.RubCount; ++I) WorkB+=B.Rubs[I].WorkJ;
    TestEqual(TEXT("One friction budget is shared by inverse mass"),WorkA*A.Spec.MassKg,WorkB*B.Spec.MassKg,1.e-6);
    A.Repair();
    TestEqual(TEXT("Repair clears pending marks"),A.RubCount,0);
    return !HasAnyErrors();
}
#endif
