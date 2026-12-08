using System.Collections.Generic;

namespace Foreman.Application.Domain.Recipes;

/// <summary>
/// A research node in the tree and what it unlocks. Fixed for a game; progress and state are in the research route.
/// </summary>
public sealed class ResearchNode
{
    public string Id { get; set; } = "";

    public string Name { get; set; } = "";

    public List<string> Parents { get; set; } = new List<string>();

    /// <summary>Ids of the buildings, recipes and other things it unlocks.</summary>
    public List<string> Unlocks { get; set; } = new List<string>();

    public int MaxResearchCount { get; set; }
}
