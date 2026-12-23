namespace OpenCity.Sim;

/// <summary>The seats each stage of school has in the whole city, and the cells its schools reach. A university reaches everywhere once it has seats.</summary>
/// <param name="ElementaryNear">By cell.</param>
/// <param name="HighSchoolNear">By cell.</param>
public readonly record struct Schools(int ElementarySeats, int HighSchoolSeats, int UniversitySeats, bool[] ElementaryNear, bool[] HighSchoolNear)
{
    public int Seats(Schooling stage) => stage switch { Schooling.Elementary => ElementarySeats, Schooling.HighSchool => HighSchoolSeats, Schooling.University => UniversitySeats, _ => 0 };
}

/// <summary>One stage of school in the whole city.</summary>
/// <param name="Waiting">In reach of a school, without a seat.</param>
/// <param name="OutOfReach">Due for this stage, but no school of it reaches their home.</param>
public readonly record struct SchoolCount(int Seats, int Studying, int Waiting, int OutOfReach, int GraduatingTomorrow);

/// <summary>People go to school: a seat for as many days as the stage takes, and then the next stage.</summary>
public sealed partial class ResidentLife
{
    private static readonly Schooling[] Stages = [Schooling.Elementary, Schooling.HighSchool, Schooling.University];
    private readonly List<int> _pupils = [];

    /// <summary>The stage somebody is due for, or None for whoever is through with school or does not live here.</summary>
    private Schooling Due(int r) =>
        people.Alive[r] && people.Home[r] >= 0 && people.Schooled[r] < Schooling.University ? people.Schooled[r] + 1 : Schooling.None;

    private bool InReach(int r, Schooling stage, in Schools schools) => stage switch
    {
        Schooling.Elementary => schools.ElementaryNear[Grid.Index(buildings.Lot(people.Home[r]).Cell)],
        Schooling.HighSchool => schools.HighSchoolNear[Grid.Index(buildings.Lot(people.Home[r]).Cell)],
        Schooling.University => schools.UniversitySeats > 0,
        _ => false,
    };

    /// <summary>Midnight: whoever has done the days of a stage moves up, and the seats that are free go to those who have waited longest.</summary>
    /// <param name="day">Today's number; see <see cref="SimClock.Day"/>.</param>
    public void SchoolDay(int day, in Schools schools)
    {
        for (var r = 0; r < people.Capacity; r++)
        {
            if (!people.Enrolled[r]) continue;
            var stage = Due(r);
            if (stage == Schooling.None || !InReach(r, stage, schools))
            {
                // gone, or the school is: the days done are kept for when there is one again
                people.Enrolled[r] = false;
                people.WaitingSince[r] = -1;
            }
            else if (++people.StudyDays[r] >= ResidentSpecs.StudyDays(stage))
            {
                people.Schooled[r] = stage;
                people.StudyDays[r] = 0;
                people.Enrolled[r] = false;
                people.WaitingSince[r] = -1;
            }
        }
        foreach (var stage in Stages) Enrol(stage, day, schools);
    }

    private void Enrol(Schooling stage, int day, in Schools schools)
    {
        var seats = schools.Seats(stage);
        _pupils.Clear();
        for (var r = 0; r < people.Capacity; r++)
            if (people.Enrolled[r] && Due(r) == stage) _pupils.Add(r);
        if (_pupils.Count > seats)
        {
            // seats were lost: the latest to come stop first
            _pupils.Sort((a, b) => people.StudyDays[a] != people.StudyDays[b] ? people.StudyDays[a].CompareTo(people.StudyDays[b]) : b.CompareTo(a));
            for (var i = 0; i < _pupils.Count - seats; i++)
            {
                people.Enrolled[_pupils[i]] = false;
                people.WaitingSince[_pupils[i]] = day;
            }
        }
        var free = seats - _pupils.Count;
        _pupils.Clear();
        for (var r = 0; r < people.Capacity; r++)
        {
            if (people.Enrolled[r] || Due(r) != stage) continue;
            if (!InReach(r, stage, schools)) people.WaitingSince[r] = -1;
            else
            {
                if (people.WaitingSince[r] < 0) people.WaitingSince[r] = day;
                _pupils.Add(r);
            }
        }
        if (free <= 0) return;
        _pupils.Sort((a, b) => people.WaitingSince[a] != people.WaitingSince[b] ? people.WaitingSince[a].CompareTo(people.WaitingSince[b]) : a.CompareTo(b));
        for (var i = 0; i < _pupils.Count && i < free; i++) people.Enrolled[_pupils[i]] = true;
    }

    /// <summary>A stage as it stands this moment, whatever has changed since midnight.</summary>
    public SchoolCount CountSchool(Schooling stage, in Schools schools)
    {
        int studying = 0, waiting = 0, outOfReach = 0, tomorrow = 0;
        for (var r = 0; r < people.Capacity; r++)
        {
            if (Due(r) != stage) continue;
            if (people.Enrolled[r])
            {
                studying++;
                if (people.StudyDays[r] + 1 >= ResidentSpecs.StudyDays(stage)) tomorrow++;
            }
            else if (InReach(r, stage, schools)) waiting++;
            else outOfReach++;
        }
        return new(schools.Seats(stage), studying, waiting, outOfReach, tomorrow);
    }

    /// <summary>By building number: how schooled those who live in a home are on average, 0..1.</summary>
    public void HomeSchooling(ref float[] byBuilding)
    {
        if (byBuilding.Length < buildings.Count) byBuilding = new float[buildings.Count];
        Array.Clear(byBuilding);
        for (var r = 0; r < people.Capacity; r++)
            if (people.Alive[r] && people.Home[r] >= 0) byBuilding[people.Home[r]] += ResidentSpecs.SchoolingValue(people.Schooled[r]);
        for (var id = 0; id < buildings.Count; id++)
            if (byBuilding[id] > 0) byBuilding[id] /= staff[id]!.Occupants;
    }

    /// <summary>Gives somebody this schooling outright; they start the next stage from its first day.</summary>
    public void Grant(int r, Schooling level)
    {
        people.Schooled[r] = level;
        people.StudyDays[r] = 0;
        people.Enrolled[r] = false;
        people.WaitingSince[r] = -1;
    }
}
