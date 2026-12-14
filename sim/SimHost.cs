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

    public SimHost(SimWorld world) => World = world;

    public SimWorld World { get; private set; }
    public GameSpeed Speed { get; set; } = GameSpeed.Normal;
    /// <summary>Measured ms spent per real second simulating (load indicator).</summary>
    public double LastPumpMs { get; private set; }

    public void Enqueue(ISimCommand c)
    {
        lock (_commands) _commands.Enqueue(c);
    }

    public void ReadLocked(Action<SimWorld> read)
    {
        lock (_lock) read(World);
    }

    public void Replace(SimWorld world)
    {
        lock (_lock)
        {
            World = world;
            _tickDebt = 0;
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
                c.Apply(World);
            }

            if (Speed == GameSpeed.Paused || World.Budget.Bankrupt)
            {
                _tickDebt = 0;
                return 0;
            }

            _tickDebt += Math.Min(realSeconds, MaxCatchUpSeconds) * SimClock.TicksPerRealSecond * (int)Speed;
            var n = (int)Math.Floor(_tickDebt + 1e-9);
            _tickDebt -= n;
            for (var i = 0; i < n; i++) World.Step();
            return n;
        }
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
            Thread.Sleep(8);
        }
    }
}
