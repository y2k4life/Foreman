import { test } from "node:test"
import assert from "node:assert/strict"

import { storageInfo, storageLabel } from "./storage-info.ts"

test("tier I has no suffix in its id", () => {
  assert.deepEqual(storageInfo("StorageUnit"), { kind: "Unit", tier: 1, portLimitPerMinute: 400, powerKw: 4 })
  assert.equal(storageLabel(storageInfo("StorageUnit")), "Unit storage I")
})

test("higher tiers take more a minute and draw more power", () => {
  assert.deepEqual(storageInfo("StorageLooseT3"), { kind: "Loose", tier: 3, portLimitPerMinute: 1800, powerKw: 16 })
  assert.deepEqual(storageInfo("StorageUnitT4"), { kind: "Unit", tier: 4, portLimitPerMinute: 3600, powerKw: 24 })
})

test("fluid storages draw no power", () => {
  assert.deepEqual(storageInfo("StorageFluidT2"), { kind: "Fluid", tier: 2, portLimitPerMinute: 900, powerKw: 0 })
})

test("another storage building has no known limits", () => {
  assert.deepEqual(storageInfo("NuclearWasteStorage"), { kind: "Other", tier: 1, powerKw: 0 })
  assert.equal(storageLabel(storageInfo("NuclearWasteStorage")), "Storage")
})
