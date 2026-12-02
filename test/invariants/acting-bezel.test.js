"use strict";
/**
 * DR-0007 -- acting bezel must disclose steal-control on the glass, not only
 * inside a hidden HUD, and must not become Clicky / a second mouse.
 *
 * Run: node test/invariants/acting-bezel.test.js
 */
const assert = require("assert");
const fs = require("fs");
const path = require("path");

const ROOT = path.join(__dirname, "..", "..");
const read = (rel) => fs.readFileSync(path.join(ROOT, rel), "utf8");
const { modeForPlan, STEAL_VERBS } = require("../../electron/netie/acting-bezel");

const html = read("electron/acting-bezel.html");
const js = read("electron/netie/acting-bezel.js");
const main = read("electron/main.js");
const hard = read("CLAUDE.md");
const dr = read("docs/decisions/DR-0007-acting-bezel-disclosure.md");

let failures = 0;
function check(name, fn) {
  try {
    fn();
    console.log(`PASS ${name}`);
  } catch (err) {
    failures += 1;
    console.error(`FAIL ${name}: ${err.message}`);
  }
}

check("one overlay, two intensities, no glass blur", () => {
  assert.ok(/body\.steal/.test(html), "steal bezel missing");
  assert.ok(/body\.pet #pet/.test(html), "pet corner missing");
  assert.ok(/bezel-breathe/.test(html), "breathing keyframes missing");
  assert.ok(!/backdrop-filter/.test(html), "backdrop-filter is banned on this overlay");
  assert.ok(/prefers-reduced-motion/.test(html), "reduced motion not honoured");
  assert.ok(/setIgnoreMouseEvents\(true\)/.test(js), "bezel must be click-through");
  assert.ok(/focusable:\s*false/.test(js), "bezel must not steal focus from the typed app");
});

check("pet is a corner accent, not a banned companion", () => {
  assert.ok(/Not Clicky/.test(js) || /not Clicky/i.test(js), "must name the Clicky ban");
  assert.ok(/stage orb/i.test(js + html + dr), "must name the stage-orb ban");
  assert.ok(!/cursor-following/.test(html), "pet must not chase the pointer in HTML");
});

check("modeForPlan: one steal verb is pet, two is steal", () => {
  assert.strictEqual(modeForPlan([{ type: "click" }]), "pet");
  assert.strictEqual(modeForPlan([{ type: "wait" }, { type: "observe" }]), "pet");
  assert.strictEqual(modeForPlan([{ type: "click" }, { type: "type" }]), "steal");
  assert.ok(STEAL_VERBS.includes("click") && STEAL_VERBS.includes("type"));
});

check("main turns the bezel on for Act and mandate, off in finally", () => {
  assert.ok(/setActingBezel\(true/.test(main), "Act path never shows the bezel");
  assert.ok(/setActingBezel\(false/.test(main), "bezel never turns off");
  assert.ok(/modeForPlan/.test(main), "small vs steal intensity unused");
  assert.ok(/mandate\.granted/.test(main) && /setActingBezel/.test(main), "mandate grant must light the glass");
  assert.ok(/applyBezelProtection\(protect\)/.test(main), "capture-visible must flip the bezel too");
});

check("DR-0007 is proposed and Hard rule 3 still bans companions", () => {
  assert.match(dr, /^status: proposed/m);
  assert.ok(/Clicky ring/.test(hard), "Hard rule 3 lost the Clicky ban");
  assert.ok(/acting bezel|DR-0007/.test(hard), "Hard rule 3 does not name the allowed bezel");
});

console.log(failures ? `\nacting-bezel: ${failures} FAILED` : "acting-bezel: all passed");
process.exit(failures ? 1 : 0);
