namespace OpenCity.Sim;

public static class VehicleKinds
{
    public const byte Car = 0, Commuter = 1, Truck = 2, Garbage = 3, Bus = 4, Police = 5, Visitor = 6, FireEngine = 7, Ambulance = 8;

    /// <summary>Those that may drive on walkways.</summary>
    public static bool OnDuty(byte kind) => kind is Police or FireEngine or Ambulance;

    /// <summary>The doors of a building that a kind of vehicle picks from.</summary>
    public static Doorway[] DoorsFor(byte kind, Doorway[] doors) => OnDuty(kind) ? Doors.ForDuty(doors) : Doors.ForCars(doors);
}
