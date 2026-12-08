using System.Collections.Generic;

namespace Foreman.Application.Domain.Buildings;

public sealed class BuildingsResponse
{
    public string Note { get; set; } = "";

    public List<MachineGroup> Machines { get; set; } = new List<MachineGroup>();

    public List<OtherGroup> Others { get; set; } = new List<OtherGroup>();

    public List<MachineInfo>? Detail { get; set; }
}
