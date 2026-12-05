namespace Foreman.Advisor;

internal static class Labels
{
    /// <summary>"Title (id)", or "Name (id)" when the player gave the building no name of its own.</summary>
    public static string Of(string? title, string name, int id) => $"{(string.IsNullOrEmpty(title) ? name : title)} ({id})";
}
