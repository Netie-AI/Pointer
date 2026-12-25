"use strict";
/**
 * Hands: the real rules (hands/core.cs) on a pretend desk, the real client, and Pointer's gate in front.
 * Each guard in GUARDS is run twice: as shipped it must hold, and with the guard taken out the same check
 * must fail. A check that cannot fail proves nothing.
 *
 * What this cannot show: anything in uia.cs, which is only run by a real Windows (hands/SelfTest.cmd).
 */
const assert = require("assert");
const fs = require("fs");
const http = require("http");
const os = require("os");
const path = require("path");
const vm = require("vm");
const { spawn } = require("child_process");
const { createHands, STARTS_PER_MINUTE } = require("../hands/client");
const { checkDo, gateText } = require("../hands/steps");
const { observeHands } = require("../hands/observe");
const { runComputerAct } = require("../electron/netie/computer-act");
const { createMcpAbi } = require("../electron/netie/mcp-abi");
const { createCoordinator } = require("../electron/netie/coordinator");
const { fakeHost, HANDS } = require("./hands/runtime");

// A wait that never ends empties Node's event loop, and Node then leaves with 0. That is a failure here.
process.exitCode = 1;

let pass = 0;
const fails = [];
const open = [];
async function test(name, fn) {
  try {
    await fn();
    pass += 1;
    console.log("PASS " + name);
  } catch (err) {
    fails.push(name);
    console.log("FAIL " + name + " -- " + err.message);
    for (const h of open) if (h.log && fs.existsSync(h.log)) console.log(fs.readFileSync(h.log, "utf8").split("\n").filter((l) => l && !/^(ACT|LOOK) /.test(l)).slice(0, 12).join("\n"));
  } finally {
    while (open.length) open.pop().dispose();
  }
}

/** A client on the pretend desk, with what reached the "computer" in host.acts. */
function desk(host = fakeHost(), opts = {}) {
  const log = path.join(fs.mkdtempSync(path.join(os.tmpdir(), "hands-log-")), "err");
  // The client drops stderr; a tiny shim keeps it so the test can read the ACT lines.
  const shim = `const{spawn}=require("child_process");const f=require("fs").openSync(${JSON.stringify(log)},"a");` +
    `const c=spawn(process.argv[1],process.argv.slice(2),{stdio:["inherit","inherit",f]});c.on("exit",(x)=>process.exit(x||0));process.on("SIGTERM",()=>{c.kill();process.exit(1)})`;
  const h = createHands({ command: process.execPath, args: ["-e", shim, host.command, ...host.args], ...opts });
  open.push(h);
  const lines = (word) => (fs.existsSync(log) ? fs.readFileSync(log, "utf8").split(/\r?\n/).filter((l) => l.startsWith(word)) : []);
  // Every list names its window. Unless a test names one itself, use the header of the look it gives, as Crew does.
  const heads = new Map();
  const { see, do: act } = h;
  const learn = (out) => {
    const m = /^look (\S+) (w\d+) ("(?:[^"\\]|\\.)*") (\S+)/.exec(out.text || "");
    if (m) heads.set(m[1], { window: m[2], title: JSON.parse(m[3]), proc: m[4] });
    return out;
  };
  h.see = async (q) => learn(await see(q));
  h.do = async (q) => learn(await act(q.in === undefined && heads.has(q.look) ? { ...q, in: heads.get(q.look) } : q));
  return Object.assign(h, { heads, landed: () => lines("LANDED "), acts: () => lines("ACT "), looks: () => lines("LOOK "), log });
}

/** Look at a window and give back the look id and a way to turn a name into an approved step. */
async function look(h, window = "w1", q = {}) {
  const s = await h.see({ window, budget: 12000, ...q });
  assert.ok(s.ok, s.error);
  const step = (name, act, text) => {
    const line = s.text.split("\n").find((l) => l.includes(` ${JSON.stringify(name)}`) && /^[+~]? ?r\d/.test(l));
    assert.ok(line, `no control named ${name}`);
    const [, ref, role] = line.match(/(r\d+) (\S+) /);
    return { ref, role, name, act, ...(text === undefined ? {} : { text }) };
  };
  return { id: s.look, text: s.text, step, s };
}

