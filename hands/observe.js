"use strict";
/** computer.observe {hands}: no window means the list of windows, else one look. Reading only. */
const { checkSee } = require("./steps");

async function observeHands(raw, hands) {
  const q = checkSee(raw);
  if (!q.ok) return q;
  if (!hands) return { ok: false, reason: "hands are not available on this computer" };
  const out = q.see.window ? await hands.see(q.see) : await hands.windows();
  return out.ok ? { ok: true, hands: out } : { ok: false, reason: out.error || "the look failed" };
}

module.exports = { observeHands };
