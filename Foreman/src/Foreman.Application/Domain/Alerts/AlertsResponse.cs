using System.Collections.Generic;

namespace Foreman.Application.Domain.Alerts;

public sealed class AlertsResponse
{
    public List<AlertInfo> Alerts { get; set; } = new List<AlertInfo>();
}
