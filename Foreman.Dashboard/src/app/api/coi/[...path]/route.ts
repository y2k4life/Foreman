import type { NextRequest } from "next/server"

import { mockResponse } from "@/lib/coi/mock"

// Read-only proxy to the game's web API, so the browser never needs CORS and the page works from any origin.
// Only GET, and only the read routes: the game's /api/v1/command route (which controls the game) is never reachable.
const GAME_API = process.env.COI_WEB_API ?? "http://127.0.0.1:3073"
const ALLOWED = ["api/v1/game-info", "api/v1/server-info", "api/v1/products", "api/v1/icons", "api/v1/mod/foreman"]

// Typed directly, not with the generated RouteContext: `npm run export` leaves this route out, so that type is missing there.
export async function GET(request: NextRequest, ctx: { params: Promise<{ path: string[] }> }) {
  const { path } = await ctx.params
  const route = path.join("/")
  if (!ALLOWED.some((prefix) => route === prefix || route.startsWith(prefix + "/"))) {
    return Response.json({ error: "route not allowed" }, { status: 403 })
  }

  if (process.env.COI_MOCK === "1") {
    return mockResponse(route, request.nextUrl.searchParams)
  }

  try {
    const upstream = await fetch(`${GAME_API}/${route}${request.nextUrl.search}`, {
      cache: "no-store",
      signal: AbortSignal.timeout(5000),
    })
    return new Response(upstream.body, {
      status: upstream.status,
      headers: {
        "content-type": upstream.headers.get("content-type") ?? "application/json",
        // Icons are keyed by session id (?v=), so the browser may keep them; data is always fresh.
        "cache-control": route.startsWith("api/v1/icons/") ? "private, max-age=86400" : "no-store",
      },
    })
  } catch {
    return Response.json(
      { error: "unreachable", message: `The game's web API at ${GAME_API} did not answer.` },
      { status: 502 },
    )
  }
}
