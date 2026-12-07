namespace Foreman.Application.Domain.Network;

public sealed class LinkEnd
{
    public int Id { get; set; }

    public string Port { get; set; } = "";

    public string Type { get; set; } = "";
}
