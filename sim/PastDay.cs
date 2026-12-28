using System.Numerics;

namespace OpenCity.Sim;

/// <summary>What the map of one building can show.</summary>
public enum TripView : byte { Commute, Freight, Customers }

/// <summary>The ways of a building's people, goods or customers over a day.</summary>
/// <param name="Ends">The cells of the buildings at the other end.</param>
/// <param name="ByMode">How many went which way, by <see cref="ShopMode"/>; those no way was found for are left out.</param>
public sealed record TripWays(CommuteStretch[] Stretches, int[] Ends, int[] ByMode)
{
    public static readonly TripWays None = new([], [], new int[ShopModes.ToWork]);
}

/// <summary>How the trips to and from one building ended over a day.</summary>
public sealed class BuildingTrips
{
    /// <summary>Trips to work: those that counted, and those that failed or took too long.</summary>
    public int Arrived, Late;
    public int Delivered, Undelivered;
    /// <summary>How much longer than on empty streets the lorries took; 0 when none came or went.</summary>
    public float HaulRatio;
    /// <summary>Customers of a mall: those who bought something, those who found nothing to buy, and those who never got there.</summary>
    public int Served, LeftEmpty, Missed;
    /// <summary>How many of all these customers are from outside the map.</summary>
    public int Outside;

    /// <summary>By <see cref="TripView"/>.</summary>
    internal readonly TripWays[] Laid = [TripWays.None, TripWays.None, TripWays.None];

    public TripWays Ways(TripView view) => Laid[(int)view];
}

/// <summary>A day on which whoever is in a building would rather have moved, or on which a mall had too few customers.</summary>
public sealed class PastDay
{
    /// <summary>The number of the day, the first one being 0.</summary>
    public int Day;
    public ExitReason Why;
    public bool Powered, Watered;
    /// <summary>Workplaces: how many should have come. Homes: how many went to work or tried to.</summary>
    public int Due;
    public float Attendance, Commute, FreightRatio;
    /// <summary>For how much of the day, 0..1, a factory's goods had nowhere to go.</summary>
    public float Stranded;
    /// <summary>Malls: customers it takes a day.</summary>
    public int Needed;
    public BuildingTrips Trips { get; private set; } = new();

    /// <summary>Those who should have come and never left, or were still on the way when the day ended.</summary>
    public int NeverLeft => Math.Max(0, Due - Trips.Arrived - Trips.Late);

    /// <summary>The trips whose ways are still to be laid; null once they are.</summary>
    internal TripSet? Pending;

    // ---- saves ----

    internal static byte[]? Capture(List<PastDay> days) => days.Count == 0 ? null : Packed.Write(w =>
    {
        w.Write((byte)days.Count);
        foreach (var d in days)
        {
            w.Write7BitEncodedInt(d.Day);
            w.Write((byte)d.Why);
            w.Write((byte)((d.Powered ? 1 : 0) | (d.Watered ? 2 : 0)));
            var t = d.Trips;
            foreach (var n in new[] { d.Due, d.Needed, t.Arrived, t.Late, t.Delivered, t.Undelivered, t.Served, t.LeftEmpty, t.Missed }) w.Write7BitEncodedInt(n);
            foreach (var f in new[] { d.Attendance, d.Commute, d.FreightRatio, d.Stranded, t.HaulRatio }) w.Write(f);
            foreach (var ways in t.Laid)
            {
                w.Write7BitEncodedInt(ways.Ends.Length);
                foreach (var c in ways.Ends) w.Write((ushort)c);
                foreach (var n in ways.ByMode.Take((int)ShopMode.ParkRide)) w.Write7BitEncodedInt(n);
                w.Write7BitEncodedInt(ways.Stretches.Length);
                foreach (var s in ways.Stretches)
                {
                    w.Write((byte)s.Mode);
                    w.Write7BitEncodedInt(s.People);
                    w.Write((byte)MathF.Round(s.Jam * Strokes.JamSteps));
                    foreach (var p in new[] { s.A, s.B })
                    {
                        w.Write((short)MathF.Round(p.X * 2));
                        w.Write((short)MathF.Round(p.Z * 2));
                        w.Write((byte)MathF.Round(p.Y * 4));
                    }
                }
            }
        }
        // came later than the rest
        foreach (var d in days) w.Write7BitEncodedInt(d.Trips.Outside);
        foreach (var d in days) w.Write7BitEncodedInt(d.Trips.Laid[(int)TripView.Commute].ByMode[(int)ShopMode.ParkRide]);
    });

