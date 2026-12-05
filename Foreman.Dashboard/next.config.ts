import type { NextConfig } from "next";

// `npm run export` builds the dashboard as plain files that the Foreman mod serves from the game's own web server at
// http://localhost:3073/foreman. Nothing runs on a server then: the pages read the game's routes from the same origin,
// so the proxy (src/app/api/coi, a .ts route) is left out. `npm run dev`, `build` and `start` keep the proxy and
// COI_MOCK=1. npm names the running script in npm_lifecycle_event, so no extra package is needed to set a variable.
const exporting = process.env.npm_lifecycle_event === "export";

const nextConfig: NextConfig = {
  // Partial prerendering (which cacheComponents turns on) needs a server, so the export leaves both off.
  cacheComponents: !exporting,
  partialPrefetching: !exporting,
  ...(exporting && {
    output: "export",
    basePath: "/foreman",
    distDir: "out",
    // Only .tsx files become pages and routes, which drops the .ts proxy route.
    pageExtensions: ["tsx"],
  }),
  env: {
    // Where the browser reads the game's routes: the game itself, or this app's proxy.
    COI_BASE: exporting ? "" : "/api/coi",
  },
  turbopack: {
    rules: {
      "*.css": {
        loaders: ["@tailwindcss/turbopack"],
        as: "*.css",
      },
    },
  },
};

export default nextConfig;
