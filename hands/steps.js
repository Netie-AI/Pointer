"use strict";
/**
 * The part of a hands request that Pointer reads before the gate: its shape, and what to tell Cortex.
 * The host (core.cs) is what refuses windows, dead refs and password boxes; it checks all of this again.
 */
const { classifyAction, ActionTier } = require("../electron/netie/safety");

const STEPS_MAX = 12;
const TEXT_MAX = 4000;
const STEP_FIELDS = Object.freeze(["ref", "window", "app", "act", "text", "name", "role"]);
const SEE_FIELDS = Object.freeze(["window", "find", "since", "budget", "picture"]);

const bad = (reason) => ({ ok: false, reason });

/** @returns {{ok:true, steps:object[], request:object}|{ok:false, reason:string}} */
function checkDo(raw) {
  const q = raw && typeof raw === "object" && !Array.isArray(raw) ? raw : {};
  const extra = Object.keys(q).filter((k) => k !== "look" && k !== "in" && k !== "steps");
  if (extra.length) return bad(`hands: unknown field ${extra[0].slice(0, 40)}`);
  if (!Array.isArray(q.steps) || !q.steps.length || q.steps.length > STEPS_MAX) return bad(`hands needs 1 to ${STEPS_MAX} steps`);
  const starts = q.steps.every((s) => s && typeof s === "object" && s.app !== undefined);
  if (q.look === undefined ? !starts : typeof q.look !== "string" || !q.look) return bad("hands needs the id of the look its refs came from");
  // Keys and text go to whatever window is in front, so every list says which one it is for.
  const at = q.in;
  if (!starts && !(at && typeof at === "object" && Object.keys(at).length === 3 && ["window", "title", "proc"].every((k) => typeof at[k] === "string" && at[k]))) {
    return bad("hands steps must name their window: in {window, title, proc} from the look");
  }
  if (starts && at !== undefined) return bad("starting an app names no window");
  const steps = [];
  for (const [i, s] of q.steps.entries()) {
    const n = `step ${i + 1}: `;
    if (!s || typeof s !== "object" || Array.isArray(s)) return bad(n + "must be an object");
    const step = {};
    for (const [k, v] of Object.entries(s)) {
      if (!STEP_FIELDS.includes(k)) return bad(`${n}unknown field ${k.slice(0, 40)}`);
      if (typeof v !== "string" || v.length > TEXT_MAX) return bad(`${n}${k} must be text of at most ${TEXT_MAX} characters`);
      step[k] = v;
    }
    if (!step.act) return bad(n + "needs an act");
    if ([step.ref, step.window, step.app].filter(Boolean).length !== 1) return bad(n + "needs one of ref, window or app");
    // The person approved a name, not a number. Without one there is nothing for the host to hold the ref to.
    if (step.ref && !(step.name && step.role)) return bad(n + "needs the name and role from the look, so the person can read what it touches");
    if (step.name && classifyAction({ type: "click", target: step.name }) === ActionTier.PROHIBITED) return bad(n + "that is a system security control");
    steps.push(step);
  }
  return { ok: true, steps, request: { ...(q.look ? { look: q.look } : {}), ...(at ? { in: { window: at.window, title: at.title, proc: at.proc } } : {}), steps } };
}

function checkSee(raw) {
  const q = raw && typeof raw === "object" && !Array.isArray(raw) ? raw : {};
  const extra = Object.keys(q).filter((k) => !SEE_FIELDS.includes(k));
  return extra.length ? bad(`hands: unknown field ${extra[0].slice(0, 40)}`) : { ok: true, see: { ...q } };
}

/** What Cortex /dms/secure is asked about: the controls and verbs. What would be typed stays here, only its length goes. */
function gateText(steps, at) {
  const lines = steps.map((s) => `${s.act} ${s.ref ? `${s.role} "${s.name}"` : s.app || `window ${s.window}`}${s.act === "type" || s.act === "add" || s.app ? ` (${s.text ? s.text.length : 0} characters)` : s.text ? ` ${s.text}` : ""}`);
  return `computer.act hands${at ? ` in "${at.title}" (${at.proc})` : ""}: ${lines.join("; ")}`.slice(0, 2000);
}

module.exports = { checkDo, checkSee, gateText, STEPS_MAX, TEXT_MAX };
