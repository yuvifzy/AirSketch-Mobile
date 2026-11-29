using AirSketch.Sim.Core;

namespace AirSketch.Sim.Simulator
{
    public enum SimEventKind
    {
        NearMissHazard,
        NearMissDrone,
        BuildingCollision,
        NoFlyZone,
        DroneCollision,
        BatteryDepleted,
        Arrived
    }

    public readonly struct SimEvent
    {
        public readonly SimEventKind Kind;
        public readonly float Time;
        public readonly Vec2 Position;
        public readonly int DroneId;

        public SimEvent(SimEventKind kind, float time, Vec2 position, int droneId)
        {
            Kind = kind;
            Time = time;
            Position = position;
            DroneId = droneId;
        }
    }
}
