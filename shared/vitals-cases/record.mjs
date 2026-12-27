// Records a running game for the vitals scorecard, hands-off: once a game day it saves what the chain run-out was
// given (/api/v1/mod/foreman/vitals/inputs: each stock, its makers and their inputs, the level given and shown), so
// the scorecard can run the rule again on a real game (Scorecard/SavedRecording.cs).
//
//   node record.mjs <name> [host]      then play; Ctrl+C stops it. The file is complete after every save.
//
// Writes <name>.recording.json.gz beside this script. Paused days are skipped (the game day does not move). The use
// and stock by month change only when a month ends: a day repeats them only when they changed (the reader carries
// them forward). Building and product names only: no player text.
import { writeFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { gzipSync } from "node:zlib";

const name = process.argv[2];
const host = process.argv[3] ?? "http://localhost:3073";
if (!name || !/^[a-z0-9-]+$/.test(name)) {
  console.error("usage: node record.mjs <name> [host]   (name: lower-case letters, digits and dashes)");
  process.exit(1);
}

const url = `${host}/api/v1/mod/foreman/vitals/inputs`;
const file = join(dirname(fileURLToPath(import.meta.url)), `${name}.recording.json.gz`);
const recording = {
  note: "Recorded by record.mjs: one entry a game day, oldest first. usedMonths and storedMonths are left out when unchanged since the stock's last entry.",
  name,
  days: [],
};

/** The months last written for each stock, to leave out the ones that did not change. */
const lastMonths = new Map();
let lastDay = null;
let lastSpeed = 1;
let unsaved = 0;

function save() {
  writeFileSync(file, gzipSync(JSON.stringify(recording)));
  unsaved = 0;
}

function compact(stock) {
  const months = JSON.stringify([stock.usedMonths, stock.storedMonths ?? null]);
  if (lastMonths.get(stock.key) === months) {
    const { usedMonths, storedMonths, ...rest } = stock;
    return rest;
  }

  lastMonths.set(stock.key, months);
  return stock;
}

async function read() {
  const response = await fetch(url);
  if (!response.ok) {
    throw new Error(`HTTP ${response.status}`);
  }

  const body = await response.json();
  if (body.error) {
    throw new Error(body.error);
  }

  return body;
}

process.on("SIGINT", () => {
  save();
  console.log(`\nsaved ${recording.days.length} game days to ${file}`);
  process.exit(0);
});

console.log(`recording ${url} to ${file}; Ctrl+C stops`);
for (;;) {
  try {
    const now = await read();
    lastSpeed = now.speed || 1;
    if (!now.paused && now.gameDay !== lastDay) {
      lastDay = now.gameDay;
      recording.days.push({ ...now, note: undefined, stocks: now.stocks.map(compact) });
      unsaved++;
      if (recording.days.length % 30 === 0) {
        console.log(`${recording.days.length} game days (year ${now.year}, month ${now.month})`);
      }

      if (unsaved >= 10) {
        save();
      }
    }
  } catch (error) {
    console.error(`waiting for the game: ${error.message}`);
    await new Promise((resolve) => setTimeout(resolve, 5000));
  }

  // A game day is 2 real seconds at 1x: read 3 times a day so none is missed.
  await new Promise((resolve) => setTimeout(resolve, Math.max(100, 600 / Math.max(1, lastSpeed))));
}
