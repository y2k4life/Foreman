namespace Foreman.Application.Domain.Network;

public sealed class LinkEnd
{
    public int Id { get; set; }

    public string Port { get; set; } = "";

    public string Type { get; set; } = "";

    /// <summary>
    /// False when every way to it passes a belt, pipe, lift or balancer still under construction, or it is not built
    /// itself: placed, so the ports are joined, but nothing moves yet. Left out when goods can flow.
    /// </summary>
    public bool? Built { get; set; }
}
