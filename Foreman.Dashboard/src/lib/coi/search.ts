/**
 * The search every table uses, forgiving the way people type a name they half remember. Each word typed must match one
 * of the row's texts by any of:
 * - the start of a word (`cons parts` finds Construction Parts), or anywhere in the text (`#811`, `trolysis`);
 * - initials of words in a row (`cp` finds Construction Parts);
 * - one typo in a word of 4 letters or more (`coper` finds Copper);
 * - a number written either way (`2` and `ii` find Construction Parts II).
 * Letters and digits typed together are two words (`cp2` is `cp 2`). A number goes with the word typed before it: in
 * `cons parts 3` the 3 must be in Construction Parts III, not in the building's name Assembly III.
 */
export function matches(query: string, ...texts: (string | null | undefined)[]): boolean {
  const typed = wordsOf(query)
  if (typed.length === 0) return true
  const kept = texts.filter((t): t is string => !!t)
  const haystack = kept.join(" ").toLowerCase()
  const phrases = kept.map(wordsOf)
  return typed.every((w, i) => {
    const before = typed[i - 1]
    if (/^\d+$/.test(w) && before && !/^\d+$/.test(before)) {
      return phrases.some((words) => matchesWord(before, words) && words.includes(w))
    }
    return haystack.includes(w) || phrases.some((words) => matchesWord(w, words))
  })
}

const ROMAN: Record<string, string> = { i: "1", ii: "2", iii: "3", iv: "4", v: "5", vi: "6", vii: "7", viii: "8", ix: "9", x: "10" }

/** Lower case words, split at anything but letters and digits and between letters and digits, roman numbers as digits. */
function wordsOf(text: string): string[] {
  return (text.toLowerCase().match(/[a-z]+|\d+/g) ?? []).map((w) => ROMAN[w] ?? w)
}

function matchesWord(typed: string, words: string[]): boolean {
  if (words.some((w) => w.startsWith(typed))) return true
  if (/^[a-z]{2,}$/.test(typed) && hasInitials(typed, words)) return true
  return typed.length >= 4 && /^[a-z]+$/.test(typed) && words.some((w) => nearPrefix(typed, w))
}

/** `cp` in Construction Parts: the letters are the first letters of words that follow each other. */
function hasInitials(typed: string, words: string[]): boolean {
  const initials = words.map((w) => w[0]).join("")
  return initials.includes(typed)
}

/** One letter wrong, missing, extra or swapped against the start of the word. */
function nearPrefix(typed: string, word: string): boolean {
  for (let length = typed.length - 1; length <= typed.length + 1; length++) {
    if (length > word.length) break
    if (distance(typed, word.slice(0, length)) <= 1) return true
  }
  return false
}

/** Edits from one to the other (insert, delete, change, or swap two letters side by side). */
function distance(a: string, b: string): number {
  const d = Array.from({ length: a.length + 1 }, (_, i) => Array.from({ length: b.length + 1 }, (_, j) => (i === 0 ? j : j === 0 ? i : 0)))
  for (let i = 1; i <= a.length; i++) {
    for (let j = 1; j <= b.length; j++) {
      const cost = a[i - 1] === b[j - 1] ? 0 : 1
      d[i][j] = Math.min(d[i - 1][j] + 1, d[i][j - 1] + 1, d[i - 1][j - 1] + cost)
      if (i > 1 && j > 1 && a[i - 1] === b[j - 2] && a[i - 2] === b[j - 1]) d[i][j] = Math.min(d[i][j], d[i - 2][j - 2] + 1)
    }
  }
  return d[a.length][b.length]
}
