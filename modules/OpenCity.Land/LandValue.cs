namespace OpenCity.Sim;

/// <summary>What land is worth, 0..1: what the building on it earns itself, plus what the surroundings do, up to a ceiling for homes without a shop.</summary>
public static class LandValue
{
    /// <summary>What everything around a cell adds to its value, or takes off it.</summary>
    /// <param name="places">Of parks, services, plants and dumps.</param>
    /// <param name="stations">Of metro stations.</param>
    public static float Lift(bool waterView, float places, float stations) => (waterView ? LandSpecs.WaterViewBonus : 0) + places + stations;

    /// <summary>What the land under a building would be worth with every shop it needs.</summary>
    public static float Merit(float own, float lift) => Math.Clamp(own + lift, LandSpecs.LowestBuiltValue, 1f);

    public static float Ceiling(ZoneType zone, bool shopNear) => zone == ZoneType.Residential && !shopNear ? LandSpecs.NoShopValue : 1;

    /// <summary>Values the land under a building afresh.</summary>
    public static void Revalue(LandState building, ZoneType zone, float lift, bool shopNear) =>
        building.LandValue = Math.Min(Merit(building.OwnValue, lift), Ceiling(zone, shopNear));

    /// <summary>What a cell is worth with or without a building on it: what the buildings around earn on average, plus what its own surroundings do for it.</summary>
    /// <param name="states">By building number; null where there is none.</param>
    /// <param name="buildingAt">Number of the building on each cell, or -1.</param>
    public static float At(int cell, ZoneType zone, float lift, bool shopNear, IBuildings buildings, IReadOnlyList<LandState?> states, int[] buildingAt)
    {
        var c = Grid.FromIndex(cell);
        const int radius = LandSpecs.ValueRadius;
        float sum = 0;
        var n = 0;
        for (var dy = -radius; dy <= radius; dy++)
        for (var dx = -radius + Math.Abs(dy); dx <= radius - Math.Abs(dy); dx++)
        {
            var o = new Int2(c.X + dx, c.Y + dy);
            if (!Grid.InBounds(o) || buildingAt[Grid.Index(o)] is var id && id < 0) continue;
            if (states[id] is not { Abandoned: false } s || buildings.Lot(id).Kind != BuildingKind.Zoned) continue;
            sum += s.OwnValue;
            n++;
        }
        return Math.Min(Math.Clamp((n > 0 ? sum / n : LandSpecs.BareValue) + lift, 0f, 1f), Ceiling(zone, shopNear));
    }

    /// <summary>What missing sewers and trash on the curb take off what a building earns itself.</summary>
    public static float ServicePenalty(bool sewered, bool trashPile) => (sewered ? 0 : LandSpecs.NoSewerPenalty) + (trashPile ? LandSpecs.TrashPenalty : 0);

    /// <summary>What a workplace earned itself by one day.</summary>
    /// <param name="servicePenalty">See <see cref="ServicePenalty"/>. It and the gap come off one after the other: added up first they would round differently.</param>
    /// <param name="serviceGap">What crime, fire risk and the like take off.</param>
    public static float EarnedAtWork(float attendance, float servicePenalty, float serviceGap) => attendance - servicePenalty - serviceGap;

    /// <summary>Lets a day count towards what a building has earned itself.</summary>
    /// <param name="earned">What that day alone made it worth; may lie beyond what land can be worth.</param>
    public static void CloseDay(LandState building, float earned) =>
        building.OwnValue = building.OwnValue * LandSpecs.DailyBlend + Math.Clamp(earned, LandSpecs.LowestBuiltValue, 1f) * LandSpecs.DailyBlend;

    /// <summary>The class of a land value, 1 to 3: the number of $ on the card.</summary>
    public static int Tier(float value) => value < LandSpecs.MiddleTier ? 1 : value < LandSpecs.UpperTier ? 2 : 3;
}
