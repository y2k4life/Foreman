import { test } from "node:test"
import assert from "node:assert/strict"

import { crumbsOf, panelKey, trailAfter, type PanelItem } from "./panel-trail.ts"

const steel: PanelItem = { kind: "product", id: "Product_Steel", name: "Steel" }
const parts: PanelItem = { kind: "product", id: "Product_MechanicalParts", name: "Mechanical Parts" }
const assembly: PanelItem = { kind: "machine", building: "AssemblyElectrified", recipes: ["MechPartsT3"], name: "Assembly III" }

test("a new thing is one step further", () => {
  assert.deepEqual(trailAfter<PanelItem>([steel], assembly), [steel, assembly])
})

test("a loop goes back instead of growing", () => {
  assert.deepEqual(trailAfter<PanelItem>([steel, assembly, parts], steel), [steel])
  assert.deepEqual(trailAfter<PanelItem>([steel, assembly, parts], assembly), [steel, assembly])
})

test("the thing already shown stays alone at the end", () => {
  assert.deepEqual(trailAfter<PanelItem>([steel, assembly], assembly), [steel, assembly])
})

test("a machine group is the same whatever the order of its recipes", () => {
  const a: PanelItem = { kind: "machine", building: "B", recipes: ["r1", "r2"], name: "B" }
  const b: PanelItem = { kind: "machine", building: "B", recipes: ["r2", "r1"], name: "B" }
  assert.equal(panelKey(a), panelKey(b))
})

test("a long trail keeps its first and last three crumbs", () => {
  const trail = ["a", "b", "c", "d", "e", "f"]
  assert.deepEqual(crumbsOf(trail), [{ item: "a", index: 0 }, "gap", { item: "d", index: 3 }, { item: "e", index: 4 }, { item: "f", index: 5 }])
  assert.equal(crumbsOf(["a", "b", "c", "d"]).length, 4)
})

test("a storage is the same storage by its id, whatever its name", () => {
  const trail = trailAfter<PanelItem>([{ kind: "storage", id: 806, name: "Iron storage" }, { kind: "product", id: "Product_Iron", name: "Iron" }], {
    kind: "storage",
    id: 806,
    name: "Storage",
  })
  assert.deepEqual(trail.map(panelKey), ["storage:806"])
})