    internal static void Restore(byte[]? saved, List<PastDay> into) => Packed.Read(saved, r =>
    {
        for (var n = r.ReadByte(); n > 0; n--)
        {
            var d = new PastDay { Day = r.Read7BitEncodedInt(), Why = (ExitReason)r.ReadByte() };
            var supplied = r.ReadByte();
            (d.Powered, d.Watered) = ((supplied & 1) != 0, (supplied & 2) != 0);
            var t = d.Trips;
            (d.Due, d.Needed) = (r.Read7BitEncodedInt(), r.Read7BitEncodedInt());
            (t.Arrived, t.Late, t.Delivered, t.Undelivered) = (r.Read7BitEncodedInt(), r.Read7BitEncodedInt(), r.Read7BitEncodedInt(), r.Read7BitEncodedInt());
            (t.Served, t.LeftEmpty, t.Missed) = (r.Read7BitEncodedInt(), r.Read7BitEncodedInt(), r.Read7BitEncodedInt());
            (d.Attendance, d.Commute, d.FreightRatio, d.Stranded, t.HaulRatio) = (r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            for (var v = 0; v < t.Laid.Length; v++)
            {
                var ends = new int[r.Read7BitEncodedInt()];
                for (var i = 0; i < ends.Length; i++) ends[i] = r.ReadUInt16();
                int[] by = [r.Read7BitEncodedInt(), r.Read7BitEncodedInt(), r.Read7BitEncodedInt(), r.Read7BitEncodedInt(), 0];
                var stretches = new CommuteStretch[r.Read7BitEncodedInt()];
                for (var i = 0; i < stretches.Length; i++)
                {
                    var (mode, people, jam) = ((ShopMode)r.ReadByte(), r.Read7BitEncodedInt(), r.ReadByte() / Strokes.JamSteps);
                    stretches[i] = new(mode, Place(r), Place(r), people, jam);
                }
                t.Laid[v] = new(stretches, ends, by);
            }
            into.Add(d);
        }
        try
        {
            foreach (var d in into) d.Trips.Outside = r.Read7BitEncodedInt();
            foreach (var d in into) d.Trips.Laid[(int)TripView.Commute].ByMode[(int)ShopMode.ParkRide] = r.Read7BitEncodedInt();
        }
        catch (EndOfStreamException)
        {
            // from before anybody came from outside, or parked and rode
        }

        static Vector3 Place(BinaryReader r)
        {
            var (x, z, y) = (r.ReadInt16(), r.ReadInt16(), r.ReadByte());
            return new(x / 2f, y / 4f, z / 2f);
        }
    });
}

/// <summary>Trips of one building, and the traffic they met.</summary>
internal sealed record TripSet(JamDay Jams, List<WorkTrip> Work, List<Haul> Hauls, List<Visit> Visits)
{
    public TripSet(JamDay jams) : this(jams, [], [], []) { }

    /// <summary>A building is pulled down: its number may go to another one.</summary>
    public void Forget(int id)
    {
        TripLog.Forget(id, Work);
        TripLog.Forget(id, Hauls);
        TripLog.Forget(id, Visits);
    }
}

/// <summary>Makes a drawing of many short stretches into one of few long ones.</summary>
internal static class Strokes
{
    /// <summary>Jams are told apart in so many steps: more would only keep stretches from joining.</summary>
    public const float JamSteps = 10;

    /// <summary>Joins stretches that follow on from each other in a straight line along the grid, with as many people and as bad a jam.</summary>
    public static CommuteStretch[] Join(IEnumerable<CommuteStretch> stretches)
    {
        var done = new List<CommuteStretch>();
        var lines = new Dictionary<(ShopMode, int People, int Jam, bool AlongX, int Line, int Height), List<(int From, int To)>>();
        foreach (var s in stretches)
        {
            var jam = (int)MathF.Round(s.Jam * JamSteps);
            var (ax, az, bx, bz) = (Half(s.A.X), Half(s.A.Z), Half(s.B.X), Half(s.B.Z));
            if (ax != bx && az != bz || s.A.Y != s.B.Y)
            {
                done.Add(s with { Jam = jam / JamSteps });
                continue;
            }
            var alongX = az == bz;
            var key = (s.Mode, s.People, jam, alongX, alongX ? az : ax, (int)MathF.Round(s.A.Y * 4));
            if (!lines.TryGetValue(key, out var parts)) lines[key] = parts = [];
            var (from, to) = alongX ? (ax, bx) : (az, bz);
            parts.Add((Math.Min(from, to), Math.Max(from, to)));
        }
        foreach (var ((mode, people, jam, alongX, line, height), parts) in lines)
        {
            parts.Sort();
            var (from, to) = parts[0];
            foreach (var p in parts.Skip(1))
            {
                if (p.From > to)
                {
                    Put(from, to);
                    from = p.From;
                }
                to = Math.Max(to, p.To);
            }
            Put(from, to);

            void Put(int a, int b) => done.Add(new(mode, At(a), At(b), people, jam / JamSteps));
            Vector3 At(int along) => alongX ? new(along / 2f, height / 4f, line / 2f) : new(line / 2f, height / 4f, along / 2f);
        }
        return [.. done];
    }

    private static int Half(float metres) => (int)MathF.Round(metres * 2);
}
