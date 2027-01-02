import { test } from "node:test"
import assert from "node:assert/strict"

import type { StorageView } from "./derive"
import { storageGroupsOf } from "./storage-groups.ts"

const storage = (id: number, building: string, product: string | undefined, quantity: number, status: StorageView["status"]): StorageView => ({
  node: { id, building, name: "Storage", kind: "storage", product, quantity, capacity: building.endsWith("T2") ? 500 : 200, ports: [] },
  fill: 0,
  status,
  fedBy: [],
  feeds: [],
  placedFrom: [],
  placedTo: [],
  trucksOnly: true,
})

test("storages holding the same product are one group, with totals and counts", () => {
  const [coal] = storageGroupsOf([
    storage(1, "StorageLoose", "Product_Coal", 200, "full"),
    storage(2, "StorageLoose", "Product_Coal", 0, "empty"),
    storage(3, "StorageLooseT2", "Product_Coal", 300, "ok"),
  ])
  assert.equal(coal.product, "Product_Coal")
  assert.equal(coal.quantity, 500)
  assert.equal(coal.capacity, 900)
  assert.equal(Math.round(coal.fill), 56)
  assert.deepEqual(coal.counts, { empty: 1, full: 1, low: 0, ok: 1 })
  assert.equal(coal.kind, "Loose")
  assert.deepEqual(coal.tiers, [[1, 2], [2, 1]])
  assert.equal(coal.portLimitPerMinute, 400 + 400 + 900)
})

test("inside a group, trouble comes first: empty, full, low, then the rest", () => {
  const [group] = storageGroupsOf([
    storage(5, "StorageUnit", "Product_Iron", 100, "ok"),
    storage(4, "StorageUnit", "Product_Iron", 200, "full"),
    storage(6, "StorageUnit", "Product_Iron", 0, "empty"),
  ])
  assert.deepEqual(group.storages.map((s) => s.node.id), [6, 4, 5])
})

test("storages with nothing assigned are a group of their own", () => {
  const groups = storageGroupsOf([storage(7, "StorageUnit", undefined, 0, "empty"), storage(8, "StorageFluid", "Product_Water", 50, "ok")])
  assert.equal(groups.length, 2)
  assert.equal(groups.find((g) => !g.product)?.storages.length, 1)
})
