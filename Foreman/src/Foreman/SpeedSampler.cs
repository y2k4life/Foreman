using System;
using System.Collections.Generic;
using System.Diagnostics;
using Mafi.Core.Simulation;

namespace Foreman;

/// <summary>
/// The speed the game really runs at: game ticks against the clock over the last minute of unpaused play. The game
/// slows itself down on a big base (adaptive speed), so 3x chosen can be 2x real, and the vitals run-out is in real
/// minutes. In memory only: nothing is saved. A pause, a load or a speed change starts the minute again; until there
/// is a minute, <see cref="Measured"/> is null and readers use the chosen speed.
/// </summary>
internal sealed class SpeedSampler
{
    /// <summary>The game runs 600 ticks a month (<c>Calendar.TICKS_PER_MONTH</c>) and a month is 60 s at 1x.</summary>
    private const double TicksPerSecondAt1x = 10;

    /// <summary>Real seconds of unpaused play the measure is taken over.</summary>
    private const double WindowSeconds = 60;

    /// <summary>The shortest span measured from: half the window, so a late sample does not hide the speed.</summary>
    private const double MinSeconds = 30;

    /// <summary>One sample a real second is plenty.</summary>
    private const double SampleEverySeconds = 1;

    private readonly ISimLoopEvents _simLoop;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly object _lock = new object();
    private readonly Queue<Sample> _samples = new Queue<Sample>();
    private int _windowSpeed;
    private double? _measured;

    public SpeedSampler(ISimLoopEvents simLoop)
    {
        _simLoop = simLoop;
        simLoop.UpdateEndForUi.AddNonSaveable(this, Take);
    }

    /// <summary>The chosen speed (1x to 20x; a pause does not change it).</summary>
    public int Chosen => _simLoop.SimSpeedMult;

    public bool Paused => _simLoop.IsSimPaused;

    /// <summary>
    /// Game speed over the last minute of unpaused play at the chosen speed, between 0.1x and the chosen speed; null
    /// until there are 30 seconds of it. A pause keeps it; a speed change or a load starts again.
    /// </summary>
    public double? Measured
    {
        get
        {
            lock (_lock)
            {
                return _measured;
            }
        }
    }

    /// <summary>The speed over the samples in the window; null under 30 seconds. Called under the lock.</summary>
    private double? FromSamples()
    {
        if (_samples.Count < 2)
        {
            return null;
        }

        Sample first = _samples.Peek();
        Sample last = default;
        foreach (Sample sample in _samples)
        {
            last = sample;
        }

        double seconds = last.Seconds - first.Seconds;
        if (seconds < MinSeconds)
        {
            return null;
        }

        double speed = (last.Step - first.Step) / seconds / TicksPerSecondAt1x;
        return Math.Round(Math.Max(0.1, Math.Min(speed, _windowSpeed)), 2);
    }

    // Runs on the sim thread after every step, and also while paused.
    private void Take()
    {
        double now = _clock.Elapsed.TotalSeconds;
        lock (_lock)
        {
            int speed = _simLoop.SimSpeedMult;
            if (_simLoop.IsSimPaused || speed != _windowSpeed)
            {
                if (speed != _windowSpeed)
                {
                    _measured = null;
                }

                _samples.Clear();
                _windowSpeed = speed;
                if (_simLoop.IsSimPaused)
                {
                    return;
                }
            }

            if (_samples.Count > 0 && now - LastSeconds() < SampleEverySeconds)
            {
                return;
            }

            _samples.Enqueue(new Sample(now, _simLoop.CurrentStep.Value));
            while (_samples.Count > 2 && now - _samples.Peek().Seconds > WindowSeconds)
            {
                _samples.Dequeue();
            }

            _measured = FromSamples() ?? _measured;
        }
    }

    private double LastSeconds()
    {
        double last = 0;
        foreach (Sample sample in _samples)
        {
            last = sample.Seconds;
        }

        return last;
    }

    private readonly struct Sample
    {
        public Sample(double seconds, int step)
        {
            Seconds = seconds;
            Step = step;
        }

        public double Seconds { get; }

        public int Step { get; }
    }
}
