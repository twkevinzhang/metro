namespace OpenCity.Sim;

/// <summary>Numbers that take the place of dice where things should come evenly: however many follow each other, they lie spread out over 0..1.</summary>
public static class Turns
{
    /// <summary>The place of number <paramref name="n"/>, 0 up to 1.</summary>
    public static double Of(long n) => Fraction(n * 0.7548776662466927);

    /// <summary>A second place that has nothing to do with <see cref="Of"/>, so that one does not give away the other.</summary>
    public static double Other(long n) => Fraction(n * 0.5698402909980532);

    /// <summary>A third one, apart from both.</summary>
    public static double Third(long n) => Fraction(n * 0.4142135623730951);

    /// <summary>Whether something that happens at this rate a day falls on this day; <paramref name="start"/> (0..1) is how far it was on day 0.</summary>
    public static bool Falls(double start, double rate, int day) => Fraction(start + rate * day) < rate;

    private static double Fraction(double x) => x - Math.Floor(x);
}
