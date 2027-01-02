using Foreman.Application.Domain.Network;

namespace Foreman.Advisor.Extensions;

internal static class NetworkExtensions
{
    extension(NetworkNodeInfo node)
    {
        /// <summary>"Name (id)", using the name the player gave the building in game when there is one.</summary>
        public string Label => Labels.Of(node.Title, node.Name, node.Id);

        public bool IsStorage => node.Kind == "storage";

        public bool IsMachine => node.Kind == "machine";

        public double Stored => node.Quantity ?? 0;

        public double StorageCapacity => node.Capacity ?? 0;

        public double FillPct => node.StorageCapacity > 0 ? 100 * node.Stored / node.StorageCapacity : 0;

        /// <summary>Any belt or pipe placed on its ports, built or not.</summary>
        public bool HasLinks => node.Ports.Any(port => port.To.Count > 0 || port.From.Count > 0);

        /// <summary>False while the building itself is placed but not built.</summary>
        public bool IsBuilt => node.Built != false;
    }

    extension(BalancerInfo balancer)
    {
        public string Label => Labels.Of(balancer.Title, balancer.Name, balancer.Id);
    }

    extension(BalancerPortInfo port)
    {
        public bool IsOutput => port.Side == "out";
    }
}
