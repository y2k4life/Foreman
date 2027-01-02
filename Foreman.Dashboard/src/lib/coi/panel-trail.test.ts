import { test } from "node:test"
import assert from "node:assert/strict"

import { crumbsOf, itemOfParam, panelKey, trailAfter, trailForParam, type PanelItem } from "./panel-trail.ts"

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

test("a panel key in the URL reads back as the thing it names", () => {
  const nameOf = (id: string) => `name of ${id}`
  const machine: PanelItem = { kind: "machine", building: "AssemblyElectrifiedT2", recipes: ["CpAssemblySteel"], name: "Assembly III" }
  assert.deepEqual(itemOfParam(panelKey(machine), nameOf), { ...machine, name: "name of AssemblyElectrifiedT2" })
  assert.deepEqual(itemOfParam("product:Product_Iron", nameOf), { kind: "product", id: "Product_Iron", name: "name of Product_Iron" })
  assert.deepEqual(itemOfParam("storage:806", nameOf), { kind: "storage", id: 806, name: "Storage" })
  assert.deepEqual(itemOfParam("storages:", nameOf), { kind: "storages", product: undefined, name: "Nothing assigned" })
  assert.deepEqual(itemOfParam("machine:Boiler|", nameOf), { kind: "machine", building: "Boiler", recipes: [], name: "name of Boiler" })
})

test("a key that names nothing opens nothing", () => {
  for (const key of [null, "", "iron", "storage:abc", "product:", "machine:|x", "farm:1"]) assert.equal(itemOfParam(key, (id) => id), undefined)
})

test("the URL's panel moves the trail: Back cuts it, a new key adds one, none closes it", () => {
  const iron: PanelItem = { kind: "product", id: "Product_Iron", name: "Iron" }
  const storage: PanelItem = { kind: "storage", id: 806, name: "Iron storage" }
  const itemOf = (key: string) => itemOfParam(key, (id) => id)
  assert.deepEqual(trailForParam([iron, storage], "product:Product_Iron", itemOf), [iron])
  assert.deepEqual(trailForParam([iron], "storage:806", itemOf).map(panelKey), ["product:Product_Iron", "storage:806"])
  assert.deepEqual(trailForParam([iron, storage], null, itemOf), [])
  assert.deepEqual(trailForParam([iron], "nonsense", itemOf), [])
})
