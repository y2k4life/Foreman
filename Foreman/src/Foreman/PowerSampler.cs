using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Mafi;
using Mafi.Base.Prototypes.Machines.PowerGenerators;
using Mafi.Core.Entities;
using Mafi.Core.Factory.ElectricPower;
using Mafi.Core.Factory.MechanicalPower;
using Mafi.Core.Simulation;

namespace Foreman;

/// <summary>
/// Records the electricity grid and every turbine on each sim step, in buckets of <see cref="TicksPerBucket"/> steps
/// (one game second at normal speed), for the last <see cref="MaxBuckets"/> buckets. The game's own power stats keep
/// one value per day, which hides the short dips when turbines on auto-balance spin up again; this keeps them.
/// Kept in memory only: nothing is saved and it starts empty after each load.
/// </summary>
internal sealed class PowerSampler
{
    /// <summary>Sim steps per bucket: 10 steps are one game second at normal speed.</summary>
    public const int TicksPerBucket = 10;

    /// <summary>Buckets kept: 600 seconds, ten game months at normal speed.</summary>
    public const int MaxBuckets = 600;

    /// <summary>How often the turbine list is read again from the entities manager, in sim steps.</summary>
    private const int RefreshTurbinesEvery = 50;

    // The turbine's spin-up (0-100%) is private; read it by reflection, and skip it if the field is renamed.
    private static readonly FieldInfo s_spinUpField = typeof(MechPowerGeneratorFromProduct)
        .GetField("m_currentEfficiency", BindingFlags.Instance | BindingFlags.NonPublic);

    private readonly IEntitiesManager _entities;
    private readonly ElectricityManager _electricity;
    private readonly IShaftManager _shafts;
    private readonly ISimLoopEvents _simLoop;
    private readonly object _lock = new object();

    private readonly LinkedList<GridBucket> _grid = new LinkedList<GridBucket>();
    private readonly Dictionary<int, LinkedList<TurbineBucket>> _turbines = new Dictionary<int, LinkedList<TurbineBucket>>();
    private List<MechPowerGeneratorFromProduct> _turbineList = new List<MechPowerGeneratorFromProduct>();
    private GridBucket _currentGrid = new GridBucket();
    private readonly Dictionary<int, TurbineBucket> _currentTurbines = new Dictionary<int, TurbineBucket>();
    private readonly Dictionary<int, bool> _lastRunning = new Dictionary<int, bool>();
    private int _lastStep = -1;
    private int _ticksSinceRefresh = RefreshTurbinesEvery;

    public PowerSampler(IEntitiesManager entities, ElectricityManager electricity, IShaftManager shafts, ISimLoopEvents simLoop)
    {
        _entities = entities;
        _electricity = electricity;
        _shafts = shafts;
        _simLoop = simLoop;
        simLoop.UpdateEndForUi.AddNonSaveable(this, Sample);
    }

    /// <summary>Whether the turbine spin-up could be read (the private field was found).</summary>
    public static bool CanReadSpinUp => s_spinUpField != null;

    /// <summary>Spin-up of a turbine in % (it adds output gradually after a restart), or null when unknown.</summary>
    public static double? SpinUp(MechPowerGeneratorFromProduct t)
    {
        if (s_spinUpField == null)
        {
            return null;
        }

        try
        {
            return s_spinUpField.GetValue(t) is Percent p ? p.RawValue / 1000.0 : (double?)null;
        }
        catch (System.Exception)
        {
            return null;
        }
    }

    // Runs on the sim thread after every step, and also while paused: skip repeats of the same step.
    private void Sample()
    {
        int step = _simLoop.CurrentStep.Value;
        if (step == _lastStep)
        {
            return;
        }

        _lastStep = step;
        try
        {
            lock (_lock)
            {
                SampleGrid();
                SampleTurbines();
                if (_currentGrid.Ticks >= TicksPerBucket)
                {
                    Push(_grid, _currentGrid);
                    _currentGrid = new GridBucket();
                    foreach (KeyValuePair<int, TurbineBucket> kv in _currentTurbines)
                    {
                        if (!_turbines.TryGetValue(kv.Key, out LinkedList<TurbineBucket> list))
                        {
                            list = new LinkedList<TurbineBucket>();
                            _turbines[kv.Key] = list;
                        }

                        Push(list, kv.Value);
                    }

                    _currentTurbines.Clear();
                }
            }
        }
        catch (System.Exception ex)
        {
            Log.Exception(ex, "Foreman: power sampling failed, sampling stopped");
            _simLoop.UpdateEndForUi.RemoveNonSaveable(this, Sample);
        }
    }

    private static void Push<T>(LinkedList<T> list, T value)
    {
        list.AddLast(value);
        while (list.Count > MaxBuckets)
        {
            list.RemoveFirst();
        }
    }

