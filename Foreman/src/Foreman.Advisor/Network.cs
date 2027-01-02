using Foreman.Advisor.Extensions;
using Foreman.Application.Domain.Network;

namespace Foreman.Advisor;

/// <summary>
/// The base's connection network from the mod's /api/v1/mod/foreman/network route: buildings with ports and, following
/// the flow direction of belts, pipes, lifts and balancers, which buildings each port sends to and receives from.
/// </summary>
internal sealed class Network
{
    public Network(NetworkResponse response)
    {
        foreach (NetworkNodeInfo node in response.Nodes)
        {
            node.Recipes ??= [];
            Nodes[node.Id] = node;
        }

        Balancers = response.Balancers;
    }

    public Dictionary<int, NetworkNodeInfo> Nodes { get; } = [];

    public List<BalancerInfo> Balancers { get; }

    /// <summary>
    /// One balancer as text: what comes in, what goes out, which side has priority and the split settings, e.g.
    /// "Flat balancer (2340): in from Loose storage (1801); out to Rubber maker (142) PRIORITY, Mixer (2318)".
    /// </summary>
    public string DescribeBalancer(BalancerInfo balancer)
    {
        var notes = new List<string>();
        if (balancer.Paused)
        {
            notes.Add("PAUSED");
        }

        if (balancer.EvenInputs)
        {
            notes.Add("inputs forced even");
        }

        if (balancer.EvenOutputs)
        {
            notes.Add("outputs forced even");
        }

        if (!balancer.Ports.Any(port => port.Priority) && !balancer.EvenInputs && !balancer.EvenOutputs)
        {
            notes.Add("no priority set");
        }

        return $"{balancer.Label}: in from {Side(false)}; out to {Side(true)}" + (notes.Count > 0 ? $" [{string.Join(", ", notes)}]" : "");

        string Side(bool output)
        {
            var parts = balancer.Ports.Where(port => port.IsOutput == output).Select(port =>
            {
                var ends = port.Ends.Select(end => Nodes.GetValueOrDefault(end.Id)?.Label ?? $"building ({end.Id})").Distinct().ToList();
                string where = ends.Count > 0 ? string.Join(" + ", ends) : "nothing (open belt end)";
                return where + (port.Priority ? " PRIORITY" : "");
            }).ToList();
            return parts.Count > 0 ? string.Join(", ", parts) : "none";
        }
    }

    /// <summary>Balancers with any port reaching one of these buildings.</summary>
    public IEnumerable<BalancerInfo> BalancersTouching(IReadOnlySet<int> ids) =>
        Balancers.Where(balancer => balancer.Ports.Any(port => port.Ends.Any(end => ids.Contains(end.Id))));

    /// <summary>Buildings this node sends to, over belts and pipes that are built.</summary>
    public IEnumerable<NetworkNodeInfo> Downstream(NetworkNodeInfo node) => Resolve(node.Ports.SelectMany(port => port.To).Where(end => end.Built != false));

    /// <summary>Buildings that send to this node, over belts and pipes that are built.</summary>
    public IEnumerable<NetworkNodeInfo> Upstream(NetworkNodeInfo node) => Resolve(node.Ports.SelectMany(port => port.From).Where(end => end.Built != false));

    /// <summary>Buildings this node will send to once what is placed between them is built: nothing moves yet.</summary>
    public IEnumerable<NetworkNodeInfo> PlacedDownstream(NetworkNodeInfo node) =>
        Resolve(node.Ports.SelectMany(port => port.To).Where(end => end.Built == false)).Except(Downstream(node));

    /// <summary>Buildings that will send to this node once what is placed between them is built.</summary>
    public IEnumerable<NetworkNodeInfo> PlacedUpstream(NetworkNodeInfo node) =>
        Resolve(node.Ports.SelectMany(port => port.From).Where(end => end.Built == false)).Except(Upstream(node));

    /// <summary>"placed, not built yet: to Unit storage (8244)", or empty when nothing placed is waiting.</summary>
    public string PlacedNote(NetworkNodeInfo node, bool downstream)
    {
        var placed = (downstream ? PlacedDownstream(node) : PlacedUpstream(node)).Select(other => other.Label).ToList();
        return placed.Count == 0 ? "" : $"placed, not built yet: {(downstream ? "to" : "from")} {string.Join(", ", placed)}";
    }

    /// <summary>Machines of a building group (same building and same recipes).</summary>
    public IEnumerable<NetworkNodeInfo> MachinesOf(string building, IReadOnlyCollection<string> recipes) => Nodes.Values.Where(node =>
        node.IsMachine && node.Building == building && node.Recipes!.Count == recipes.Count && node.Recipes.All(recipes.Contains));

    public string Describe(NetworkNodeInfo node, GameData data) => node.IsStorage
        ? $"{node.Label} [{(node.Product != null ? data.ProductName(node.Product) : "empty")} {Planner.Fmt(node.Stored)}/{Planner.Fmt(node.StorageCapacity)}, {Planner.Fmt(node.FillPct)}% full]"
        : node.Label + (node.Recipes!.Count > 0 ? $" [{string.Join(", ", node.Recipes)}]" : "");

    private IEnumerable<NetworkNodeInfo> Resolve(IEnumerable<LinkEnd> ends) =>
        ends.Select(end => Nodes.GetValueOrDefault(end.Id)).OfType<NetworkNodeInfo>().Distinct();
}
