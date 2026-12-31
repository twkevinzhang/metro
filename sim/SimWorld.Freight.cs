namespace OpenCity.Sim;

/// <summary>The firms' own lorries setting out; <see cref="FreightDesk"/> keeps track of them.</summary>
public sealed partial class SimWorld
{
    private readonly FreightDesk _freight;

    /// <summary>Loads that left town since midnight.</summary>
    public int ExportsToday { get => _freight.ExportsToday; internal set => _freight.ExportsToday = value; }

    internal int LorriesOut(int firm) => _freight.LorriesOut(firm);

    /// <summary>Lorries a firm has, and how many of them are out, on their way back or loading.</summary>
    public (int Busy, int All) FleetOf(Building firm)
    {
        var all = Tuning.Lorries(firm.Industry, firm.Level);
        return (all - Math.Min(all, _freight.FreeLorries(firm.Id)), all);
    }

    /// <summary>What factories carry to malls themselves, by the number of the lorry's round.</summary>
    private readonly Dictionary<int, (int Mall, int Seed, int Load)> _factoryLoads = [];

    /// <summary>Factories have no way out of town: their goods go to a park with room, else to a mall short of goods, else nowhere.</summary>
    private void SendFactoryFreight()
    {
        foreach (var b in Buildings)
        {
            if (b is not { Zone: ZoneType.Industrial, Industry: not IndustryKind.Logistics } || !IndustrySpecs.RunsLorries(b.Industry)) continue;
            _freight.Pack(b.Id);
            var state = b.FirmState;
            if (b.Abandoned || b.Occupants == 0)
            {
                state.Stranded = false;
                continue;
            }
            while (_freight.IsDue(b.Id))
            {
                // asked one after the other, each only if it comes to that: looking up a drive settles it until the next refresh
                var park = _freight.ParkFor(b.Id);
                var mall = park >= 0 ? null : ShortMallFor(b);
                state.Stranded = park < 0 && mall is null;
                if (state.Stranded) break;
                var unloads = mall is null ? default : UnloadsAt(mall);
                if (mall is not null && unloads.Lot != mall.Id) Buildings[unloads.Lot]!.ServiceState.LoadsToday++;
                var way = Traffic.Paths.Quickest(Doors.ForCars(b.Doors), mall is null ? Doors.ForCars(Buildings[park]!.Doors) : unloads.Doors);
                var dest = way.To.Cell;
                FreightDestinations.Add(dest);
                if (mall is not null) _factoryLoads[_freight.NextRound] = (mall.Id, mall.Seed, _restocking.Expect(mall.Id));
                _freight.Send(b.Id, dest, park, mall?.Id ?? -1, way.From.Cell);
            }
            // how much of the day its goods had nowhere to go is what the day is scored by
            state.FreightSteps++;
            if (state.Stranded) state.StrandedSteps++;
        }
    }

    /// <summary>The mall short of goods that a factory reaches soonest, null when there is none.</summary>
    private Building? ShortMallFor(Building factory)
    {
        var best = float.PositiveInfinity;
        Building? found = null;
        foreach (var m in Buildings)
        {
            if (m is not { IsMall: true } || !_restocking.IsDue(m.Id)) continue;
            var time = Traffic.Paths.Seconds(Doors.ForCars(factory.Doors), UnloadsAt(m).Doors);
            if (time >= best) continue;
            (best, found) = (time, m);
        }
        return found;
    }

    /// <summary>Only the parks trade with the world outside.</summary>
    private void SendParkFreight()
    {
        // a park keeps a load back for the malls, who would otherwise find it empty and send for one from outside
        var keep = Buildings.Any(m => m is { IsMall: true } && ShopRules.IsOpen(View, m.Id)) ? FirmSpecs.LoadsKeptForMalls : 0;
        var forTonight = KeepsForMarket;
        foreach (var b in Buildings)
        {
            if (b is not { Industry: IndustryKind.Logistics }) continue;
            while (_freight.IsDue(b.Id, forTonight ? Math.Max(keep, (int)(b.Level * FirmSpecs.LoadsPerLevel * MarketSpecs.KeptShare)) : keep))
            {
                var doors = Doors.ForCars(b.Doors);
                var (dest, door, station) = WayOutOfTown(doors, b.Id);
                if (dest < 0) break;
                FreightDestinations.Add(dest);
                if (station >= 0) Rail.Leaves(new TripOwner(TripPurpose.Freight, _freight.NextRound).Number, inbound: false);
                _freight.Send(b.Id, dest, door: door, station: station);
            }
        }
    }

    private void OnLorryArrive(int id, bool failed, float travel, int at)
    {
        if (_factoryLoads.Remove(id, out var load) && Buildings.ElementAtOrDefault(load.Mall)?.Seed == load.Seed) Unloaded(load.Mall, at, failed, lost =>
        {
            if (Buildings.ElementAtOrDefault(load.Mall)?.Seed == load.Seed) _restocking.Receive(load.Mall, load.Load, lost);
        });
        _freight.Arrived(id, failed, travel);
    }

    private static void NoteFreightSent(Building firm, float free) => FreightDesk.NoteSent(firm.FirmState, free);

    private static void NoteFreightDone(Building firm, bool failed, float travel) => FreightDesk.NoteDone(firm.FirmState, failed, travel);

    /// <summary>For tests: where each of this step's freight lorries was sent.</summary>
    internal List<int> FreightDestinations { get; } = [];
}
