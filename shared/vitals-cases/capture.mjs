// Captures the vitals stocks of the running save for the scorecard's backtest
// (Foreman/test/Foreman.Application.Tests/Scorecard).
//
//   node capture.mjs <name> [host]
//
// Needs the game running with web_api_start. Writes <name>.json beside this script: each food, fuel and maintenance
// stock with its last 120 game months of made, used and stored, and the last 120 game days of whatever the game keeps
// by day (the stock; made and used are kept by month only), as the game recorded them.
// Only numbers and the game's product ids: no building names or other player text.

import { writeFile } from "node:fs/promises";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

const name = process.argv[2];
const host = process.argv[3] ?? "http://localhost:3073";
if (!name || !/^[a-z0-9-]+$/.test(name)) {
  console.error("usage: node capture.mjs <name> [host]   (name: lower-case letters, digits and dashes)");
  process.exit(1);
}

const base = `${host}/api/v1/mod/foreman`;

async function get(path) {
  const response = await fetch(`${base}${path}`);
  if (!response.ok) {
    throw new Error(`${path}: HTTP ${response.status}`);
  }

  const body = await response.json();
  if (body.error) {
    throw new Error(`${path}: ${body.error}`);
  }

  return body;
}

const vitals = await get("/vitals");
const foods = vitals.foods.filter((food) => food.peopleDaysPerUnit > 0);
const fuel = vitals.demands.filter((demand) => demand.area === "FUEL" && demand.stock?.product);
const maintenance = vitals.demands.filter((demand) => demand.area === "MAINTENANCE" && demand.stock?.product);

const productIds = [...new Set([...foods.map((food) => food.product), ...fuel.map((demand) => demand.stock.product)])];
const query = productIds.length > 0 ? `&products=${productIds.map(encodeURIComponent).join(",")}` : "";
const months = await get(`/history?range=months${query}`);
const days = await get(`/history?range=days${query}`);

/** made, used and stored of one subject, from the series with those keys. */
function seriesOf(history, group, subject, keys) {
  const value = (key) => history.series.find((s) => s.id === `${group}.${subject}.${key}`)?.values ?? [];
  return { made: value(keys[0]), used: value(keys[1]), stored: value(keys[2]) };
}

const productKeys = ["made", "used", "stored"];
const maintenanceKeys = ["produced", "consumed", "stock"];
const stocks = [
  ...foods.map((food) => ({
    product: food.product,
    kind: "food",
    peopleDaysPerUnit: food.peopleDaysPerUnit,
    storedNow: food.stored,
    months: seriesOf(months, "product", food.product, productKeys),
    days: seriesOf(days, "product", food.product, productKeys),
  })),
  ...fuel.map((demand) => ({
    product: demand.stock.product,
    kind: "fuel",
    storedNow: demand.stock.now,
    months: seriesOf(months, "product", demand.stock.product, productKeys),
    days: seriesOf(days, "product", demand.stock.product, productKeys),
  })),
  ...maintenance.map((demand) => ({
    product: demand.stock.product,
    kind: "maintenance",
    storedNow: demand.stock.now,
    capacity: demand.stock.capacity,
    months: seriesOf(months, "maintenance", demand.stock.product, maintenanceKeys),
    // The game keeps maintenance pools month by month only.
    days: seriesOf(days, "maintenance", demand.stock.product, maintenanceKeys),
  })),
];

const capture = {
  note: "Captured by capture.mjs. Series are oldest first and end with the last finished month or day; stored is the most in the period.",
  now: months.now,
  speed: vitals.speedUsed,
  stocks,
};

const file = join(dirname(fileURLToPath(import.meta.url)), `${name}.json`);
await writeFile(file, `${JSON.stringify(capture, null, 1)}\n`);
console.log(`${file}: ${stocks.length} stocks (${stocks.map((s) => s.product).join(", ")})`);
