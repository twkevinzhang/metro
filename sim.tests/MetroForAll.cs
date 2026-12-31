using System.Runtime.CompilerServices;

namespace OpenCity.Sim.Tests;

internal static class MetroForAll
{
    /// <summary>Tests of the metro build it straight away; <see cref="City.LastStageTests"/> has those of the choice that opens it.</summary>
    [ModuleInitializer]
    internal static void Open() => SimWorld.MetroFromTheStart = true;
}
