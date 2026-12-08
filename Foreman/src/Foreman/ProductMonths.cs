using System.Collections.Generic;

namespace Foreman;

/// <summary>A product's made and used per game month, oldest first, from the game's statistics.</summary>
internal sealed class ProductMonths
{
    public ProductMonths(List<double> made, List<double> used)
    {
        Made = made;
        Used = used;
    }

    public List<double> Made { get; }

    public List<double> Used { get; }
}
