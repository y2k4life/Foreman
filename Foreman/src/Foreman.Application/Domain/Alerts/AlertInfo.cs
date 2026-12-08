namespace Foreman.Application.Domain.Alerts;

public sealed class AlertInfo
{
    public string Kind { get; set; } = "";

    public string Message { get; set; } = "";

    public string Style { get; set; } = "";

    public bool Suppressed { get; set; }

    public string? About { get; set; }

    public int? EntityId { get; set; }

    public string? Building { get; set; }
}
