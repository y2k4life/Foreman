using System.Collections.Generic;

namespace Foreman;

/// <summary>A product's made, used and stock per game month, oldest first, from the game's statistics.</summary>
internal sealed class ProductMonths
{
    public ProductMonths(List<double> made, List<double> used, List<double> stored)
    {
        Made = made;
        Used = used;
        Stored = stored;
    }

    /// <summary>The most stored in each month.</summary>
    public List<double> Stored { get; }

    public List<double> Made { get; }

    public List<double> Used { get; }
}
