#!/usr/bin/env node
/**
 * One-shot Cursor agent bridge.
 * Usage: node run.mjs "<prompt>" "<cwd>"
 * Env: CURSOR_API_KEY
 * Prints one JSON line: { ok, text } | { ok:false, error }
 */
import { Agent, CursorAgentError } from "@cursor/sdk";

function reply(obj) {
  process.stdout.write(JSON.stringify(obj) + "\n");
}

async function main() {
  const prompt = process.argv[2] ?? "";
  const cwd = process.argv[3] || process.cwd();
  const apiKey = process.env.CURSOR_API_KEY;

  if (!apiKey) {
    reply({ ok: false, error: "Missing CURSOR_API_KEY" });
    process.exit(1);
  }
  if (!prompt.trim()) {
    reply({ ok: false, error: "Empty prompt" });
    process.exit(1);
  }

  try {
    const result = await Agent.prompt(prompt, {
      apiKey,
      model: { id: "composer-2.5" },
      local: { cwd },
    });

    if (result.status === "error") {
      reply({ ok: false, error: `Run failed: ${result.id ?? "unknown"}` });
      process.exit(2);
    }

    const text = typeof result.result === "string" ? result.result : String(result.result ?? "");
    reply({ ok: true, text });
    process.exit(0);
  } catch (err) {
    const message =
      err instanceof CursorAgentError
        ? err.message
        : err?.message ?? String(err);
    reply({ ok: false, error: message });
    process.exit(1);
  }
}

main();
