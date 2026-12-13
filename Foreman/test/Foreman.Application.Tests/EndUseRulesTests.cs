using Foreman.Application.Vitals;
using Xunit;

namespace Foreman.Application.Tests;

/// <summary>
/// The SUPPLIES row judges a product made only into another fertilizer by that fertilizer: organic fertilizer and
/// ammonia by Fertilizer I, compost by organic fertilizer and through it Fertilizer I.
/// </summary>
public sealed class EndUseRulesTests
{
    private const string Compost = "Product_Compost";
    private const string Organic = "Product_FertilizerOrganic";
    private const string Ammonia = "Product_Ammonia";
    private const string FertilizerI = "Product_Fertilizer";
    private const string Diesel = "Product_Diesel";

    /// <summary>The chain in the game: compost → organic fertilizer → Fertilizer I, ammonia → Fertilizer I.</summary>
    private static Dictionary<string, IReadOnlyCollection<string>> Chain() => new()
    {
        [Compost] = new[] { Organic },
        [Organic] = new[] { FertilizerI },
        [Ammonia] = new[] { FertilizerI },
    };

    [Fact]
    public void OrganicIsCoveredWhileFertilizerIHolds()
    {
        // Organic fertilizer runs out (not holding), Fertilizer I holds: organic does not raise the row.
        ISet<string> covered = EndUseRules.Covered(Chain(), new HashSet<string> { FertilizerI, Ammonia, Compost });

        Assert.Contains(Organic, covered);
        Assert.Contains(Ammonia, covered);
    }

    [Fact]
    public void NothingIsCoveredWhenFertilizerIFalls()
    {
        // Fertilizer I runs out itself: its inputs count again, as they did before.
        ISet<string> covered = EndUseRules.Covered(Chain(), new HashSet<string> { Ammonia, Compost });

        Assert.DoesNotContain(Organic, covered);
        Assert.DoesNotContain(Ammonia, covered);
        Assert.DoesNotContain(Compost, covered);
    }

    [Fact]
    public void CompostIsCoveredThroughOrganicToFertilizerI()
    {
        // Compost and organic fertilizer both run out, Fertilizer I holds: both are covered through the chain.
        ISet<string> covered = EndUseRules.Covered(Chain(), new HashSet<string> { FertilizerI });

        Assert.Contains(Compost, covered);
        Assert.Contains(Organic, covered);
    }

    [Fact]
    public void EveryEndMustHold()
    {
        // Made into two fertilizers: one falling is enough to count the input again.
        var madeInto = new Dictionary<string, IReadOnlyCollection<string>> { [Ammonia] = new[] { FertilizerI, "Product_Fertilizer2" } };

        Assert.Empty(EndUseRules.Covered(madeInto, new HashSet<string> { FertilizerI }));
        Assert.Contains(Ammonia, EndUseRules.Covered(madeInto, new HashSet<string> { FertilizerI, "Product_Fertilizer2" }));
    }

    [Fact]
    public void ProductsNotMadeIntoAnythingAreNeverCovered()
    {
        // Diesel, boiler fuels, maintenance inputs and Fertilizer I itself have no entry: their own run-out stands.
        ISet<string> covered = EndUseRules.Covered(Chain(), new HashSet<string> { FertilizerI, Diesel });

        Assert.DoesNotContain(Diesel, covered);
        Assert.DoesNotContain(FertilizerI, covered);
    }

    [Fact]
    public void ALoopCoversNothing()
    {
        var madeInto = new Dictionary<string, IReadOnlyCollection<string>>
        {
            [Compost] = new[] { Organic },
            [Organic] = new[] { Compost },
            [Ammonia] = new[] { Ammonia },
        };

        // Compost and organic made into each other with neither holding ends (no endless recursion); a product made
        // into itself is not covered by itself.
        Assert.Empty(EndUseRules.Covered(madeInto, new HashSet<string> { Ammonia }));
    }
}
