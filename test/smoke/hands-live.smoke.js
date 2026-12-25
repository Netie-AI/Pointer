"use strict";
/**
 * Real Windows, real apps: runs hands/SelfTest.cmd exactly as a person would and reads its report.
 * The self test checks the file Notepad saved and the number Calculator shows, not what the host claims.
 * Then the way Pointer uses it: start an app and write in it as one step, through hands/client.js.
 */
const assert = require("assert");
const { execFileSync, spawnSync } = require("child_process");
const fs = require("fs");
const os = require("os");
const path = require("path");
const { createHands } = require("../../hands/client");

const ROOT = path.join(__dirname, "..", "..");

(async () => {
  if (process.platform !== "win32") throw new Error("hands-live needs Windows");
  const out = path.join(fs.mkdtempSync(path.join(os.tmpdir(), "hands live ")), "Cortex Demo"); // a space, as on the laptop
  const run = spawnSync("cmd.exe", ["/d", "/s", "/c", `""${path.join(ROOT, "hands", "SelfTest.cmd")}" "${out}""`], {
    encoding: "utf8",
    timeout: 240000,
    windowsVerbatimArguments: true,
  });
  console.log(run.stdout, run.stderr);
  const report = JSON.parse(fs.readFileSync(path.join(out, "hands-report.json"), "utf8").replace(/^\uFEFF/, ""));
  const app = (name) => report.apps.find((a) => a.app === name) || {};
  assert.strictEqual(app("Notepad").result, "passed", app("Notepad").why);
  assert.notStrictEqual(app("Calculator").result, "failed", app("Calculator").why);
  assert.strictEqual(run.status, 0);

  const h = createHands();
  try {
    const text = "Netie laptop test, 22 Dec: RM 1,234.50";
    const done = await h.do({ steps: [{ app: "notepad", act: "start", text }] });
    console.log(JSON.stringify(done));
    assert.strictEqual(done.ok, true, done.stopped || done.error);
    assert.ok(done.text.includes(text), "the look after it must show the text");
    // Control: a closed window stays closed on real Windows too.
    const shut = await h.see({ window: "Administrator" });
    assert.strictEqual(shut.ok, false);
    console.log("PASS hands-live");
  } finally {
    h.dispose();
    try {
      execFileSync("taskkill", ["/IM", "notepad.exe", "/F"], { stdio: "ignore" });
    } catch {
      /* already closed */
    }
  }
})().catch((err) => {
  console.error("FAIL hands-live --", err.message);
  process.exit(1);
});
