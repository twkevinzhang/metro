namespace OpenCity.Sim;

public enum ResidentState : byte { Home, ToWork, Work, ToHome, ToShop, Shop, FromShop, ToPark, Park, FromPark }

/// <summary>Struct-of-arrays store. Home/Job: building id, or <see cref="Outside"/> for off-map, or -1 for none.</summary>
public sealed class Residents
{
    public const int Outside = -2;
    public const int None = -1;

    public int[] Home = [], Job = [], ShopAt = [];
    /// <summary>The park somebody is on an outing to, or <see cref="None"/>.</summary>
    public int[] ParkAt = [];
    /// <summary>Got to a mall or a park today.</summary>
    public bool[] OutToday = [];
    public short[] WorkMinute = [], HomeMinute = [];
    public ResidentState[] State = [];
    public byte[] FailDays = [], UnemployedDays = [];
    public float[] LastCommute = [];
    /// <summary>Has just come home from work on a day to look around for another job. Not saved.</summary>
    public bool[] LooksAround = [];
    /// <summary>Game minutes the last drive to or from work took, fading while the person rides instead (0 = never drove this way).</summary>
    public float[] LastDrive = [];
    /// <summary>Set out on the current trip by car.</summary>
    public bool[] Drives = [];
    /// <summary>How the current or last trip was made.</summary>
    public ShopMode[] Ride = [];
    /// <summary>How they last got to the work they have now, or null when they have not yet, as far as is known. Not saved.</summary>
    public ShopMode?[] WorkRide = [];
    public bool[] Alive = [];
    /// <summary>Bumped each time a slot is reused; trip tokens carry it.</summary>
    public short[] Generation = [];
    private const int IndexBits = 21;
    private const int IndexMask = (1 << IndexBits) - 1;
    /// <summary>~55% of residents hold or seek jobs; the rest (kids, retirees) stay local.</summary>
    public bool[] Worker = [];
    /// <summary>The last stage of school somebody has finished.</summary>
    public Schooling[] Schooled = [];
    /// <summary>Days done of the next stage; kept while somebody has no seat.</summary>
    public byte[] StudyDays = [];
    /// <summary>Holds a seat at the next stage.</summary>
    public bool[] Enrolled = [];
    /// <summary>The day somebody began to wait for a seat, or -1 for whoever does not wait.</summary>
    public int[] WaitingSince = [];
    private readonly Stack<int> _free = new();

    public int Capacity { get; private set; }
    public int AliveCount { get; private set; }

    public Residents() => Grow(1024);

    public int Add(int home, int job, short workMinute, short homeMinute, bool worker = true)
    {
        if (_free.Count == 0) Grow(Capacity * 2);
        var r = _free.Pop();
        Home[r] = home; Job[r] = job; ShopAt[r] = None; ParkAt[r] = None; OutToday[r] = false;
        WorkMinute[r] = workMinute; HomeMinute[r] = homeMinute;
        State[r] = ResidentState.Home;
        FailDays[r] = 0; UnemployedDays[r] = 0; LastCommute[r] = 0; LooksAround[r] = false; ForgetWay(r); Drives[r] = false;
        Alive[r] = true;
        Worker[r] = worker;
        Schooled[r] = Schooling.None; StudyDays[r] = 0; Enrolled[r] = false; WaitingSince[r] = -1;
        Generation[r] = (short)((Generation[r] + 1) & 0x3FF);
        AliveCount++;
        return r;
    }

    /// <summary>Another home or another job: what the way to work was like says nothing any more.</summary>
    internal void ForgetWay(int r) => (LastDrive[r], WorkRide[r]) = (0, null);

    /// <summary>About 30% of residents have no car: they ride transit whenever a sensible route exists.</summary>
    public static bool CarFree(int r) => ((uint)(r * -1640531535) >> 16) % 100 < CarFreePercent;
    public const int CarFreePercent = 30;

    /// <summary>Trip owner id: slot index plus generation, so arrivals for a departed resident are ignored.</summary>
    public int Token(int r) => r | Generation[r] << IndexBits;

    public bool TryResolve(int token, out int r)
    {
        r = token & IndexMask;
        return r < Capacity && Alive[r] && Generation[r] == token >> IndexBits;
    }

    public void Remove(int r)
    {
        if (!Alive[r]) return;
        Alive[r] = false;
        AliveCount--;
        _free.Push(r);
    }

    private void Grow(int cap)
    {
        var old = Capacity;
        Array.Resize(ref Home, cap); Array.Resize(ref Job, cap); Array.Resize(ref ShopAt, cap); Array.Resize(ref ParkAt, cap); Array.Resize(ref OutToday, cap);
        Array.Resize(ref WorkMinute, cap); Array.Resize(ref HomeMinute, cap); Array.Resize(ref State, cap);
        Array.Resize(ref FailDays, cap); Array.Resize(ref UnemployedDays, cap); Array.Resize(ref LastCommute, cap); Array.Resize(ref LooksAround, cap); Array.Resize(ref LastDrive, cap); Array.Resize(ref Drives, cap); Array.Resize(ref Ride, cap); Array.Resize(ref WorkRide, cap);
        Array.Resize(ref Alive, cap); Array.Resize(ref Worker, cap); Array.Resize(ref Generation, cap);
        Array.Resize(ref Schooled, cap); Array.Resize(ref StudyDays, cap); Array.Resize(ref Enrolled, cap); Array.Resize(ref WaitingSince, cap);
        for (var i = cap - 1; i >= old; i--) _free.Push(i);
        Capacity = cap;
    }
}
