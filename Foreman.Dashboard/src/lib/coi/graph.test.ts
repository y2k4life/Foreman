import { test } from "node:test"
import assert from "node:assert/strict"

import { graphOf } from "./graph.ts"
import type { Network } from "./types.ts"

// In game 2027-01-01: Assembly I (8242) -> Flat conveyor I (8245, placed, not built) -> Unit storage (8244).
const network = (built: boolean): Network => ({
  nodes: [
    { id: 8242, building: "AssemblyManual", name: "Assembly I", kind: "machine", ports: [{ name: "X", type: "output", to: [{ id: 8244, port: "A", type: "input", ...(built ? {} : { built: false }) }], from: [] }] },
    { id: 8244, building: "StorageUnit", name: "Unit storage", kind: "storage", ports: [{ name: "A", type: "input", to: [], from: [{ id: 8242, port: "X", type: "output", ...(built ? {} : { built: false }) }] }] },
  ],
  balancers: [],
})

test("a belt placed but not built is not a link, it is placed", () => {
  const g = graphOf(network(false))
  const assembly = g.byId.get(8242)!
  assert.deepEqual(g.downstream(assembly), [])
  assert.deepEqual(g.placedDownstream(assembly).map((n) => n.id), [8244])
  assert.deepEqual(g.placedUpstream(g.byId.get(8244)!).map((n) => n.id), [8242])
})

test("a built belt is a link with nothing placed", () => {
  const g = graphOf(network(true))
  const assembly = g.byId.get(8242)!
  assert.deepEqual(g.downstream(assembly).map((n) => n.id), [8244])
  assert.deepEqual(g.placedDownstream(assembly), [])
})
