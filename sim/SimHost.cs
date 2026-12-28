using System.Diagnostics;

namespace OpenCity.Sim;

/// <summary>Runs a SimWorld at fixed steps on a background thread; UI reads under the same lock.</summary>
public sealed class SimHost
{
    public const double MaxCatchUpSeconds = 0.25;

    private readonly object _lock = new();
    private readonly Queue<ISimCommand> _commands = new();
    private double _tickDebt;
    private Thread? _thread;
    private volatile bool _running;
    /// <summary>Longest the world is held at a stretch while time is being skipped.</summary>
    private const double SkipSliceMs = 12;
    /// <summary>The same at the two fast speeds, where the city is on show meanwhile. What does not fit is dropped: the clock runs slower, and never ahead of the city.</summary>
    private const double FastSliceMs = 8;
    /// <summary>The same at normal speed in a browser, where the city is worked out between two pictures and not beside them.</summary>
    private const double BrowserSliceMs = 20;

    /// <summary>
    /// Ticks a real second at each speed: at normal speed a game minute. The two fast ones estimate every journey instead of driving it
    /// (see <see cref="Estimates"/>), which is what lets a day go by in four minutes, and in half a minute.
    /// </summary>
    public static int TicksPerSecond(GameSpeed speed) => SimClock.TicksPerRealSecond * speed switch { GameSpeed.Normal => 1, GameSpeed.Fast => 6, GameSpeed.Fastest => 48, _ => 0 };

    /// <summary>Whether no vehicle is driven or shown at this speed: journeys take what the roads, junctions and queues make of them, so rush hours still jam.</summary>
    public static bool Estimates(GameSpeed speed) => speed >= GameSpeed.Fast;
    /// <summary>The end of a skip is driven for real, so that the city is found with its streets full: ten minutes.</summary>
    public const int ArrivalTicks = 10 * SimClock.TicksPerGameMinute;
    private long _skipFrom, _skipTo = -1;
    private int _readers;

    public SimHost(SimWorld world) => World = world;

    public SimWorld World { get; private set; }
    public GameSpeed Speed { get; set; } = GameSpeed.Normal;
    /// <summary>Last exception swallowed by the loop (the city keeps running).</summary>
    public Exception? LastError { get; private set; }
    public Action<Exception>? OnError { get; set; }

    /// <summary>How many orders have been given since the game began, whichever city they were for.</summary>
    public long Orders { get; private set; }

    public void Enqueue(ISimCommand c)
    {
        Orders++;
        lock (_commands) _commands.Enqueue(c);
    }

    public void ReadLocked(Action<SimWorld> read)
    {
        // while time is skipped the world is nearly always taken: let the loop know somebody is at the door
        Interlocked.Increment(ref _readers);
        try
        {
            lock (_lock) read(World);
        }
        finally
        {
            Interlocked.Decrement(ref _readers);
        }
    }

    /// <summary>How far a skip has come, 0..1; null when time runs as usual.</summary>
    public float? SkipProgress { get; private set; }

    /// <summary>Jumps to a tick ahead, whatever the speed, and then goes on as before. See <see cref="SimWorld.BeginLeap"/>.</summary>
    public void SkipTo(long tick)
    {
        lock (_lock)
        {
            if (tick <= World.Clock.Tick || World.Budget.Bankrupt) return;
            (_skipFrom, _skipTo) = (World.Clock.Tick, tick);
            SkipProgress = 0;
        }
    }

    /// <summary>Ends a skip at whatever moment it has reached.</summary>
    public void StopSkip()
    {
        lock (_lock)
        {
            SkipProgress = null;
            _tickDebt = 0;
            World.EndLeap();
        }
    }

    private int Skip()
    {
        var sw = Stopwatch.StartNew();
        var n = 0;
        try
        {
            while (World.Clock.Tick < _skipTo && !World.Budget.Bankrupt && sw.Elapsed.TotalMilliseconds < SkipSliceMs)
            {
                if (World.Clock.Tick >= _skipTo - ArrivalTicks) World.EndLeap();
                else World.BeginLeap();
                World.Step();
                n++;
            }
        }
        catch (Exception e)
        {
            Report(e);
            StopSkip();
            return n;
        }
        if (World.Clock.Tick >= _skipTo || World.Budget.Bankrupt) StopSkip();
        else SkipProgress = (World.Clock.Tick - _skipFrom) / (float)(_skipTo - _skipFrom);
        return n;
    }

    public void Replace(SimWorld world)
    {
        lock (_lock)
        {
            World = world;
            _tickDebt = 0;
            SkipProgress = null;
            lock (_commands) _commands.Clear();
        }
    }

    public int Pump(double realSeconds)
    {
        lock (_lock)
        {
            while (true)
            {
                ISimCommand? c;
                lock (_commands) c = _commands.Count > 0 ? _commands.Dequeue() : null;
                if (c is null) break;
                try { World.Obey(c); }
                catch (Exception e) { Report(e); }
            }

            if (SkipProgress is not null) return Skip();

            // whoever stops to look finds the cars back on the road, where they have got to
            var estimates = Estimates(Speed) && !World.Budget.Bankrupt;
            var reckoned = World.Leaping;
            if (estimates) World.BeginLeap();
            else World.EndLeap();
            if (Speed == GameSpeed.Paused || World.Budget.Bankrupt)
            {
                _tickDebt = 0;
                // a game minute more, in which the cars pull out on to the road again: a paused city is there to be looked at
                if (!reckoned || World.Budget.Bankrupt) return 0;
                try
                {
                    for (var i = 0; i < SimClock.TicksPerGameMinute; i++) World.Step();
                }
                catch (Exception e)
                {
                    Report(e);
                }
                return SimClock.TicksPerGameMinute;
            }

            _tickDebt += Math.Min(realSeconds, MaxCatchUpSeconds) * TicksPerSecond(Speed);
            var n = (int)Math.Floor(_tickDebt + 1e-9);
            _tickDebt -= n;
            var done = 0;
            try
            {
                var slice = OperatingSystem.IsBrowser() ? BrowserSliceMs : estimates ? FastSliceMs : double.PositiveInfinity;
                var sw = Stopwatch.StartNew();
                while (done < n && !World.Budget.Bankrupt && sw.Elapsed.TotalMilliseconds <= slice)
                {
                    World.Step();
                    done++;
                }
            }
            catch (Exception e)
            {
                Report(e);
            }
            return done;
        }
    }

    private void Report(Exception e)
    {
        LastError = e;
        OnError?.Invoke(e);
    }

    public void Start()
    {
        if (_running) return;
        _running = true;
        // a browser has no thread to spare: there the game calls Pump every frame
        if (OperatingSystem.IsBrowser()) return;
        _thread = new Thread(Loop) { IsBackground = true, Name = "opencity-sim" };
        _thread.Start();
    }

    public void Stop()
    {
        _running = false;
        _thread?.Join();
        _thread = null;
    }

    private void Loop()
    {
        var sw = Stopwatch.StartNew();
        var last = sw.Elapsed.TotalSeconds;
        while (_running)
        {
            var now = sw.Elapsed.TotalSeconds;
            Pump(now - last);
            last = now;
            if (SkipProgress is null) Thread.Sleep(8);
            else while (Volatile.Read(ref _readers) > 0 && _running) Thread.Yield();
        }
    }
}