const GUARDS = [
  {
    name: "a second window that takes the front and keeps it gets nothing",
    cut: ["if (r.Win.Front) return;", "return;"],
    holds: async (h) => {
      const l = await look(h);
      const out = await h.do({ look: l.id, steps: [l.step("Steal and keep", "press"), { window: "w1", act: "key", text: "ctrl+a" }, { window: "w1", act: "key", text: "delete" }, l.step("File name", "type", "gone")] });
      return out.done === 1 && /w1 is not in front, w2 "Budget\.xlsx - Excel" excel is, so nothing was sent/.test(out.stopped) && h.landed().join() === "LANDED notepad";
    },
  },
  {
    name: "a second window that takes the front gives it back before the next step",
    cut: ["if (!r.Win.Front) _desk.Front(r.Win);", ""],
    holds: async (h) => {
      const l = await look(h);
      const out = await h.do({ look: l.id, steps: [l.step("Steal", "press"), { window: "w1", act: "key", text: "ctrl+a" }, l.step("Save", "press")] });
      return out.ok === true && h.landed().join() === "LANDED notepad,LANDED notepad,LANDED notepad";
    },
  },
  {
    name: "a list without its window is refused",
    cut: ["if (d == null) throw new HandsError(\"name the window", "if (d == null) return Find(\"w1\"); if (d == null) throw new HandsError(\"name the window"],
    holds: async (h) => {
      const l = await look(h);
      const out = await h.do({ look: l.id, in: null, steps: [{ window: "w1", act: "key", text: "delete" }] });
      return /name the window/.test(out.error || "") && h.acts().length === 0;
    },
  },
  {
    name: "a window that shows something else by now is refused",
    cut: ["!SameTitle(r.Win.Title, title)", "false"],
    holds: async (h) => {
      const l = await look(h);
      await h.do({ look: l.id, steps: [l.step("Save", "press")] }); // the title is now "saved - Notepad"
      const out = await h.do({ look: l.id, steps: [{ window: "w1", act: "key", text: "delete" }] });
      return /not the window that was approved/.test(out.error || "") && h.acts().length === 1;
    },
  },
  {
    name: "a step for another window than the approved one is refused",
    cut: ["only != null && steps[i].Room != only", "false"],
    holds: async (h) => {
      const other = await look(h, "w2", { find: "Row 1" });
      const l = await look(h);
      const out = await h.do({ look: l.id, steps: [other.step("Row 1", "press")] });
      return /another window/.test(out.error || "") && h.acts().length === 0;
    },
  },
  {
    name: "a closed window is refused by app, title or web address",
    cut: ["            string why = Rules.Window(r.Win);\n            if (why != null) throw", "            string why = null;\n            if (why != null) throw"],
    holds: async (h) => {
      await h.windows();
      for (const w of [4, 7, 8, 9, 10, 11, 12, 13, 14, 15]) if ((await h.see({ window: "w" + w })).ok) return false;
      return true;
    },
  },
  {
    name: "Claude in a browser tab is refused by its address",
    cut: ["if (AgentHost.IsMatch(h))", "if (false)"],
    holds: async (h) => /approval window/.test((await h.see({ window: "w5" })).error || ""),
  },
  {
    name: "a browser whose address cannot be read stays closed",
    cut: ["if (r.Pages.Count == 0) { Forget(r); throw", "if (false) { Forget(r); throw"],
    holds: async (h) => /cannot be read/.test((await h.see({ window: "w6" })).error || ""),
  },
  {
    name: "a page that turns into a bank stops the list before the next step",
    cut: ["                string why = Rules.Host(host);\n                if (why != null) throw new HandsError(\"the page is closed", "                string why = null;\n                if (why != null) throw new HandsError(\"the page is closed"],
    // The page-changed guard behind it would also stop this, so ask for the reason, not just the stop.
    holds: async (h) => {
      const l = await look(h, "w3");
      const out = await h.do({ look: l.id, steps: [l.step("Bank soon", "press"), l.step("Buy", "press")] });
      return out.done === 1 && /bank or payment/.test(out.stopped) && !h.acts().includes("ACT press Buy");
    },
  },
  {
    name: "a page that moved by itself between two steps stops the list",
    cut: ["if (n.Role == \"document\" && host != old.Value) throw", "if (false) throw"],
    holds: async (h) => {
      const l = await look(h, "w3");
      const out = await h.do({ look: l.id, steps: [l.step("Elsewhere soon", "press"), l.step("Buy", "press")] });
      return out.done === 1 && !h.acts().includes("ACT press Buy");
    },
  },
  {
    name: "a step that moved the page ends what was approved for the old one",
    cut: ["r.Pages.Count == 0 || r.Host != r.Start", "r.Pages.Count == 0"],
    holds: async (h) => {
      const l = await look(h, "w3");
      const out = await h.do({ look: l.id, steps: [l.step("Go elsewhere", "press"), l.step("Buy", "press")] });
      return out.done === 1 && !h.acts().includes("ACT press Buy");
    },
  },
  {
    name: "a page that changed while the person was deciding is refused",
    cut: ["if (was != null && was.Host != room.Host) throw", "if (false) throw"],
    holds: async (h) => {
      const l = await look(h, "w3");
      await h.do({ look: l.id, steps: [l.step("Go elsewhere", "press")] });
      const out = await h.do({ look: l.id, steps: [l.step("Buy", "press")] });
      return out.ok === false && !h.acts().includes("ACT press Buy");
    },
  },
  {
    name: "a renamed control is refused before the first step runs",
    cut: ["string key = n.Id + \"|\" + n.Role + \"|\" + name;", "string key = n.Id + \"|\" + n.Role;"],
    holds: async (h) => {
      const l = await look(h);
      await h.do({ look: l.id, steps: [l.step("Rename", "press")] });
      const save = { ...l.step("Save", "press") };
      delete save.name; // even a caller that left the name out
      const out = await h.do({ look: l.id, steps: [l.step("Font", "open"), save] });
      return out.ok === false && !h.acts().includes("ACT press Delete all") && !h.acts().includes("ACT open Font");
    },
  },
  {
    name: "the approved name must be the control's name",
    cut: ["(name != null && name != s.Item.Name)", "(false)"],
    holds: async (h) => {
      const l = await look(h);
      const out = await h.do({ look: l.id, steps: [{ ...l.step("Quit", "press"), name: "Save" }] });
      return out.ok === false && h.acts().length === 0;
    },
  },
  {
    name: "a card, PIN or code box is not shown and not typed in",
    cut: ["public static bool IsSecret(string name) { return Secret.IsMatch(name ?? \"\"); }", "public static bool IsSecret(string name) { return false; }"],
    holds: async (h) => {
      const l = await look(h);
      if (l.text.includes("4111")) return false;
      const out = await h.do({ look: l.id, steps: [l.step("Card number", "type", "1")] });
      return out.ok === false && h.acts().length === 0;
    },
  },
  {
    name: "a password box never leaves the host",
    cut: ["if (n.Password) { r.Hidden++; continue; }", ""],
    holds: async (h) => {
      const l = await look(h);
      return !l.text.includes("hunter2") && !l.text.includes('"Sign in"');
    },
  },
  {
    name: "a box that did not take the text stops the list",
    cut: ["if (miss == null) return \"\";", "return \"\";"],
    holds: async (h) => {
      const l = await look(h);
      const out = await h.do({ look: l.id, steps: [l.step("Stubborn", "type", "new"), l.step("Save", "press")] });
      return out.ok === false && out.done === 0 && /does not hold/.test(out.stopped) && !h.acts().includes("ACT press Save");
    },
  },
  {
    name: "a mouse click that did nothing stops the list",
    cut: ["if (after.Length == 0 && how == \"mouse\") throw", "if (false) throw"],
    holds: async (h) => {
      const l = await look(h);
      return (await h.do({ look: l.id, steps: [l.step("Mouse only", "press")] })).ok === false;
    },
  },
  {
    name: "the lock or permission screen stops everything",
    cut: ["            string why = _desk.Blocked();", "            string why = null;"],
    holds: async (h) => {
      const l = await look(h);
      const out = await h.do({ look: l.id, steps: [l.step("Lock", "press"), l.step("Quit", "press")] });
      return out.ok === false && !h.acts().includes("ACT press Quit") && !(await h.windows()).ok;
    },
  },
  {
    name: "keys outside the short list are left to the person",
    cut: ["if (s.Act == \"key\" && !Rules.KeyAllowed(s.Text)) throw", "if (false) throw"],
    holds: async (h) => {
      const l = await look(h);
      for (const text of ["alt+f4", "win+r", "ctrl+v", "ctrl+w", "ctrl+", "esc", ""]) {
        if ((await h.do({ look: l.id, steps: [{ window: "w1", act: "key", text }] })).ok) return false;
      }
      return h.acts().length === 0;
    },
  },
  {
    name: "a stop ends the list before its next step",
    cut: ["if (epoch != _epoch) throw", "if (false) throw"],
    holds: async (h) => {
      const l = await look(h);
      const going = h.do({ look: l.id, steps: [l.step("Dead", "press"), l.step("Dead", "press"), l.step("Quit", "press")] });
      for (let i = 0; i < 500 && !h.acts().length; i++) await new Promise((r) => setTimeout(r, 10));
      await h.stop();
      const out = await going;
      return out.ok === false && /pressed stop/.test(out.stopped) && !h.acts().includes("ACT press Quit");
    },
  },
];

