namespace AirSketch.Sim.Simulator
{
    public enum DroneStatus
    {
        Waiting,
        Flying,
        Arrived,
        Failed
    }

    public enum FailReason
    {
        None,
        BatteryDepleted,
        NoFlyZone,
        BuildingCollision,
        DroneCollision
    }
}
