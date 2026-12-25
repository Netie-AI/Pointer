"use strict";
/**
 * Starts, restarts and talks to the hands host (host.ps1). JSON lines over stdin and stdout: no port, no file.
 *
 * One command at a time, except stop. Nothing is ever sent twice: after a crash or a timeout the caller is told
 * to look again, because the step may already have happened. A new host has a new look tag, so old refs cannot
 * reach a wrong control.
 */
const { spawn } = require("child_process");
const path = require("path");

const LIMIT_MS = Object.freeze({ hello: 30000, windows: 8000, see: 13000, do: 48000, stop: 5000 }); // a little over the host's own
const STARTS_PER_MINUTE = 5;
const REPLY_MAX = 8 * 1024 * 1024;

function windowsHost() {
  const root = process.env.SystemRoot || "C:\\Windows";
  return {
    command: path.join(root, "System32", "WindowsPowerShell", "v1.0", "powershell.exe"),
    // InputFormat None: PowerShell itself must leave stdin alone, the host reads it.
    args: ["-NoLogo", "-NoProfile", "-NonInteractive", "-InputFormat", "None", "-ExecutionPolicy", "Bypass", "-File", path.join(__dirname, "host.ps1")],
  };
}

/**
 * @param {{command?:string, args?:string[], env?:object, limits?:object, refuse?:string[], clock?:()=>number}} [opts]
 *   refuse: extra words in a window title or web address that close it to helpers
 */
function createHands(opts = {}) {
  const run = opts.command ? { command: opts.command, args: opts.args || [] } : windowsHost();
  const limits = { ...LIMIT_MS, ...(opts.limits || {}) };
  const clock = opts.clock || Date.now;
  const starts = [];
  let child = null;
  let ready = null;
  let nextId = 0;
  let waiting = new Map();
  let line = Promise.resolve();
  let disposed = false;

  function drop(proc, why) {
    if (child !== proc) return;
    child = null;
    ready = null;
    const lost = waiting;
    waiting = new Map();
    for (const w of lost.values()) w.done({ ok: false, error: why });
    try {
      proc.kill();
    } catch {
      /* already gone */
    }
  }

  function heard(proc, text) {
    let msg;
    try {
      msg = JSON.parse(text);
    } catch {
      return; // not ours
    }
    if (msg && msg.fatal) return drop(proc, String(msg.error || "the hands host could not start"));
    const w = msg && waiting.get(msg.id);
    if (!w) return;
    waiting.delete(msg.id);
    w.done(msg);
    if (msg.timeout) drop(proc, "the hands host ran out of time; look again");
  }

  function start() {
    const now = clock();
    while (starts.length && now - starts[0] > 60000) starts.shift();
    if (starts.length >= STARTS_PER_MINUTE) return Promise.resolve({ ok: false, error: "the hands host keeps stopping; wait a minute and try again" });
    starts.push(now);
    let proc;
    try {
      proc = spawn(run.command, run.args, { stdio: ["pipe", "pipe", "ignore"], windowsHide: true, env: { ...process.env, ...(opts.env || {}) } });
    } catch (err) {
      return Promise.resolve({ ok: false, error: `the hands host could not start: ${err.message}` });
    }
    child = proc;
    let buffer = "";
    proc.stdout.setEncoding("utf8");
    proc.stdout.on("data", (chunk) => {
      buffer += chunk;
      if (buffer.length > REPLY_MAX) return drop(proc, "the hands host sent too much");
      let at;
      while ((at = buffer.indexOf("\n")) >= 0) {
        const text = buffer.slice(0, at);
        buffer = buffer.slice(at + 1);
        heard(proc, text);
      }
    });
    proc.stdin.on("error", () => {});
    proc.on("error", (err) => drop(proc, `the hands host could not start: ${err.message}`));
    proc.on("exit", () => drop(proc, "the hands host stopped; look again before doing anything"));
    return send(proc, "hello", opts.refuse && opts.refuse.length ? { refuse: opts.refuse } : {});
  }

  function send(proc, cmd, fields) {
    return new Promise((resolve) => {
      const id = ++nextId;
      const timer = setTimeout(() => {
        waiting.delete(id);
        resolve({ ok: false, timeout: true, error: cmd === "do" ? "no answer in time; the step may have happened, so look again" : "no answer in time" });
        drop(proc, "the hands host stopped answering; look again");
      }, limits[cmd]);
      waiting.set(id, {
        done: (msg) => {
          clearTimeout(timer);
          resolve(msg);
        },
      });
      proc.stdin.write(JSON.stringify({ ...fields, id, cmd }) + "\n");
    });
  }

  function call(cmd, fields) {
    const turn = line.then(async () => {
      if (disposed) return { ok: false, error: "the hands are switched off" };
      if (!child) ready = start();
      const hello = await ready;
      if (!hello.ok) {
        if (child) drop(child, hello.error);
        return { ok: false, error: hello.error };
      }
      return child ? send(child, cmd, fields) : { ok: false, error: "the hands host stopped; look again before doing anything" };
    });
    line = turn.catch(() => {});
    return turn;
  }

  return {
    windows: () => call("windows", {}),
    see: (q = {}) => call("see", q),
    do: (q) => call("do", q),
    /** Jumps the queue: ends a running do before its next step. */
    stop: () => (child ? send(child, "stop", {}) : Promise.resolve({ ok: true, was_busy: false })),
    running: () => Boolean(child),
    dispose() {
      disposed = true;
      if (child) drop(child, "the hands are switched off");
    },
  };
}

module.exports = { createHands, windowsHost, LIMIT_MS, STARTS_PER_MINUTE };
