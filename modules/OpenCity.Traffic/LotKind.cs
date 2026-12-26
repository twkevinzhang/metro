namespace OpenCity.Sim;

/// <summary>What a vehicle finds beside the road: buses drive into their depot, coaches into their terminal, and nowhere else, those who park into the car park they have a space at, everybody else into whatever other building there is.</summary>
public enum LotKind : byte { None, Building, BusDepot, CarPark }
