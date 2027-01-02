import { test } from "node:test"
import assert from "node:assert/strict"

import { markerOf, routesOf } from "./world-map.ts"
import type { MainShip, WorldLocation } from "./types.ts"

const ship = { battleScore: 200, hp: 1000, maxHp: 1000, minOperableHp: 500, weapons: [{}] } as unknown as MainShip
const at = (l: Partial<WorldLocation>): WorldLocation => ({ id: 1, state: "Explored", x: 10, y: 20, ...l })

test("a hidden location gets no marker", () => {
  assert.equal(markerOf(at({ state: "Hidden", x: undefined, y: undefined }), 0, ship), undefined)
})

test("home, a repaired oil rig, a wreck to repair", () => {
  assert.equal(markerOf(at({ id: 0 }), 0, ship)?.icon, "home")
  const rig = markerOf(at({ site: { kind: "mine", name: "Oil rig", product: "Product_CrudeOil", repaired: true } }), 0, ship)
  assert.deepEqual([rig?.icon, rig?.tone], ["oilRig", "good"])
  const wreck = markerOf(at({ site: { kind: "cargoShipWreck", name: "Wreck", repaired: false } }), 0, ship)
  assert.deepEqual([wreck?.icon, wreck?.tone], ["wreck", "warning"])
})

test("an enemy shows before the site, coloured by the verdict", () => {
  const weak = markerOf(at({ site: { kind: "mine", name: "Coal mine", product: "Product_Coal" }, enemy: { known: true, battleScore: 50 } }), 0, ship)
  assert.deepEqual([weak?.icon, weak?.odds], ["enemy", "win"])
})

test("an unexplored location: a treasure once scanned, else a question mark", () => {
  assert.equal(markerOf(at({ state: "NotExplored", hasLoot: true }), 0, ship)?.icon, "treasure")
  assert.equal(markerOf(at({ state: "NotExplored" }), 0, ship)?.icon, "unknown")
})

test("a route is drawn only between placed markers", () => {
  const markers = [markerOf(at({ id: 1 }), 0, ship)!, markerOf(at({ id: 2 }), 0, ship)!]
  assert.deepEqual(routesOf([{ from: 1, to: 2 }, { from: 2, to: 3 }], markers).map((r) => r.key), ["1-2"])
})
