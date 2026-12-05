using System.Collections.Generic;

namespace Foreman.Domain.Alerts;

public sealed class AlertsResponse
{
    public List<AlertInfo> Alerts { get; set; } = new List<AlertInfo>();
}
