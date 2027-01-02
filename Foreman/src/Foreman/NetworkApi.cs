using System.Collections.Generic;
using System.Linq;
using Foreman.Application.Domain.Network;
using Foreman.Application.Http;
using Mafi;
using Mafi.Collections.ImmutableCollections;
using Mafi.Core.Buildings.Storages;
using Mafi.Core.Entities;
using Mafi.Core.Entities.Static;
using Mafi.Core.Factory.Lifts;
using Mafi.Core.Factory.Machines;
using Mafi.Core.Factory.Transports;
using Mafi.Core.Factory.Zippers;
using Mafi.Core.Ports;
using Mafi.Core.Ports.Io;
using Mafi.Core.WebApi;

namespace Foreman;

/// <summary>
/// Read-only route with the base's connection network: every building with ports (machines, storages, depots,
/// settlement modules...) and what its ports reach through belts, pipes, lifts and balancers. Transports are
/// passed through along their flow direction (belts run from their input to their output port), so "to" and
/// "from" are real flow. Storages also report their contents.
/// </summary>
internal sealed class NetworkApi
{
    private readonly IEntitiesManager _entities;

    public NetworkApi(IEntitiesManager entities)
    {
        _entities = entities;
    }

    internal static bool IsTransport(IEntityWithPorts e) => e is Transport || e is Lift || e is Zipper || e is MiniZipper;

    [WebRoute("/api/v1/mod/foreman/network", WebRouteStage.Sim, "GET",
        "Foreman: every building with ports and, following the flow direction of belts, pipes, lifts and balancers, " +
        "which buildings each port sends to ('to') and receives from ('from'). Machines include recipes, storages their " +
        "product, quantity and capacity. Transports themselves are left out.")]
    private WebRouteResponse Network(WebRouteRequest request)
    {
        RouteTimer timer = RouteTimer.Start();

        if (!request.TryCheckParameters(ImmutableArray<string>.Empty, out WebRouteResponse error))
        {
            return error;
        }

        var all = _entities.GetAllEntitiesOfType<IEntityWithPorts>().ToList();
        var nodes = new List<NetworkNodeInfo>();
        foreach (IEntityWithPorts e in all.Where(x => !IsTransport(x)))
        {
            var node = new NetworkNodeInfo
            {
                Id = e.Id.Value,
                Building = e.Prototype.Id.Value,
                Name = e.Prototype.Strings.Name.TranslatedString,
                Kind = e is Machine ? "machine" : e is StorageBase ? "storage" : "other",
                Built = NotBuiltYet(e) ? false : null,
                // The name the player gave the building in game, if any.
                Title = e is IObjectWithCustomTitle t && t.CustomTitle.HasValue && !string.IsNullOrWhiteSpace(t.CustomTitle.Value)
                    ? t.CustomTitle.Value : null,
            };
            if (e is Machine m)
            {
                node.Recipes = m.RecipesAssigned.AsEnumerable().Select(r => r.Id.Value).OrderBy(x => x).ToList();
            }

            if (e is StorageBase s && s.Buffer.HasValue)
            {
                var buffer = s.Buffer.Value;
                node.Product = buffer.Quantity.Value > 0 || buffer.Product != null ? buffer.Product?.Id.Value : null;
                node.Quantity = buffer.Quantity.Value;
                node.Capacity = buffer.Capacity.Value;
            }

            foreach (IoPort p in e.Ports)
            {
                if (!p.ConnectedPort.HasValue)
                {
                    continue;
                }
                // Output ports only send, input ports only receive, "any" ports (storages) can do both.
                node.Ports.Add(new PortInfo
                {
                    Name = p.Name.ToString(),
                    Type = TypeName(p.Type),
                    To = p.Type == IoPortType.Input ? new List<LinkEnd>() : Follow(p, forward: true),
                    From = p.Type == IoPortType.Output ? new List<LinkEnd>() : Follow(p, forward: false),
                });
            }

            nodes.Add(node);
        }

        // Balancers: which side each port is on, which ports have priority, and the buildings each port reaches.
        var balancers = new List<BalancerInfo>();
        foreach (Zipper z in all.OfType<Zipper>())
        {
            var info = new BalancerInfo
            {
                Id = z.Id.Value,
                Name = z.Prototype.Strings.Name.TranslatedString,
                Title = z.CustomTitle.HasValue && !string.IsNullOrWhiteSpace(z.CustomTitle.Value) ? z.CustomTitle.Value : null,
                Paused = z.IsPaused,
                EvenInputs = z.ForceEvenInputs,
                EvenOutputs = z.ForceEvenOutputs,
            };
            var prioritized = z.IsPortPrioritizedArray;
            for (int i = 0; i < z.Ports.Length; i++)
            {
                IoPort p = z.Ports[i];
                if (!p.IsConnected)
                {
                    continue;
                }

                bool output = p.IsConnectedAsOutput;
                info.Ports.Add(new BalancerPortInfo
                {
                    Name = p.Name.ToString(),
                    Side = output ? "out" : "in",
                    Priority = i < prioritized.Length && prioritized[i],
                    Ends = Follow(p, forward: output),
                });
            }

            balancers.Add(info);
        }

        return RouteJson.Response(new NetworkResponse { Nodes = nodes, Balancers = balancers }, timer);
    }