(async () => {
  const source = fs.readFileSync(path.join(HANDS, "core.cs"), "utf8").replace(/\r\n/g, "\n");
  for (const g of GUARDS) {
    await test(g.name, async () => assert.strictEqual(await g.holds(desk()), true));
    await test("  and that check fails without the guard", async () => {
      assert.strictEqual(source.split(g.cut[0]).length, 2, "the guard's code moved; point the cut at it");
      const file = path.join(fs.mkdtempSync(path.join(os.tmpdir(), "hands-cut-")), "core.cs");
      fs.writeFileSync(file, source.replace(g.cut[0], () => g.cut[1]));
      assert.strictEqual(await g.holds(desk(fakeHost(file))), false);
    });
  }

  await test("the list of windows never names a closed one", async () => {
    const out = await desk().windows();
    assert.match(out.text, /^w1 "notes\.txt - Notepad" notepad \[front\]/);
    assert.match(out.text, /\(10 more closed to helpers/);
    assert.doesNotMatch(out.text, /Maybank|Vault|User Account|PowerShell|Crew/);
  });

  await test("a control's text cannot forge a line, and hidden characters show as ?", async () => {
    const l = await look(desk());
    assert.ok(!l.text.split("\n").some((x) => x.startsWith("r99")));
    assert.ok(l.text.includes('"Bidi ?gnp.exe"'));
    assert.ok(l.text.includes('button "#PlayBtn"'));
  });

  await test("since tells only what changed, and refs keep their number", async () => {
    const h = desk();
    const a = await look(h);
    const quiet = await h.see({ window: "w1", since: a.id });
    assert.match(quiet.text, /changes only\)\n\(nothing changed\)/);
    const out = await h.do({ look: a.id, steps: [a.step("File name", "type", "b.txt"), a.step("Word wrap", "check"), a.step("Vanish", "press")] });
    assert.strictEqual(out.ok, true, out.stopped);
    const gone = a.step("Save", "press").ref;
    assert.deepStrictEqual(out.text.split("\n").slice(1), [
      `~ ${a.step("Word wrap", "x").ref} check "Word wrap" [on]`,
      `~ ${a.step("File name", "x").ref} edit "File name" ="b.txt"`,
      `- ${gone}`,
      "(password box here: only the person types in it)",
    ]);
    assert.ok(out.text.length < a.text.length / 4);
    const unknown = await h.see({ window: "w1", since: "zzzzz.1" });
    assert.doesNotMatch(unknown.text, /changes only/);
  });

  await test("a dead ref is refused, and a ref from before a restart too", async () => {
    const h = desk();
    const l = await look(h);
    assert.match((await h.do({ look: l.id, steps: [{ ref: "r9999", act: "press" }] })).error, /not there any more/);
    assert.match((await h.do({ look: "aaaaa.1", steps: [l.step("Quit", "press")] })).error, /before a restart/);
    await h.do({ look: l.id, steps: [l.step("Quit", "press")] });
    assert.match((await h.do({ look: l.id, steps: [l.step("Save", "press")] })).error, /has closed/);
    assert.deepStrictEqual(h.acts(), ["ACT press Quit"]);
  });

  await test("a look stays in its budget: controls before text, and find reaches the rest", async () => {
    const h = desk();
    const big = await h.see({ window: "Budget", budget: 1000 });
    assert.ok(big.text.length < 1250, String(big.text.length));
    assert.doesNotMatch(big.text, /Paragraph/);
    assert.ok(big.more > 500);
    const cell = await look(h, "w2", { find: "A1" });
    const out = await h.do({ look: cell.id, steps: [cell.step("A1", "type", "42")] });
    assert.strictEqual(out.ok, true, out.stopped || out.error);
    const far = await look(h, "w1", { find: "far away" });
    assert.match(far.text, /item "Far away" \[out of view\]/);
  });

  await test("every step is checked before the first one runs", async () => {
    const h = desk();
    const l = await look(h);
    const good = l.step("Quit", "press");
    const bad = [
      [{ act: "press" }], [{ ref: good.ref, window: "w1", act: "press" }], [{ ...good, act: "delete" }], [{ ...good, act: "press type" }],
      [{ ...good, text: "x" }], [{ ...good, act: "type" }], [{ ...good, extra: "x" }], [{ window: "w1", act: "press" }],
      [{ ...l.step("File name", "type"), text: "a\u202eb" }], [{ ...good, act: "scroll", text: "left" }], ["x"], [7],
    ];
    for (const b of bad) {
      const out = await h.do({ look: l.id, steps: [good, ...b] });
      assert.strictEqual(out.ok, false, JSON.stringify(b));
      assert.match(out.error, /^step 2: /, JSON.stringify(b));
    }
    assert.match((await h.do({ look: l.id, steps: Array(13).fill(good) })).error, /1 to 12/);
    assert.deepStrictEqual(h.acts(), []);
  });

  await test("read only, disabled and already done", async () => {
    const h = desk();
    const l = await look(h);
    const one = async (s) => h.do({ look: l.id, steps: [s] });
    assert.match((await one(l.step("Locked box", "type", "y"))).stopped, /read only/);
    assert.match((await one(l.step("Greyed", "press"))).stopped, /disabled/);
    assert.match((await one(l.step("Stuck", "check"))).stopped, /still off/);
    const off = await one(l.step("Word wrap", "uncheck"));
    assert.strictEqual(off.steps[0].note, "it already was");
    assert.deepStrictEqual(h.acts(), ["ACT check Stuck"]);
  });

  await test("a new window is named, unless it is a closed one", async () => {
    const h = desk();
    const l = await look(h);
    assert.match((await h.do({ look: l.id, steps: [l.step("Popup", "press")] })).steps[0].note, /opened w\d+ "Save As" notepad/);
    const bank = (await h.do({ look: l.id, steps: [l.step("Popup bank", "press")] })).steps[0].note;
    assert.match(bank, /closed to helpers/);
    assert.doesNotMatch(bank, /CIMB/);
  });

  await test("a press that lands on a bank page counts as done, says so, and shows none of it", async () => {
    const h = desk();
    const l = await look(h, "w3");
    const out = await h.do({ look: l.id, steps: [l.step("Go to bank", "press")] });
    assert.strictEqual(out.done, 1);
    assert.match(out.steps[0].note, /bank or payment page/);
    assert.match(out.text, /^\(w3 is closed to helpers/);
  });

  await test("one list opens an app and writes in it: one card, one yes", async () => {
    const h = desk();
    const out = await h.do({ steps: [{ app: "notepad", act: "start", text: "hello" }] });
    assert.strictEqual(out.ok, true, out.stopped || out.error);
    assert.match(out.steps[0].note, /opened w\d+ "Untitled - notepad" Notepad and typed/); // not the overlay that came up first
    assert.match(out.text, /document "Text editor" ="hello"/);
    assert.match((await h.do({ steps: [{ app: "word", act: "start", text: "x" }] })).stopped, /not empty, so nothing was typed/);
    for (const s of [{ app: "cmd", act: "start" }, { app: "notepad", act: "press" }, { app: "notepad", act: "start", window: "w1" }, { window: "w1", act: "front" }]) {
      assert.strictEqual((await h.do({ steps: [s] })).ok, false, JSON.stringify(s));
    }
    assert.deepStrictEqual(h.acts(), ["ACT start notepad", "ACT type Text editor", "ACT start word"]);
  });

  await test("an app that opened inside an old window is not typed into", async () => {
    const file = path.join(fs.mkdtempSync(path.join(os.tmpdir(), "hands-quick-")), "core.cs");
    fs.writeFileSync(file, source.replace("StartMs = 15000", "StartMs = 300"));
    const out = await desk(fakeHost(file)).do({ steps: [{ app: "calculator", act: "start", text: "1" }] });
    assert.match(out.stopped, /did not open a new window/);
  });

  await test("a picture only when the app describes nothing", async () => {
    const h = desk();
    assert.strictEqual((await h.see({ window: "Drawing", picture: true })).picture, "cGljdHVyZQ==");
    assert.match((await h.see({ window: "w2", picture: true })).error, /describes its controls/);
    assert.match((await h.see({ window: "w1", picture: true })).error, /password box/);
  });

  await test("words a company adds close more windows", async () => {
    const h = desk(undefined, { refuse: ["Budget"] });
    await h.windows();
    assert.match((await h.see({ window: "w2" })).error, /your company closed/);
  });

  await test("a step that hangs ends the host: one reply, nothing late, fresh refs after", async () => {
    const h = desk(undefined, { env: { FAKE_LIMIT_MS: "900" } });
    const l = await look(h);
    const out = await h.do({ look: l.id, steps: [l.step("Dead", "press"), l.step("Slow", "press")] });
    assert.strictEqual(out.timeout, true);
    assert.match(out.error, /may or may not have happened/);
    assert.strictEqual(out.done, 1);
    assert.strictEqual(h.running(), false);
    assert.match((await h.do({ look: l.id, steps: [l.step("Save", "press")] })).error, /before a restart/);
    assert.ok(!fs.readFileSync(h.log, "utf8").includes("LATE"));
  });

  await test("strict JSON lines: one reply for each id, junk refused", async () => {
    const host = fakeHost();
    const p = spawn(host.command, host.args, { stdio: ["pipe", "pipe", "ignore"] });
    let got = "";
    p.stdout.on("data", (d) => (got += d));
    const send = [
      '{"id":1,"cmd":"hello"}', "nonsense", '{"cmd":"hello"}', '{"id":2,"cmd":"format"}', '{"id":3,"cmd":"see","path":"x"}',
      '{"id":4,"id":5,"cmd":"hello"}', '{"id":6,"cmd":"hello"} x', '{"id":7,"cmd":"windows"}', '{"id":8,"cmd":"stop"}',
    ];
    p.stdin.write(send.join("\n") + "\n");
    for (let i = 0; i < 200 && got.trim().split("\n").length < send.length; i++) await new Promise((r) => setTimeout(r, 25));
    const code = await new Promise((r) => (p.on("exit", r), p.stdin.end()));
    const replies = got.trim().split(/\r?\n/).map((l) => JSON.parse(l));
    assert.strictEqual(replies.length, send.length);
    assert.strictEqual(code, 0); // it leaves when its reader leaves
    assert.deepStrictEqual(replies.filter((r) => r.ok).map((r) => r.id).sort(), [1, 7, 8]);
    assert.ok(/^[\x20-\x7e\r\n]*$/.test(got));
  });

  await test("a host that will not start is reported, and not retried for ever", async () => {
    const h = createHands({ command: process.execPath, args: ["-e", 'console.log(JSON.stringify({id:0,ok:false,fatal:true,error:"no Add-Type here"}))'] });
    open.push(h);
    for (let i = 0; i < STARTS_PER_MINUTE; i++) assert.match((await h.see({})).error, /no Add-Type here/);
    assert.match((await h.see({})).error, /keeps stopping/);
    assert.match((await createHands({ command: "/no/such/program" }).see({})).error, /could not start/);
  });

  await test("Windows starts the shipped PowerShell and leaves stdin to the host", () => {
    const { windowsHost } = require("../hands/client");
    const { command, args } = windowsHost();
    assert.match(command, /WindowsPowerShell[\\/]v1\.0[\\/]powershell\.exe$/);
    assert.strictEqual(args[args.indexOf("-InputFormat") + 1], "None");
    assert.ok(fs.existsSync(args[args.length - 1]));
  });

  // ---- Pointer's gate in front of the host

  const step = { ref: "r1", act: "press", name: "Save", role: "button" };
  const at = { window: "w1", title: "notes.txt - Notepad", proc: "notepad" };
  const ask = { hands: { look: "abc.1", in: at, steps: [step] } };
  const deps = (over = {}) => {
    const seen = { gate: [], ran: [] };
    return { seen, secure: async (q) => (seen.gate.push(q.text), { ok: true }), hands: { do: async (q) => (seen.ran.push(q), { ok: true, done: 1 }) }, policy: { autoRunSensible: true, autoRunBenign: true }, ...over };
  };

  await test("no yes, no hands: even when Pointer is set to run sensible steps alone", async () => {
    const d = deps();
    const out = await runComputerAct(ask, d);
    assert.strictEqual(out.needsApproval, true);
    assert.strictEqual(out.ran, false);
    for (const approved of ["true", 1, null]) await runComputerAct({ ...ask, approved }, d);
    assert.strictEqual(d.seen.ran.length, 0);
    // Control: the same request with the yes does reach the host.
    assert.strictEqual((await runComputerAct({ ...ask, approved: true }, d)).ran, true);
    assert.deepStrictEqual(d.seen.ran, [ask.hands]);
  });

  await test("no Cortex, no hands: missing, refusing or broken gate", async () => {
    for (const secure of [undefined, async () => ({ ok: false, reason: "blocked by Cortex" }), async () => null]) {
      const d = deps({ secure });
      const out = await runComputerAct({ ...ask, approved: true }, d);
      assert.strictEqual(out.blocked, true);
      assert.strictEqual(d.seen.ran.length, 0);
    }
  });

  await test("Cortex reads names and verbs; what is typed stays here", () => {
    const t = gateText([{ ref: "r2", act: "type", role: "edit", name: "Notes", text: "salary 9000" }, step]);
    assert.strictEqual(t, 'computer.act hands: type edit "Notes" (11 characters); press button "Save"');
    assert.match(gateText([step], at), /^computer\.act hands in "notes\.txt - Notepad" \(notepad\): press/);
  });

  await test("a ref step must carry the name the person read, and nothing extra", () => {
    const bad = (s) => assert.strictEqual(checkDo({ look: "a.1", in: at, steps: [s] }).ok, false, JSON.stringify(s));
    bad({ ref: "r1", act: "press" });
    bad({ ...step, approved: "true" });
    bad({ ...step, name: "Turn off firewall" });
    bad({ ...step, text: 7 });
    assert.strictEqual(checkDo({ look: "a.1", in: at, steps: [{ ...step, name: "Shipping" }] }).ok, true); // not the PIN in it
    assert.strictEqual(checkDo({ look: "a.1", in: at, steps: [step], approved: true }).ok, false);
    for (const w of [undefined, null, {}, { window: "w1" }, { ...at, title: "" }, { ...at, extra: "x" }]) {
      assert.strictEqual(checkDo({ look: "a.1", in: w, steps: [step] }).ok, false);
      assert.strictEqual(checkDo({ look: "a.1", in: w, steps: [{ window: "w1", act: "key", text: "delete" }] }).ok, false);
    }
  });

  await test("hands steps cannot ride along with other actions", async () => {
    const d = deps();
    assert.strictEqual((await runComputerAct({ ...ask, approved: true, instruction: "type: hi" }, d)).ok, false);
    assert.strictEqual((await runComputerAct({ ...ask, approved: true, actions: [{ type: "click" }] }, d)).ok, false);
    assert.strictEqual(d.seen.ran.length, 0);
  });

  await test("Pointer's own wiring in main.js: approved steps really run, Esc stops them, one plan at a time", async () => {
    // The block from electron/main.js as it is, with only Electron's own pieces replaced.
    const main = fs.readFileSync(path.join(__dirname, "..", "electron", "main.js"), "utf8");
    const block = main.slice(main.indexOf("let liveHands = null;"), main.indexOf("const liveCoordinator = createCoordinator"));
    assert.match(block, /act: \(params\) =>/);
    const h = desk();
    const world = vm.createContext({
      process: { platform: "win32", env: {} }, UIA_ENABLED: true, driver: { dryRun: false }, planRunning: false, abortPlan: false,
      createHands: () => h, observeHands, runComputerAct, createMcpAbi, craftHint: () => ({}), matchRecipe: () => null, grabbed: 0,
      cortexGate: async () => ({ ok: true }), settings: { safetyPolicy: () => ({}) }, sendHud: () => {}, setInterval, clearInterval, String, Number,
    });
    vm.runInContext("grabKillSwitch = () => { grabbed += 1; }; releaseKillSwitch = () => { grabbed -= 1; };" + block + ";globalThis.live = liveMcp;", world);
    const call = async (method, params) => (await world.live.handle({ id: 1, method, params })).result;
    const seen = (await call("computer.observe", { hands: { window: "w1", budget: 12000 } })).hands;
    const btn = (name) => ({ ref: seen.text.match(new RegExp(`(r\\d+) button "${name}"`))[1], role: "button", name, act: "press" });
    const asked = await call("computer.act", { hands: { look: seen.look, in: at, steps: [btn("Vanish")] } });
    assert.strictEqual(asked.needsApproval, true);
    assert.deepStrictEqual(h.acts(), []);
    const ran = await call("computer.act", { hands: { look: seen.look, in: at, steps: [btn("Vanish")] }, approved: true });
    assert.strictEqual(ran.ok, true, ran.reason);
    assert.deepStrictEqual(h.acts(), ["ACT press Vanish"]);

    const slow = call("computer.act", { hands: { look: seen.look, in: at, steps: [btn("Dead"), btn("Dead"), btn("Quit")] }, approved: true });
    for (let i = 0; i < 500 && h.acts().length < 2; i++) await new Promise((r) => setTimeout(r, 10));
    assert.strictEqual(world.grabbed, 1);
    const second = await call("computer.act", { hands: { look: seen.look, in: at, steps: [btn("Quit")] }, approved: true });
    assert.match(second.reason, /another plan/);
    world.abortPlan = true; // what Esc sets
    assert.match((await slow).reason, /pressed stop/);
    assert.ok(!h.acts().includes("ACT press Quit"));
    assert.strictEqual(world.grabbed, 0);
    assert.strictEqual(world.planRunning, false);
  });

  await test("end to end over loopback: look, plan, yes, done", async () => {
    const h = desk();
    const gate = [];
    const mcp = createMcpAbi({
      observe: (p) => observeHands(p.hands, h),
      act: (p) => runComputerAct(p, { secure: async (q) => (gate.push(q.text), { ok: true }), hands: h }),
    });
    const coord = createCoordinator({ mcp });
    const { address } = await coord.listen({ port: 0 });
    const post = (method, params, headers = {}) =>
      new Promise((resolve, reject) => {
        const req = http.request({ host: "127.0.0.1", port: address.port, path: "/mcp", method: "POST", headers }, (res) => {
          let b = "";
          res.on("data", (c) => (b += c));
          res.on("end", () => resolve({ status: res.statusCode, body: JSON.parse(b) }));
        });
        req.on("error", reject);
        req.end(JSON.stringify({ jsonrpc: "2.0", id: 1, method, params }));
      });
    try {
      assert.match((await post("computer.observe", { hands: {} })).body.result.hands.text, /notes\.txt/);
      const seen = (await post("computer.observe", { hands: { window: "notepad" } })).body.result.hands;
      const [, ref] = seen.text.match(/(r\d+) edit "File name"/);
      const hands = { look: seen.look, in: at, steps: [{ ref, act: "type", role: "edit", name: "File name", text: "c.txt" }] };
      assert.strictEqual((await post("computer.act", { hands })).body.result.needsApproval, true);
      assert.deepStrictEqual(h.acts(), []);
      // A web page in the person's browser can reach loopback too. It must not be able to say yes.
      for (const headers of [{ origin: "https://evil.example" }, { origin: "null" }, { host: "evil.example" }]) {
        assert.strictEqual((await post("computer.act", { hands, approved: true }, headers)).status, 403);
      }
      assert.deepStrictEqual(h.acts(), []);
      const done = (await post("computer.act", { hands, approved: true }, { origin: `http://127.0.0.1:${address.port}` })).body.result;
      assert.strictEqual(done.ok, true, done.reason);
      assert.match(done.hands.text, /="c\.txt"/);
      assert.strictEqual(gate.length, 2);
    } finally {
      await coord.close();
    }
  });

  console.log(`${pass} passed, ${fails.length} failed`);
  process.exit(fails.length ? 1 : 0);
})();
