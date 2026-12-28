// What a machine group makes, from its recipes (Machines page, Makes column).
// Run with: npm test
import assert from "node:assert/strict"
import { test } from "node:test"

import { outputsByRecipe, productsMade } from "./recipe-outputs.ts"
import type { GameRecipe } from "./types.ts"

const recipe = (recipeId: string, outputs: string[]): GameRecipe => ({
  key: `Building:${recipeId}`,
  recipeId,
  building: "Building",
  inputs: [],
  outputs: outputs.map((product) => ({ product, quantity: 1 })),
})

const byRecipe = outputsByRecipe([
  recipe("ConstructionParts", ["Product_ConstructionParts"]),
  recipe("IronCasting", ["Product_Iron"]),
  recipe("SteamGenerationHeavyOil", ["Product_SteamHi", "Product_Exhaust"]),
  recipe("SteamGenerationLightOil", ["Product_SteamHi", "Product_Exhaust"]),
])

test("the main product of each recipe", () => {
  assert.deepEqual(productsMade(["ConstructionParts"], byRecipe), ["Product_ConstructionParts"])
  assert.deepEqual(productsMade(["ConstructionParts", "IronCasting"], byRecipe), ["Product_ConstructionParts", "Product_Iron"])
})

test("recipes with the same main product list it once", () => {
  assert.deepEqual(productsMade(["SteamGenerationHeavyOil", "SteamGenerationLightOil"], byRecipe), ["Product_SteamHi"])
})

test("no recipe or an unknown recipe makes nothing", () => {
  assert.deepEqual(productsMade([], byRecipe), [])
  assert.deepEqual(productsMade(["NotInGameData"], byRecipe), [])
})
