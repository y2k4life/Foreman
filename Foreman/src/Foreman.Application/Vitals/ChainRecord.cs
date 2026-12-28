using System.Collections.Generic;
using System.Linq;
using Foreman.Application.Domain.Vitals;

namespace Foreman.Application.Vitals;

/// <summary>
/// The chain run-out's inputs as a record (<see cref="VitalsStockInputs"/>) and back: the mod writes what
/// <see cref="ChainRules.Stock"/> was given, the scorecard reads it to give the rule the same again. Inputs shared by
/// makers stay shared (one node each).
/// </summary>
public static class ChainRecord
{
    public static VitalsStockInputs Of(string key, string measure, string unit, double stored, double capacity,
        IReadOnlyList<double> usedMonths, IReadOnlyList<ChainMaker> makers, double leadMonths, double harmAfterMonths,
        VitalsLevel max, IReadOnlyList<double>? storedMonths, VitalsRunOut runOut)
    {
        var record = new VitalsStockInputs
        {
            Key = key,
            Measure = measure,
            Unit = unit,
            Stored = stored,
            Capacity = capacity >= double.MaxValue ? null : capacity,
            UsedMonths = usedMonths.ToList(),
            StoredMonths = storedMonths?.ToList(),
            LeadMonths = leadMonths,
            HarmAfterMonths = harmAfterMonths,
            MaxLevel = max,
            Level = runOut.Level,
            Shown = runOut.Level,
            RealMinutesLeft = runOut.RealMinutesLeft,
        };
        var ids = new Dictionary<ChainInput, int>();
        foreach (ChainMaker maker in makers)
        {
            record.Makers.Add(new VitalsMakerInputs
            {
                Name = maker.Name,
                State = StateName(maker.State),
                PerMonth = maker.PerMonth,
                Uncertain = maker.Uncertain,
                Observed = maker.Observed,
                WorkedShare = maker.WorkedShare,
                Uses = maker.Inputs.Select(use => Use(use, record.Inputs, ids)).ToList(),
            });
        }

        return record;
    }

    /// <summary>The makers again, as the rule was given them.</summary>
    public static List<ChainMaker> Makers(VitalsStockInputs record)
    {
        var inputs = new Dictionary<int, ChainInput>();
        return record.Makers
            .Select(maker => new ChainMaker(maker.Name, StateOf(maker.State), maker.PerMonth, maker.Uncertain,
                maker.Uses
                    .Select(use => (Input: Input(use.Input, record, inputs, 1), use.PerUnit))
                    .Where(use => use.Input is not null)
                    .Select(use => new ChainUse(use.Input!, use.PerUnit))
                    .ToList(), maker.Observed, maker.WorkedShare))
            .ToList();
    }

    /// <summary>
    /// The rule's answer on the record, at <paramref name="clock"/>, before any hold; <paramref name="storedMonths"/>
    /// stands in for the record's stock by month when it has none.
    /// </summary>
    public static VitalsRunOut Judge(VitalsStockInputs record, RunOutClock clock, IReadOnlyList<double>? storedMonths = null) =>
        ChainRules.Stock(record.Measure, record.Unit, record.Stored, record.Capacity ?? double.MaxValue, record.UsedMonths,
            Makers(record), record.LeadMonths, record.HarmAfterMonths, clock, record.MaxLevel, record.StoredMonths ?? storedMonths);

    private static VitalsInputUse Use(ChainUse use, List<VitalsInputNode> nodes, Dictionary<ChainInput, int> ids)
    {
        if (!ids.TryGetValue(use.Input, out int id))
        {
            id = nodes.Count;
            ids[use.Input] = id;
            var node = new VitalsInputNode
            {
                Id = id,
                Name = use.Input.Name,
                Stock = use.Input.Stock,
                PerMonth = use.Input.PerMonth,
                OthersPerMonth = use.Input.OthersPerMonth,
            };
            nodes.Add(node);
            node.Uses = use.Input.Inputs.Select(next => Use(next, nodes, ids)).ToList();
        }

        return new VitalsInputUse { Input = id, PerUnit = use.PerUnit };
    }

    /// <summary>The input with its own inputs, as deep as the rule follows; null for an id the record lacks.</summary>
    private static ChainInput? Input(int id, VitalsStockInputs record, Dictionary<int, ChainInput> inputs, int depth)
    {
        if (inputs.TryGetValue(id, out ChainInput? known))
        {
            return known;
        }

        VitalsInputNode? node = record.Inputs.FirstOrDefault(input => input.Id == id);
        if (node is null)
        {
            return null;
        }

        var uses = new List<ChainUse>();
        if (depth < ChainRules.MaxDepth)
        {
            foreach (VitalsInputUse use in node.Uses)
            {
                if (Input(use.Input, record, inputs, depth + 1) is ChainInput next)
                {
                    uses.Add(new ChainUse(next, use.PerUnit));
                }
            }
        }

        var input = new ChainInput(node.Name, node.Stock, node.PerMonth, node.OthersPerMonth, uses);
        inputs[id] = input;
        return input;
    }

    private static string StateName(ChainMakerState state) => state switch
    {
        ChainMakerState.Stopped => "stopped",
        ChainMakerState.Starved => "starved",
        _ => "making",
    };

    private static ChainMakerState StateOf(string state) => state switch
    {
        "stopped" => ChainMakerState.Stopped,
        "starved" => ChainMakerState.Starved,
        _ => ChainMakerState.Making,
    };
}
