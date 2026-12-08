using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Foreman.Application.Domain;
using Foreman.Application.Domain.Power;
using Foreman.Application.Http;
using Mafi;
using Mafi.Base;
using Mafi.Base.Prototypes.Machines.PowerGenerators;
using Mafi.Collections.ImmutableCollections;
using Mafi.Core.Entities;
using Mafi.Core.Entities.Static;
using Mafi.Core.Factory;
using Mafi.Core.Factory.ElectricPower;
using Mafi.Core.Factory.Machines;
using Mafi.Core.Factory.MechanicalPower;
using Mafi.Core.WebApi;

namespace Foreman;

/// <summary>
/// Read-only route for electricity and the steam power plants: the grid now (capacity, demand, use), each producer
/// and consumer type, the last months, and from <see cref="PowerSampler"/> the steps where demand was not met. Each
/// shaft (a power plant) lists its turbines with auto-balance, spin-up and state, its generators and flywheels, and
/// the shaft charge that auto-balance switches on (turbines stop at 80% charge and start again at 35%). Steam boilers
/// are listed too. Power in kW.
/// </summary>
internal sealed class PowerApi
{
    private readonly IEntitiesManager _entities;
    private readonly Option<ElectricityManager> _electricity;
    private readonly Option<IShaftManager> _shafts;
    private readonly PowerSampler _sampler;

    public PowerApi(IEntitiesManager entities, Option<ElectricityManager> electricity, Option<IShaftManager> shafts,
        PowerSampler sampler)
    {
        _entities = entities;
        _electricity = electricity;
        _shafts = shafts;
        _sampler = sampler;
    }

    private static double Pct(Percent p) => Round(p.RawValue / 1000.0);

    private static double Round(double v) => Math.Round(v, 1);

    private static string TitleOf(IEntity e) =>
        e is IObjectWithCustomTitle t && t.CustomTitle.HasValue && !string.IsNullOrWhiteSpace(t.CustomTitle.Value)
            ? t.CustomTitle.Value : null;

    [WebRoute("/api/v1/mod/foreman/power", WebRouteStage.Sim, "GET",
        "Foreman: electricity and power plants. Grid now (capacity, demand, consumed, wasted), per producer and " +
        "consumer type, monthly averages; 'seconds' (default 60, max 600) of per-step samples: steps short of power, " +
        "lowest margin, shortage spells, and per turbine running %, auto-balance off %, restarts and shaft charge; " +
        "'series=true' adds one row per second. Shafts with turbines (auto-balance, spin-up, state), generators and " +
        "flywheels; steam boilers. Power in kW.")]
    private WebRouteResponse Power(WebRouteRequest request)
    {
        RouteTimer timer = RouteTimer.Start();

        if (!request.TryCheckParameters(ImmutableArray.Create("seconds", "series"), out WebRouteResponse error))
        {
            return error;
        }

        int seconds = 60;
        if (request.TryGetQuery("seconds", out string s) && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v))
        {
            seconds = Math.Max(1, Math.Min(PowerSampler.MaxBuckets, v));
        }

