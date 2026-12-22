"use strict";
/**
 * The two hands files only Windows can run: host.ps1 + uia.cs, and selftest.ps1.
 * On Windows this starts the real host and takes a real look at the window list (it acts on nothing).
 * Elsewhere it checks what it can and prints what it did not. The full proof is hands/SelfTest.cmd on a real computer.
 */
const assert = require("assert");
const { execFileSync } = require("child_process");
const fs = require("fs");
const os = require("os");
const path = require("path");
const { createHands } = require("../hands/client");
const { HANDS, shell, has } = require("./hands/runtime");

// A wait that never ends empties Node's event loop, and Node then leaves with 0. That is a failure here.
process.exitCode = 1;

let pass = 0;
const fails = [];
async function test(name, fn) {
  try {
    await fn();
    pass += 1;
    console.log("PASS " + name);
  } catch (err) {
    fails.push(name);
    console.log("FAIL " + name + " -- " + err.message);
  }
}

(async () => {
  await test("hands files are plain ASCII, so Windows PowerShell reads them the same everywhere", () => {
    for (const f of fs.readdirSync(HANDS)) {
      if (fs.statSync(path.join(HANDS, f)).isFile()) assert.ok(/^[\t\r\n\x20-\x7e]*$/.test(fs.readFileSync(path.join(HANDS, f), "latin1")), f);
    }
  });

  await test("the self test closes and deletes only what it made", () => {
    const s = fs.readFileSync(path.join(HANDS, "selftest.ps1"), "utf8");
    assert.strictEqual((s.match(/Remove-Item/g) || []).length, 1);
    assert.match(s, /Remove-Item -LiteralPath \$file /);
    assert.strictEqual((s.match(/Stop-Process/g) || []).length, 1);
    for (const app of ["notepad", "\\$names", "EXCEL"]) assert.match(s, new RegExp(`Get-Process -Name ${app} [^\\n]*'skipped'`));
  });

  if (shell()) {
    await test("PowerShell parses both scripts", () => {
      for (const f of ["host.ps1", "selftest.ps1"]) {
        const file = path.join(HANDS, f).replace(/'/g, "''");
        const code = `$e=$null; [void][System.Management.Automation.Language.Parser]::ParseFile('${file}',[ref]$null,[ref]$e); $e | ForEach-Object { $_.ToString() }; exit @($e).Count`;
        execFileSync(shell(), ["-NoProfile", "-NonInteractive", "-Command", code], { stdio: "pipe" });
      }
    });
  } else console.log("NOT CHECKED HERE: PowerShell syntax of host.ps1 and selftest.ps1 (no PowerShell)");

  if (process.platform === "win32") {
    await test("the real host compiles, starts and lists windows", async () => {
      const h = createHands();
      try {
        const out = await h.windows();
        // A build agent without a desktop may only say the screen is locked. That still proves it started.
        assert.ok(out.ok || /screen is locked/.test(out.error), out.error);
      } finally {
        h.dispose();
      }
    });
  } else if (has("mcs", ["--version"])) {
    await test("uia.cs type-checks as C# 5 against the shapes in uia-stubs.cs", () => {
      const out = path.join(fs.mkdtempSync(path.join(os.tmpdir(), "hands-dll-")), "x.dll");
      const src = [path.join(HANDS, "core.cs"), path.join(HANDS, "uia.cs"), path.join(__dirname, "hands", "uia-stubs.cs")];
      execFileSync("mcs", ["-langversion:5", "-target:library", `-out:${out}`, "-r:System.Drawing.dll", "-r:System.Core.dll", ...src], { stdio: "pipe" });
    });
    console.log("NOT CHECKED HERE: uia.cs against the real UI Automation (needs Windows)");
  } else console.log("NOT CHECKED HERE: uia.cs (needs Windows, or mono for a type check)");

  console.log(`${pass} passed, ${fails.length} failed`);
  process.exit(fails.length ? 1 : 0);
})();
