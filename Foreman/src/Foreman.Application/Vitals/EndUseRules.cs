using System.Collections.Generic;
using System.Linq;

namespace Foreman.Application.Vitals;

/// <summary>
/// A product made only into something else matters through what it is made into: organic fertilizer and ammonia into
/// Fertilizer I, compost into organic fertilizer. While the end product holds, the input's own stock running down is
/// not a spiral (the machine falls back on another recipe, or the stock between two machines swings in batches), so
/// its run-out is shown but does not raise the row.
/// </summary>
public static class EndUseRules
{
    /// <summary>
    /// The products covered by their end use: each is made into at least one product, and every product it is made into
    /// holds or is covered itself (compost into organic fertilizer into Fertilizer I). A loop covers nothing.
    /// </summary>
    /// <param name="madeInto">For each product, the products running machines make from it.</param>
    /// <param name="holding">The products whose own row entry neither warns now nor runs out.</param>
    public static ISet<string> Covered(IReadOnlyDictionary<string, IReadOnlyCollection<string>> madeInto, ISet<string> holding)
    {
        var covered = new HashSet<string>();
        foreach (string product in madeInto.Keys)
        {
            if (IsCovered(product, madeInto, holding, new HashSet<string>()))
            {
                covered.Add(product);
            }
        }

        return covered;
    }

    private static bool IsCovered(string product, IReadOnlyDictionary<string, IReadOnlyCollection<string>> madeInto,
        ISet<string> holding, HashSet<string> visiting)
    {
        if (!madeInto.TryGetValue(product, out IReadOnlyCollection<string> ends) || ends.Count == 0 || !visiting.Add(product))
        {
            return false;
        }

        bool covered = ends.All(end => end != product && (holding.Contains(end) || IsCovered(end, madeInto, holding, visiting)));
        visiting.Remove(product);
        return covered;
    }
}