    /// <summary>
    /// Walks from a building's port along the flow: forward goes in at a transport's input and out of its outputs
    /// (belts run start to end), backward the other way. Balancers and connectors have "any" ports, which are
    /// passed in both directions. Stops at the first non-transport on each branch.
    /// </summary>
    internal static List<LinkEnd> Follow(IoPort start, bool forward)
    {
        IoPortType exit = forward ? IoPortType.Output : IoPortType.Input;
        var found = new Dictionary<string, LinkEnd>();
        // A port is walked once with everything built so far and once past something unbuilt, so an end reached both
        // ways counts as built.
        var seen = new HashSet<long>();
        var queue = new Queue<(IoPort Port, bool Built)>();
        queue.Enqueue((start, true));
        while (queue.Count > 0)
        {
            (IoPort from, bool builtSoFar) = queue.Dequeue();
            if (!from.ConnectedPort.HasValue)
            {
                continue;
            }

            IoPort entry = from.ConnectedPort.Value;
            IEntityWithPorts owner = entry.OwnerEntity;
            if (owner.Id == start.OwnerEntity.Id)
            {
                continue;
            }

            bool built = builtSoFar && !NotBuiltYet(owner);
            if (!IsTransport(owner))
            {
                // A building at the end; it must accept that direction.
                if (entry.Type == IoPortType.Any || entry.Type != exit)
                {
                    string key = owner.Id.Value + ":" + entry.Name;
                    if (!found.TryGetValue(key, out LinkEnd? end) || (built && end.Built == false))
                    {
                        found[key] = new LinkEnd { Id = owner.Id.Value, Port = entry.Name.ToString(), Type = TypeName(entry.Type), Built = built ? null : false };
                    }
                }

                continue;
            }

            if (!seen.Add(((long)owner.Id.Value * 32 + entry.PortIndex) * 2 + (built ? 1 : 0)))
            {
                continue;
            }

            foreach (IoPort p in owner.Ports)
            {
                if (p.PortIndex != entry.PortIndex && (p.Type == exit || p.Type == IoPortType.Any))
                {
                    queue.Enqueue((p, built));
                }
            }
        }

        return found.Values.ToList();
    }

    /// <summary>Placed but not built yet: nothing moves through it (being upgraded or taken down is not this).</summary>
    internal static bool NotBuiltYet(IEntityWithPorts e) =>
        e is IStaticEntity s && (s.ConstructionState == ConstructionState.InConstruction || s.ConstructionState == ConstructionState.NotInitialized);

    private static string TypeName(IoPortType t) => t == IoPortType.Input ? "input" : t == IoPortType.Output ? "output" : "any";
}
