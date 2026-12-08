using System.Collections.Generic;

namespace Foreman.Application.Domain.Recipes;

/// <summary>A product (item, fluid, loose material, molten metal, or virtual: electricity, mechanical power).</summary>
public sealed class Product
{
    public string Id { get; set; } = "";

    public string Name { get; set; } = "";

    /// <summary>Countable, Fluid, Loose, Molten or Virtual.</summary>
    public string Type { get; set; } = "";

    public bool IsStorable { get; set; }

    public bool IsWaste { get; set; }

    public bool IsRecyclable { get; set; }

    public int Radioactivity { get; set; }

    /// <summary>Electricity or mechanical power: rates are in kW, not per minute.</summary>
    public bool IsPower { get; set; }

    /// <summary>Nothing makes it but something uses it: it comes from mining, pumping, trees or trade.</summary>
    public bool IsRawResource { get; set; }

    /// <summary>Recipe keys, farm crops (<c>Farm:Crop</c>), animal farms and settlement modules that make it.</summary>
    public List<string> ProducedBy { get; set; } = new List<string>();

    /// <summary>Recipe keys, animal farms and settlement users (<c>Settlement:...</c>) that use it.</summary>
    public List<string> ConsumedBy { get; set; } = new List<string>();
}
