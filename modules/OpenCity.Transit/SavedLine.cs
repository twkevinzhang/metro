namespace OpenCity.Sim;

/// <summary>A bus or metro line as a save keeps it: its stops, or the ids of its stations, and how many vehicles it runs. Those and their passengers are not saved.</summary>
public readonly record struct SavedLine(int[] Stops, bool Loop, int Vehicles, int Color);

/// <summary>What a day brought in and cost.</summary>
public readonly record struct TransitDay(long Income, long Expense);
