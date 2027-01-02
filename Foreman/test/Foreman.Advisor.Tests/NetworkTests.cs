using Foreman.Advisor.Extensions;
using Foreman.Application.Domain.Network;

namespace Foreman.Advisor.Tests;

/// <summary>A belt placed but not built joins the ports, yet nothing moves: it is not a link, and it is said so.</summary>
public class NetworkTests
{
    // In game 2027-01-01: Assembly I (8242) -> Flat conveyor I (8245, not built) -> Unit storage (8244).
    private static Network Placed(bool built) => new(new NetworkResponse
    {
        Nodes =
        [
            new NetworkNodeInfo
            {
                Id = 8242, Building = "AssemblyManual", Name = "Assembly I", Kind = "machine", Recipes = [],
                Ports = [new PortInfo { Name = "X", Type = "output", To = [new LinkEnd { Id = 8244, Port = "A", Type = "input", Built = built ? null : false }] }],
            },
            new NetworkNodeInfo
            {
                Id = 8244, Building = "StorageUnit", Name = "Unit storage", Kind = "storage",
                Ports = [new PortInfo { Name = "A", Type = "input", From = [new LinkEnd { Id = 8242, Port = "X", Type = "output", Built = built ? null : false }] }],
            },
        ],
    });

    [Fact]
    public void AnUnbuiltBeltIsNotALink()
    {
        Network net = Placed(built: false);
        NetworkNodeInfo assembly = net.Nodes[8242];

        Assert.Empty(net.Downstream(assembly));
        Assert.Equal("placed, not built yet: to Unit storage (8244)", net.PlacedNote(assembly, downstream: true));
        Assert.Equal("placed, not built yet: from Assembly I (8242)", net.PlacedNote(net.Nodes[8244], downstream: false));
    }

    [Fact]
    public void ABuiltBeltIsALinkWithNothingPlaced()
    {
        Network net = Placed(built: true);
        NetworkNodeInfo assembly = net.Nodes[8242];

        Assert.Equal([8244], net.Downstream(assembly).Select(node => node.Id));
        Assert.Equal("", net.PlacedNote(assembly, downstream: true));
    }
}
