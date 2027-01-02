// The belt and pipe links between buildings, from /api/v1/mod/foreman/network. Goods only move over what is built:
// a belt placed but not built joins the ports in the game, yet nothing moves (found 2027-01-01), so it is kept apart.
// Tested in graph.test.ts.
import type { Network, NetworkNode } from "./types.ts"

export type Graph = {
  byId: Map<number, NetworkNode>
  /** Over belts and pipes that are built: where goods can go. */
  downstream: (n: NetworkNode) => NetworkNode[]
  upstream: (n: NetworkNode) => NetworkNode[]
  /** Placed but not built yet on the way: nothing moves until it is. */
  placedDownstream: (n: NetworkNode) => NetworkNode[]
  placedUpstream: (n: NetworkNode) => NetworkNode[]
}

export function graphOf(network: Network): Graph {
  const byId = new Map(network.nodes.map((n) => [n.id, n]))
  const resolve = (ids: number[]) => [...new Set(ids)].map((id) => byId.get(id)).filter((n): n is NetworkNode => !!n)
  const ends = (n: NetworkNode, side: "to" | "from", built: boolean) =>
    resolve(n.ports.flatMap((p) => p[side].filter((t) => (t.built !== false) === built).map((t) => t.id)))
  const placed = (n: NetworkNode, side: "to" | "from") => {
    const live = new Set(ends(n, side, true).map((x) => x.id))
    return ends(n, side, false).filter((x) => !live.has(x.id))
  }
  return {
    byId,
    downstream: (n) => ends(n, "to", true),
    upstream: (n) => ends(n, "from", true),
    placedDownstream: (n) => placed(n, "to"),
    placedUpstream: (n) => placed(n, "from"),
  }
}
