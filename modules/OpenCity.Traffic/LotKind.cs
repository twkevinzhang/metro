namespace OpenCity.Sim;

/// <summary>What a vehicle finds beside the road: buses drive into their depot, coaches into their terminal, and nowhere else, everybody else into whatever building there is.</summary>
public enum LotKind : byte { None, Building, BusDepot }
