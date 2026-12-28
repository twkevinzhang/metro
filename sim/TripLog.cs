namespace OpenCity.Sim;

/// <summary>Somebody's trip to work. The ends are building numbers, <see cref="Residents.Outside"/> or <see cref="TripLog.Gone"/>.</summary>
/// <param name="Bad">It failed or took too long to count as having come.</param>
internal readonly record struct WorkTrip(int Resident, int Home, int Job, ShopMode Way, byte Hour, bool Bad);

/// <summary>A lorry's trip with goods, its ends given both as building numbers and as road cells.</summary>
internal readonly record struct Haul(int From, int To, int FromCell, int ToCell, float Free, float Took, byte Hour, bool Failed);

internal enum VisitEnd : byte { Served, Empty, Missed }

/// <summary>Somebody's trip to a mall.</summary>
internal readonly record struct Visit(int Resident, int Home, int Mall, ShopMode Way, byte Hour, VisitEnd End);

/// <summary>
/// How every trip to work, with goods and to the malls ended, under the hour it ended in. The city itself never asks: this is
/// for the player to look at. Trips to work are kept for the day, the others until the end of the next one.
/// </summary>
internal sealed class TripLog
{
    /// <summary>In place of a building that has been pulled down.</summary>
    public const int Gone = int.MinValue;

    /// <summary>The hour that trips are written down under. It is still the last one of the day while the day is settled, whatever the clock says by then.</summary>
    public byte Hour;

    public List<WorkTrip> Work { get; private set; } = [];
    public List<Haul> Hauls { get; private set; } = [];
    public List<Visit> Visits { get; private set; } = [];
    public List<Haul> HaulsYesterday { get; private set; } = [];
    public List<Visit> VisitsYesterday { get; private set; } = [];

    public void WentToWork(WentToWork e) => Work.Add(new(e.Resident, e.Home, e.Job, e.Way, Hour, e.Bad));

    public void Add(HaulEnded h) => Hauls.Add(new(h.From, h.To, h.FromCell, h.ToCell, h.Free, h.Took, Hour, h.Failed));

    public void Visited(int resident, int home, int mall, ShopMode way, VisitEnd end) => Visits.Add(new(resident, home, mall, way, Hour, end));

    public void DayEnds()
    {
        Hour = 0;
        Work.Clear();
        (Hauls, HaulsYesterday) = (HaulsYesterday, Hauls);
        (Visits, VisitsYesterday) = (VisitsYesterday, Visits);
        Hauls.Clear();
        Visits.Clear();
    }

    /// <summary>A building is pulled down: its number may go to another one.</summary>
    public void Forget(int id)
    {
        Forget(id, Work);
        Forget(id, Hauls);
        Forget(id, HaulsYesterday);
        Forget(id, Visits);
        Forget(id, VisitsYesterday);
    }

    public static void Forget(int id, List<WorkTrip> trips)
    {
        for (var i = 0; i < trips.Count; i++)
            if (trips[i] is var t && (t.Home == id || t.Job == id)) trips[i] = t with { Home = Of(id, t.Home), Job = Of(id, t.Job) };
    }

    public static void Forget(int id, List<Haul> trips)
    {
        for (var i = 0; i < trips.Count; i++)
            if (trips[i] is var t && (t.From == id || t.To == id)) trips[i] = t with { From = Of(id, t.From), To = Of(id, t.To) };
    }

    public static void Forget(int id, List<Visit> trips)
    {
        for (var i = 0; i < trips.Count; i++)
            if (trips[i] is var t && (t.Home == id || t.Mall == id)) trips[i] = t with { Home = Of(id, t.Home), Mall = Of(id, t.Mall) };
    }

    private static int Of(int id, int end) => end == id ? Gone : end;

    // ---- saves ----

    public byte[]? Capture()
    {
        if (Work.Count + Hauls.Count + Visits.Count + HaulsYesterday.Count + VisitsYesterday.Count == 0) return null;
        return Packed.Write(w =>
        {
            w.Write7BitEncodedInt(Work.Count);
            foreach (var t in Work)
            {
                w.Write7BitEncodedInt(t.Resident);
                WriteEnd(w, t.Home);
                WriteEnd(w, t.Job);
                // the third bit was taken before there were more than four ways
                w.Write((byte)((int)t.Way & 3 | (t.Bad ? 4 : 0) | ((int)t.Way & 4) << 1));
                w.Write(t.Hour);
            }
            foreach (var list in new[] { Hauls, HaulsYesterday })
            {
                w.Write7BitEncodedInt(list.Count);
                foreach (var t in list)
                {
                    WriteEnd(w, t.From);
                    WriteEnd(w, t.To);
                    WriteEnd(w, t.FromCell);
                    WriteEnd(w, t.ToCell);
                    w.Write((Half)t.Free);
                    w.Write((Half)t.Took);
                    w.Write((byte)(t.Hour | (t.Failed ? 32 : 0)));
                }
            }
            foreach (var list in new[] { Visits, VisitsYesterday })
            {
                w.Write7BitEncodedInt(list.Count);
                foreach (var t in list)
                {
                    w.Write7BitEncodedInt(t.Resident);
                    WriteEnd(w, t.Home);
                    WriteEnd(w, t.Mall);
                    w.Write((byte)((int)t.Way | (int)t.End << 2));
                    w.Write(t.Hour);
                }
            }
        });
    }

    public void Restore(byte[]? saved) => Packed.Read(saved, r =>
    {
        for (var n = r.Read7BitEncodedInt(); n > 0; n--)
        {
            var (who, home, job, how) = (r.Read7BitEncodedInt(), ReadEnd(r), ReadEnd(r), r.ReadByte());
            Work.Add(new(who, home, job, (ShopMode)(how & 3 | (how & 8) >> 1), r.ReadByte(), (how & 4) != 0));
        }
        foreach (var list in new[] { Hauls, HaulsYesterday })
            for (var n = r.Read7BitEncodedInt(); n > 0; n--)
            {
                var (from, to, fromCell, toCell) = (ReadEnd(r), ReadEnd(r), ReadEnd(r), ReadEnd(r));
                var (free, took, hour) = ((float)r.ReadHalf(), (float)r.ReadHalf(), r.ReadByte());
                list.Add(new(from, to, fromCell, toCell, free, took, (byte)(hour & 31), (hour & 32) != 0));
            }
        foreach (var list in new[] { Visits, VisitsYesterday })
            for (var n = r.Read7BitEncodedInt(); n > 0; n--)
            {
                var (who, home, mall, how) = (r.Read7BitEncodedInt(), ReadEnd(r), ReadEnd(r), r.ReadByte());
                list.Add(new(who, home, mall, (ShopMode)(how & 3), r.ReadByte(), (VisitEnd)(how >> 2)));
            }
    });

    /// <summary>Building numbers and cells from 0; before them come nowhere, outside and gone.</summary>
    private static void WriteEnd(BinaryWriter w, int end) => w.Write7BitEncodedInt(end == Gone ? 0 : end + 3);

    private static int ReadEnd(BinaryReader r) => r.Read7BitEncodedInt() is > 0 and var n ? n - 3 : Gone;
}
