import { test } from "node:test"
import assert from "node:assert/strict"

import { matches } from "./search.ts"

test("an empty search keeps every row", () => {
  assert.equal(matches("  ", "Metal caster"), true)
})

test("each word matches the start of a word, in any of the texts", () => {
  assert.equal(matches("cons parts", "Assembly III", "Construction Parts"), true)
  assert.equal(matches("copper", "Metal caster", "Copper"), true)
  assert.equal(matches("copper steel", "Metal caster", "Copper"), false)
})

test("text anywhere still matches, so ids and word middles work as before", () => {
  assert.equal(matches("#811", "#811 Assembly III"), true)
  assert.equal(matches("trolysis", "Copper electrolysis"), true)
})

test("one typo in a word of 4 letters or more", () => {
  assert.equal(matches("coper", "Copper"), true)
  assert.equal(matches("cpoper", "Copper"), true)
  assert.equal(matches("coopper", "Copper"), true)
  assert.equal(matches("cpr", "Copper"), false)
  assert.equal(matches("coal", "Copper"), false)
})

test("initials of words that follow each other", () => {
  assert.equal(matches("cp", "Construction Parts"), true)
  assert.equal(matches("pc", "Construction Parts"), false)
})

test("numbers either way, and digits typed against letters split", () => {
  assert.equal(matches("cp2", "Construction Parts II"), true)
  assert.equal(matches("cp ii", "Construction Parts II"), true)
  assert.equal(matches("cons parts 3", "Construction Parts III"), true)
  assert.equal(matches("cp2", "Construction Parts"), false)
  assert.equal(matches("cp2", "Construction Parts III"), false)
})

test("a number goes with the word before it, not with another text of the row", () => {
  assert.equal(matches("cons parts 3", "Assembly III", "Construction Parts"), false)
  assert.equal(matches("cons parts 3", "Assembly III", "Construction Parts III"), true)
  assert.equal(matches("assembly 3", "Assembly III", "Construction Parts"), true)
  assert.equal(matches("811", "#811 Assembly III"), true)
})
