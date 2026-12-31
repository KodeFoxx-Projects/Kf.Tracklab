#if WITH_DEV_AUTOMATION_TESTS
#include "Misc/AutomationTest.h"
#include "RaceDynamics.h"

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FTrackLabTruckFloor, "TrackLab.Driving.TruckUnderbody",
    EAutomationTestFlags_ApplicationContextMask | EAutomationTestFlags::ProductFilter)

bool FTrackLabTruckFloor::RunTest(const FString&)
{
    using namespace TrackLab;
    for (auto Body : {ETruckBody::Ironvale,ETruckBody::Kessel,ETruckBody::Boreal})
    for (int Side=0; Side<2; ++Side)
    {
        FRaceDynamics A;
        A.Reset(ERaceModel::Ironvale,0.,0.,0.,Body);
        auto& Rear=A.Wheels[Side+2];
        const double Original=Rear.Ground.LocalX;
        A.Advance(.1,{});
        TestTrue(TEXT("Support geometry cannot raise an intact truck"),FMath::Abs(A.HeaveM)<1.e-7 && !Rear.Ground.LoadN);
        Rear.bWheelReleased=true;
        if (Body==ETruckBody::Kessel) A.Wheels[Side].bWheelReleased=true;
        for (int I=0; I<10; ++I) A.Advance(.2,{});
        const auto& G=Rear.Ground;
        const double X=Body==ETruckBody::Ironvale ? -3.0605 : Body==ETruckBody::Kessel ? -1.154 : -2.6022;
        const double CP=std::cos(A.PitchRad);
        const double Height=A.HeaveM+G.LocalX*std::sin(A.PitchRad)-G.LocalY*std::sin(A.RollRad)*CP
                           +G.ClearanceM*std::cos(A.RollRad)*CP;
        TestTrue(TEXT("Rear beam, sill or diffuser supports the correct side"),
            G.LoadN>0. && FMath::Abs(G.LocalX-X)<.001 && (G.LocalY>0.)==(Side==1) && FMath::Abs(Height)<.001);
        A.Repair();
        TestEqual(TEXT("Repair restores the original support"),G.LocalX,Original);
    }
    return !HasAnyErrors();
}
#endif
