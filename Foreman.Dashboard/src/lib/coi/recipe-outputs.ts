import type { GameRecipe } from "./types.ts"

/** Each recipe id's output products, in the game's order (the main product first), from the /recipes game data. */
export function outputsByRecipe(recipes: GameRecipe[] | undefined): Map<string, string[]> {
  const map = new Map<string, string[]>()
  for (const r of recipes ?? []) {
    if (!map.has(r.recipeId)) map.set(r.recipeId, r.outputs.map((o) => o.product))
  }
  return map
}

/** What a machine group makes: the main product of each of its recipes, each once. */
export function productsMade(recipeIds: string[], byRecipe: Map<string, string[]>): string[] {
  return [...new Set(recipeIds.flatMap((id) => byRecipe.get(id)?.slice(0, 1) ?? []))]
}
