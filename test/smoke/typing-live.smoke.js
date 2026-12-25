"use strict";
/**
 * Real Windows, real keys: open Notepad, type, read the box back. A fake worker cannot show
 * what the first laptop run showed (2026-12-22): "Netie laptop test" arrived as "Netie cccc".
 */
const assert = require("assert");
const { execFileSync } = require("child_process");
const { InputDriver } = require("../../electron/netie/driver");

(async () => {
  if (process.platform !== "win32") throw new Error("typing-live needs Windows");
  const d = new InputDriver();
  try {
    const opened = await d.perform({ type: "open", value: "notepad" });
    console.log("open", JSON.stringify(opened), JSON.stringify(await d.foreground()));
    assert.strictEqual(opened.cameToFront, true, "Notepad did not come to the front");
    const text = "Netie laptop test, 22 Dec: RM 1,234.50";
    const typed = await d.perform({ type: "type", value: text });
    console.log("type", JSON.stringify(typed), JSON.stringify(d.lastReadBack));
    assert.strictEqual(typed.readBack, true, "the box must read back as the typed text");
    assert.strictEqual(d.last.via, "put", "a standard box takes the text directly");
    // The fallback for every other box: real, paced keys.
    const keys = " pressed 1042 RM";
    await d._send({ op: "type", b64: Buffer.from(keys, "utf8").toString("base64") });
    assert.strictEqual(await d.holdsText(text + keys), true, "paced keys arrive unchanged");
    assert.strictEqual(await d.holdsText("words nobody typed"), false, "the check must be able to say no");
    console.log("PASS typing-live");
  } finally {
    d.dispose();
    try {
      execFileSync("taskkill", ["/IM", "notepad.exe", "/F"], { stdio: "ignore" });
    } catch {
      /* already closed */
    }
  }
})().catch((err) => {
  console.error("FAIL typing-live --", err.message);
  process.exit(1);
});