    private void SampleGrid()
    {
        int capacity = _electricity.GenerationCapacityThisTick.Value;
        int demand = _electricity.DemandedThisTick.Value;
        int consumed = _electricity.ConsumedThisTick.Value;
        GridBucket b = _currentGrid;
        if (b.Ticks == 0)
        {
            b.CapacityMin = capacity;
            b.MarginMin = capacity - demand;
        }

        b.Ticks++;
        b.CapacitySum += capacity;
        b.CapacityMin = Math.Min(b.CapacityMin, capacity);
        b.DemandSum += demand;
        b.DemandMax = Math.Max(b.DemandMax, demand);
        b.ConsumedSum += consumed;
        b.GeneratedSum += _electricity.GeneratedThisTick.Value;
        b.MarginMin = Math.Min(b.MarginMin, capacity - demand);
        // The game rounds; count a step as short only when more than 1 kW is missing.
        int missing = demand - consumed;
        if (missing > 1)
        {
            b.ShortTicks++;
            b.MissingSum += missing;
            b.MissingMax = Math.Max(b.MissingMax, missing);
        }
    }

    private void SampleTurbines()
    {
        if (++_ticksSinceRefresh >= RefreshTurbinesEvery)
        {
            _ticksSinceRefresh = 0;
            _turbineList = _entities.GetAllEntitiesOfType<MechPowerGeneratorFromProduct>().ToList();
            var alive = new HashSet<int>(_turbineList.Select(t => t.Id.Value));
            foreach (int gone in _turbines.Keys.Where(k => !alive.Contains(k)).ToList())
            {
                _turbines.Remove(gone);
            }
        }

        foreach (MechPowerGeneratorFromProduct t in _turbineList)
        {
            if (t.IsDestroyed)
            {
                continue;
            }

            int id = t.Id.Value;
            if (!_currentTurbines.TryGetValue(id, out TurbineBucket b))
            {
                b = new TurbineBucket { ChargeMin = double.MaxValue, ChargeMax = double.MinValue };
                _currentTurbines[id] = b;
            }

            bool running = t.PowerGeneratedLastTick.IsPositive;
            b.Ticks++;
            if (running)
            {
                b.RunningTicks++;
            }

            if (t.IsOffDueToAutoBalance)
            {
                b.AutoBalanceOffTicks++;
            }
            // A turbine already running when sampling starts is not a restart.
            if (running && _lastRunning.TryGetValue(id, out bool wasRunning) && !wasRunning)
            {
                b.Starts++;
            }

            _lastRunning[id] = running;
            b.PowerSum += t.PowerGeneratedLastTick.Value;
            double? spin = SpinUp(t);
            if (spin.HasValue)
            {
                b.SpinSum += spin.Value;
            }

            if (_shafts != null)
            {
                IShaft shaft = _shafts.GetCurrentShaftFor(t);
                if (!shaft.IsDefaultNoCapacityShaft)
                {
                    double charge = shaft.CurrentInertia.RawValue / 1000.0;
                    b.ChargeMin = Math.Min(b.ChargeMin, charge);
                    b.ChargeMax = Math.Max(b.ChargeMax, charge);
                }
            }
        }
    }

    /// <summary>Copy of the last <paramref name="buckets"/> grid buckets, oldest first.</summary>
    public List<GridBucket> GridBuckets(int buckets)
    {
        lock (_lock)
        {
            return _grid.Skip(Math.Max(0, _grid.Count - buckets)).ToList();
        }
    }

    /// <summary>Copy of the last <paramref name="buckets"/> buckets of one turbine, oldest first.</summary>
    public List<TurbineBucket> TurbineBuckets(int id, int buckets)
    {
        lock (_lock)
        {
            return _turbines.TryGetValue(id, out LinkedList<TurbineBucket> list)
                ? list.Skip(Math.Max(0, list.Count - buckets)).ToList()
                : new List<TurbineBucket>();
        }
    }

    /// <summary>One bucket of the grid. Power in kW.</summary>
    internal sealed class GridBucket
    {
        public int Ticks { get; set; }
        public long CapacitySum { get; set; }
        public int CapacityMin { get; set; }
        public long DemandSum { get; set; }
        public int DemandMax { get; set; }
        public long ConsumedSum { get; set; }
        public long GeneratedSum { get; set; }
        public int MarginMin { get; set; }
        public int ShortTicks { get; set; }
        public long MissingSum { get; set; }
        public int MissingMax { get; set; }
    }

    /// <summary>One bucket of one turbine. Power in kW, shaft charge and spin-up in %.</summary>
    internal sealed class TurbineBucket
    {
        public int Ticks { get; set; }
        public int RunningTicks { get; set; }
        public int AutoBalanceOffTicks { get; set; }
        public int Starts { get; set; }
        public long PowerSum { get; set; }
        public double SpinSum { get; set; }
        public double ChargeMin { get; set; }
        public double ChargeMax { get; set; }
    }
}
