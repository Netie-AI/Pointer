"use strict";
/**
 * Runs the real hands/core.cs on a pretend desk (fake.cs), with whichever .NET this machine has:
 * Windows PowerShell on Windows, else pwsh, else mono. With none it throws: a skipped guard is a failed one.
 */
const { execFileSync, spawnSync } = require("child_process");
const fs = require("fs");
const os = require("os");
const path = require("path");

const HANDS = path.join(__dirname, "..", "..", "hands");
const has = (cmd, args) => spawnSync(cmd, args, { stdio: "ignore" }).status === 0;

function shell() {
  if (process.platform === "win32") return "powershell.exe";
  return has("pwsh", ["-NoProfile", "-Command", "exit 0"]) ? "pwsh" : null;
}

const lit = (p) => `'${p.replace(/'/g, "''")}'`;

let made = null;
/** @param {string} [core] another copy of core.cs, for proving that a guard can fail */
function fakeHost(core) {
  const src = core || path.join(HANDS, "core.cs");
  if (!core && made) return made;
  const fake = path.join(__dirname, "fake.cs");
  let out;
  if (has("mcs", ["--version"]) && has("mono", ["--version"])) {
    const exe = path.join(fs.mkdtempSync(path.join(os.tmpdir(), "hands-")), "fake.exe");
    execFileSync("mcs", ["-langversion:5", `-out:${exe}`, src, fake], { stdio: "pipe" });
    out = { command: "mono", args: [exe], what: "mono" };
  } else if (shell()) {
    const code = `$ErrorActionPreference='Stop'; Add-Type -IgnoreWarnings -LiteralPath ${lit(src)},${lit(fake)}; [Netie.Hands.FakeDesk]::Main()`;
    out = { command: shell(), args: ["-NoProfile", "-NonInteractive", "-InputFormat", "None", "-Command", code], what: shell() };
  } else throw new Error("no .NET here to run hands/core.cs: install mono-mcs and mono-runtime, or PowerShell");
  if (!core) made = out;
  return out;
}

module.exports = { HANDS, fakeHost, shell, has };
