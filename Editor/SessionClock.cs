namespace TrackLab;

public partial class Studio
{
    int sessionClockTicks;
    int SessionClockRate { get; set; }
    int SessionSeconds=>sessionClockTicks/SimulationHz;

    void StartSessionClock(int multiplier)
    {
        SessionClockRate=multiplier is 1 or 10 or 30 or 60?multiplier:0;
        sessionClockTicks=CircuitWorld.StartHour(race.TimeOfDay)*3600*SimulationHz;
        ApplySessionClock();
    }

    // Only completed live physics steps count. Keep the start preset intact
    // for the climate, timing and ghost keys even across laps and midnight.
    void AdvanceSessionClock(int steps)
    {
        if(SessionClockRate==0 || steps==0) return;
        int previous=SessionSeconds;
        sessionClockTicks=(sessionClockTicks+steps*SessionClockRate)%(86400*SimulationHz);
        if(previous!=SessionSeconds) ApplySessionClock();
    }

    void ApplySessionClock()=>
        world.SetClockHour(SessionSeconds/3600f,SessionClockRate!=0);
}