        bool series = request.TryGetQuery("series", out string sr) && sr == "true";
        return RouteJson.Response(Build(seconds, series), timer);
    }

    /// <summary>The route's answer as an object; <see cref="VitalsApi"/> reads it too.</summary>
    internal PowerResponse Build(int seconds, bool series)
    {
        var response = new PowerResponse { SpinUpKnown = PowerSampler.CanReadSpinUp };
        if (_electricity.HasValue)
        {
            ElectricityManager em = _electricity.Value;
            response.Grid = new GridNow
            {
                CapacityKw = em.GenerationCapacityThisTick.Value,
                MaxCapacityKw = em.MaxGenerationCapacity.Value,
                DemandKw = em.DemandedThisTick.Value,
                ConsumedKw = em.ConsumedThisTick.Value,
                GeneratedKw = em.GeneratedThisTick.Value,
                WastedKw = em.WastedElectricityThisTick.Value,
                SurplusDemandKw = em.SurplusDemandedThisTick.Value,
                Generators = em.GeneratorsCount,
                Consumers = em.ConsumersCount,
                LastMonth = new GridMonth
                {
                    GeneratedKw = em.ProductionStats.LastMonth.Value,
                    ConsumedKw = em.ConsumptionStats.LastMonth.Value,
                    CapacityKw = em.GenerationCapacityStats.LastMonth.Value,
                },
            };
            // Copy out right away: the game reuses these enumerations.
            response.Producers = em.GetProductionStatsPerProto()
                .Where(p => p.EntitiesTotal > 0 || p.LastTick.MaxGenerationCapacity.IsPositive)
                .Select(p => new ProducerInfo
                {
                    Building = p.ProducerProto.Id.Value,
                    Name = p.ProducerProto.Strings.Name.TranslatedString,
                    Count = p.EntitiesTotal,
                    ProducedKw = p.LastTick.Produced.Value,
                    WastedKw = p.LastTick.Wasted.Value,
                    CapacityKw = p.LastTick.MaxGenerationCapacity.Value,
                    LastMonthKw = p.ProductionStats.LastMonth.Value,
                }).OrderByDescending(p => p.CapacityKw).ToList();
            response.Consumers = em.GetConsumptionStatsPerProto()
                .Where(c => c.EntitiesTotal > 0 || c.LastTick.Demand.IsPositive)
                .Select(c => new ConsumerInfo
                {
                    Building = c.ConsumerProto.Id.Value,
                    Name = c.ConsumerProto.Strings.Name.TranslatedString,
                    Count = c.EntitiesTotal,
                    ConsumedKw = c.LastTick.Consumed.Value,
                    DemandKw = c.LastTick.Demand.Value,
                    MaxKw = c.LastTick.MaxPossibleConsumption.Value,
                    LastMonthKw = c.ConsumptionStats.LastMonth.Value,
                }).OrderByDescending(c => c.DemandKw).ToList();
        }

        if (_sampler != null)
        {
            response.Recent = Recent(_sampler.GridBuckets(seconds), series);
        }

        response.Shafts = Shafts(seconds);
        response.Boilers = Boilers();
        return response;
    }

    private static RecentGrid Recent(List<PowerSampler.GridBucket> buckets, bool series)
    {
        var recent = new RecentGrid { Seconds = buckets.Count, TicksPerSecond = PowerSampler.TicksPerBucket };
        if (buckets.Count == 0)
        {
            return recent;
        }

        long ticks = buckets.Sum(b => (long)b.Ticks);
        recent.Ticks = ticks;
        recent.ShortTicks = buckets.Sum(b => b.ShortTicks);
        int lastShort = buckets.FindLastIndex(b => b.ShortTicks > 0);
        recent.LastShortSecondsAgo = lastShort >= 0 ? buckets.Count - 1 - lastShort : (int?)null;
        recent.ShortPct = ticks > 0 ? Round(100.0 * recent.ShortTicks / ticks) : 0;
        recent.MissingMaxKw = buckets.Max(b => b.MissingMax);
        recent.MissingAvgKw = recent.ShortTicks > 0 ? Round((double)buckets.Sum(b => b.MissingSum) / recent.ShortTicks) : 0;
        recent.CapacityMinKw = buckets.Min(b => b.CapacityMin);
        recent.CapacityAvgKw = Round((double)buckets.Sum(b => b.CapacitySum) / ticks);
        recent.DemandMaxKw = buckets.Max(b => b.DemandMax);
        recent.DemandAvgKw = Round((double)buckets.Sum(b => b.DemandSum) / ticks);
        recent.ConsumedAvgKw = Round((double)buckets.Sum(b => b.ConsumedSum) / ticks);
        recent.MarginMinKw = buckets.Min(b => b.MarginMin);
        // A spell: consecutive seconds with at least one short step.
        int run = 0;
        foreach (PowerSampler.GridBucket b in buckets)
        {
            if (b.ShortTicks > 0)
            {
                run++;
                if (run == 1)
                {
                    recent.ShortSpells++;
                }

                recent.LongestSpellSeconds = Math.Max(recent.LongestSpellSeconds, run);
            }
            else
            {
                run = 0;
            }
        }

        if (series)
        {
            recent.Series = buckets.Select(b => new SecondRow
            {
                CapacityKw = (int)(b.CapacitySum / Math.Max(1, b.Ticks)),
                CapacityMinKw = b.CapacityMin,
                DemandKw = (int)(b.DemandSum / Math.Max(1, b.Ticks)),
                DemandMaxKw = b.DemandMax,
                ConsumedKw = (int)(b.ConsumedSum / Math.Max(1, b.Ticks)),
                ShortTicks = b.ShortTicks,
            }).ToList();
        }

        return recent;
    }

    private List<ShaftInfo> Shafts(int seconds)
    {
        var result = new List<ShaftInfo>();
        if (!_shafts.HasValue)
        {
            return result;
        }

        IShaftManager sm = _shafts.Value;
        var byShaft = new Dictionary<IShaft, ShaftInfo>();
        ShaftInfo InfoFor(IStaticEntity e)
        {
            IShaft shaft = sm.GetCurrentShaftFor(e);
            if (!byShaft.TryGetValue(shaft, out ShaftInfo info))
            {
                info = new ShaftInfo
                {
                    Connected = !shaft.IsDefaultNoCapacityShaft,
                    ChargePct = Pct(shaft.CurrentInertia),
                    InputScalePct = Pct(shaft.CurrentInputScale),
                    OutputScalePct = Pct(shaft.CurrentOutputScale),
                    UtilizationPct = Pct(shaft.ThroughputUtilization),
                    InputAllowed = shaft.InputAllowed,
                    OutputAllowed = shaft.OutputAllowed,
                    StoredKw = shaft.InertiaBuffer.Quantity.Value,
                    StoreCapacityKw = shaft.InertiaBuffer.Capacity.Value,
                    Buildings = shaft.ConnectedEntities.Count,
                };
                byShaft[shaft] = info;
            }

            return info;
        }

        foreach (MechPowerGeneratorFromProduct t in _entities.GetAllEntitiesOfType<MechPowerGeneratorFromProduct>().OrderBy(x => x.Id.Value))
        {
            ShaftInfo shaft = InfoFor(t);
            var history = t.ProductivityCounterHistory;
            var info = new TurbineInfo
            {
                Id = t.Id.Value,
                Building = t.Prototype.Id.Value,
                Name = t.Prototype.Strings.Name.TranslatedString,
                Title = TitleOf(t),
                Constructed = t.IsConstructed,
                Paused = t.IsPaused,
                State = t.CurrentState.ToString(),
                AutoBalance = t.AutoBalance,
                OffByAutoBalance = t.IsOffDueToAutoBalance,
                SpinUpPct = PowerSampler.SpinUp(t) is double spin ? Round(spin) : (double?)null,
                PowerKw = t.PowerGeneratedLastTick.Value,
                MaxPowerKw = t.Prototype.MechPowerOutput.Value,
                EfficiencyPct = Pct(t.Efficiency),
                Input = string.Join(", ", t.Prototype.AllUserVisibleInputs.AsEnumerable().Select(i => i.Product.Id.Value)),
                LastMonth = history.FullMonthlyRecordsCount > 0
                    ? history.MonthlyRecordsBuffer[history.MonthlyRecordsBufferIndex].ToProductivity() : (Productivity?)null,
            };
            if (_sampler != null)
            {
                List<PowerSampler.TurbineBucket> b = _sampler.TurbineBuckets(t.Id.Value, seconds);
                long ticks = b.Sum(x => (long)x.Ticks);
                if (ticks > 0)
                {
                    info.Recent = new TurbineRecent
                    {
                        Seconds = b.Count,
                        RunningPct = Round(100.0 * b.Sum(x => x.RunningTicks) / ticks),
                        AutoBalanceOffPct = Round(100.0 * b.Sum(x => x.AutoBalanceOffTicks) / ticks),
                        Starts = b.Sum(x => x.Starts),
                        PowerAvgKw = Round((double)b.Sum(x => x.PowerSum) / ticks),
                        SpinUpAvgPct = PowerSampler.CanReadSpinUp ? Round(b.Sum(x => x.SpinSum) / ticks) : (double?)null,
                        ChargeMinPct = b.Any(x => x.ChargeMin != double.MaxValue) ? Round(b.Where(x => x.ChargeMin != double.MaxValue).Min(x => x.ChargeMin)) : (double?)null,
                        ChargeMaxPct = b.Any(x => x.ChargeMax != double.MinValue) ? Round(b.Where(x => x.ChargeMax != double.MinValue).Max(x => x.ChargeMax)) : (double?)null,
                    };
                }
            }

            shaft.Turbines.Add(info);
        }

        foreach (ElectricityGeneratorFromMechPower g in _entities.GetAllEntitiesOfType<ElectricityGeneratorFromMechPower>().OrderBy(x => x.Id.Value))
        {
            InfoFor(g).Generators.Add(new GeneratorInfo
            {
                Id = g.Id.Value,
                Building = g.Prototype.Id.Value,
                Name = g.Prototype.Strings.Name.TranslatedString,
                Title = TitleOf(g),
                Constructed = g.IsConstructed,
                Paused = g.IsPaused,
                State = g.CurrentState.ToString(),
                UsedMechKw = g.UsedMechPowerThisTick.Value,
                MechInputKw = g.Prototype.InputMechPower.Value,
                GeneratedKw = g.GeneratedElectricityThisTick.Value,
                MaxKw = g.MaxGenerationCapacity.Value,
                // The game keeps 0-14 and shows 1-15 (PriorityDropdown.PrioToLoc): send what the player sees.
                Priority = g.ElectricityGenerator.GenerationPriority + 1,
                SurplusGenerator = g.ElectricityGenerator.IsSurplusGenerator,
            });
        }

        foreach (FlyWheelEntity f in _entities.GetAllEntitiesOfType<FlyWheelEntity>().OrderBy(x => x.Id.Value))
        {
            InfoFor(f).Flywheels.Add(new SimpleInfo
            {
                Id = f.Id.Value,
                Building = f.Prototype.Id.Value,
                Name = f.Prototype.Strings.Name.TranslatedString,
                Title = TitleOf(f),
                Constructed = f.IsConstructed,
            });
        }

        foreach (ShaftInfo info in byShaft.Values)
        {
            info.Id = info.Turbines.Select(t => t.Id).Concat(info.Generators.Select(g => g.Id)).Concat(info.Flywheels.Select(f => f.Id))
                .DefaultIfEmpty(0).Min();
            info.TurbinesMaxKw = info.Turbines.Where(t => t.Constructed && !t.Paused).Sum(t => t.MaxPowerKw);
            info.TurbinesKw = info.Turbines.Sum(t => t.PowerKw);
            info.GeneratorsMechKw = info.Generators.Where(g => g.Constructed && !g.Paused).Sum(g => g.MechInputKw);
            info.GeneratorsMaxKw = info.Generators.Where(g => g.Constructed && !g.Paused).Sum(g => g.MaxKw);
            info.GeneratedKw = info.Generators.Sum(g => g.GeneratedKw);
            result.Add(info);
        }

        return result.OrderBy(s => s.Id).ToList();
    }

    private List<BoilerInfo> Boilers()
    {
        string hi = Ids.Products.SteamHi.Value;
        string sp = Ids.Products.SteamSp.Value;
        var result = new List<BoilerInfo>();
        foreach (Machine m in _entities.GetAllEntitiesOfType<Machine>().OrderBy(x => x.Id.Value))
        {
            var steam = m.RecipesAssigned.AsEnumerable()
                .Where(r => r.AllOutputs.AsEnumerable().Any(o => o.Product.Id.Value == hi || o.Product.Id.Value == sp)).ToList();
            if (steam.Count == 0)
            {
                continue;
            }

            ProductivityCounterHistory history = m.ProductivityCounterHistory;
            result.Add(new BoilerInfo
            {
                Id = m.Id.Value,
                Building = m.Prototype.Id.Value,
                Name = m.Prototype.Strings.Name.TranslatedString,
                Title = TitleOf(m),
                Recipes = steam.Select(r => r.Id.Value).OrderBy(x => x).ToList(),
                Constructed = m.IsConstructed,
                Paused = m.IsPaused,
                State = m.CurrentState.ToString(),
                LastMonth = history.FullMonthlyRecordsCount > 0
                    ? history.MonthlyRecordsBuffer[history.MonthlyRecordsBufferIndex].ToProductivity() : (Productivity?)null,
            });
        }

        return result;
    }
}
