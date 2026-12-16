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
    /// <summary>The end of a skip is driven for real, so that the city is found with its streets full: ten minutes.</summary>
    public const int ArrivalTicks = 10 * SimClock.TicksPerGameMinute;
    private long _skipFrom, _skipTo = -1;
    private int _readers;

    public SimHost(SimWorld world) => World = world;

    public SimWorld World { get; private set; }
    public GameSpeed Speed { get; set; } = GameSpeed.Normal;
    /// <summary>Measured ms spent per real second simulating (load indicator).</summary>
    public double LastPumpMs { get; private set; }
    /// <summary>Last exception swallowed by the loop (the city keeps running).</summary>
    public Exception? LastError { get; private set; }
    public Action<Exception>? OnError { get; set; }

    public void Enqueue(ISimCommand c)
    {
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
                try { c.Apply(World); }
                catch (Exception e) { Report(e); }
            }

            if (SkipProgress is not null) return Skip();

            if (Speed == GameSpeed.Paused || World.Budget.Bankrupt)
            {
                _tickDebt = 0;
                return 0;
            }

            _tickDebt += Math.Min(realSeconds, MaxCatchUpSeconds) * SimClock.TicksPerRealSecond * (int)Speed;
            var n = (int)Math.Floor(_tickDebt + 1e-9);
            _tickDebt -= n;
            try
            {
                for (var i = 0; i < n; i++) World.Step();
            }
            catch (Exception e)
            {
                Report(e);
            }
            return n;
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
            var t0 = sw.Elapsed.TotalMilliseconds;
            Pump(now - last);
            LastPumpMs = sw.Elapsed.TotalMilliseconds - t0;
            last = now;
            if (SkipProgress is null) Thread.Sleep(8);
            else while (Volatile.Read(ref _readers) > 0 && _running) Thread.Yield();
        }
    }
}
