// Packs the advisor into repo/artifacts/foreman-advisor.mcpb for Claude Desktop.
// Run after publishing the exe (see CLAUDE.md): node mcpb/pack.mjs   (from repo/Foreman)
// The tool list in the bundle is read from the exe itself (MCP tools/list), so it always matches the code.
import { spawn, execFileSync } from "node:child_process"
import fs from "node:fs"
import path from "node:path"
import { fileURLToPath } from "node:url"

const here = path.dirname(fileURLToPath(import.meta.url))
const artifacts = path.resolve(here, "../../artifacts")
const exe = path.join(artifacts, "advisor", "Foreman.Advisor.exe")
const stage = path.join(artifacts, "mcpb-stage")
const output = path.join(artifacts, "foreman-advisor.mcpb")

if (!fs.existsSync(exe)) {
  console.error(`No ${exe}: publish the advisor first.`)
  process.exit(1)
}

/** Asks the exe for its tools over stdio. */
function listTools() {
  return new Promise((resolve, reject) => {
    const child = spawn(exe, [], { stdio: ["pipe", "pipe", "ignore"] })
    let out = ""
    child.stdout.on("data", (chunk) => {
      out += chunk
      const line = out.split("\n").find((l) => l.includes('"id":2'))
      if (line) {
        child.kill()
        resolve(JSON.parse(line).result.tools)
      }
    })
    child.on("error", reject)
    const send = (message) => child.stdin.write(JSON.stringify({ jsonrpc: "2.0", ...message }) + "\n")
    send({ id: 1, method: "initialize", params: { protocolVersion: "2025-06-18", capabilities: {}, clientInfo: { name: "pack", version: "1" } } })
    send({ method: "notifications/initialized" })
    send({ id: 2, method: "tools/list" })
    setTimeout(() => reject(new Error("The exe did not list its tools.")), 20000)
  })
}

const tools = await listTools()
const manifest = JSON.parse(fs.readFileSync(path.join(here, "manifest.json"), "utf8"))
// The first sentence of each description is enough for the install screen.
manifest.tools = tools.map((t) => ({ name: t.name, description: (t.description ?? "").split(/(?<=\.)\s/)[0] }))

fs.rmSync(stage, { recursive: true, force: true })
fs.mkdirSync(path.join(stage, "server"), { recursive: true })
fs.copyFileSync(exe, path.join(stage, "server", "Foreman.Advisor.exe"))
fs.copyFileSync(path.resolve(here, "../../LICENSE"), path.join(stage, "LICENSE"))
fs.copyFileSync(path.resolve(here, "../../THIRD-PARTY-NOTICES.md"), path.join(stage, "THIRD-PARTY-NOTICES.md"))
fs.writeFileSync(path.join(stage, "manifest.json"), JSON.stringify(manifest, null, 2))

const mcpb = (...args) => execFileSync("npx", ["-y", "@anthropic-ai/mcpb@2", ...args], { stdio: "inherit", shell: true })
mcpb("validate", path.join(stage, "manifest.json"))
mcpb("pack", stage, output)
fs.rmSync(stage, { recursive: true, force: true })
console.log(`${tools.length} tools -> ${output}`)
