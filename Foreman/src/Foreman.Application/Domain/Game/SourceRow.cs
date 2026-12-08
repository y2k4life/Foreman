namespace Foreman.Application.Domain.Game;

/// <summary>One row of a product's sources: a recipe on a machine, an entity, or a kind such as construction.</summary>
public sealed class SourceRow
{
    /// <summary><c>recipe</c>, <c>entity</c>, or a kind such as <c>construction</c> or <c>maintenance</c>.</summary>
    public string Type { get; set; } = "";

    public long Quantity { get; set; }

    public string? Recipe { get; set; }

    public string? Machine { get; set; }

    public string? Entity { get; set; }
}
