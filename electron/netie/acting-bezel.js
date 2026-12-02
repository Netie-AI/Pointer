"use strict";
/**
 * DR-0007 -- screen-edge disclosure while Pointer (Cortex's hand) has kb/mouse.
 *
 * Frame overlay (`overlay.html`) is crop. Mandate chip is HUD-only. This window
 * is click-through, focusable:false, and lives on the cursor's display so a
 * hidden HUD still tells the user the hand is moving.
 *
 * Two intensities, one overlay: steal = full bezel; pet = one-step corner
 * accent. Not Clicky (cursor ring). Not the stage orb. Not a second mouse.
 */

let bezel = null;
let currentMode = null;

const STEAL_VERBS = Object.freeze([
  "click",
  "doubleclick",
  "rightclick",
  "hover",
  "movecursor",
  "type",
  "fill",
  "paste",
  "setvalue",
  "press",
  "keypress",
  "scroll",
  "drag",
]);

function isOpen() {
  return Boolean(bezel && !bezel.isDestroyed());
}

function closeBezel() {
  if (isOpen()) {
    try {
      bezel.close();
    } catch {
      /* ignore */
    }
  }
  bezel = null;
  currentMode = null;
}

/**
 * One real OS verb -> pet. Two or more, or an explicit steal, -> full bezel.
 * wait/observe/read do not count as stealing the keyboard.
 * @param {Array<{type?: string}>} actions
 * @returns {"pet"|"steal"}
 */
function modeForPlan(actions) {
  const list = Array.isArray(actions) ? actions : [];
  const stolen = list.filter((a) => STEAL_VERBS.includes(String((a && a.type) || "").toLowerCase()));
  return stolen.length <= 1 ? "pet" : "steal";
}

function displayBounds(screen) {
  try {
    const pt = screen.getCursorScreenPoint();
    return screen.getDisplayNearestPoint(pt).bounds;
  } catch {
    return screen.getPrimaryDisplay().bounds;
  }
}

/**
 * @param {boolean} on
 * @param {{
 *   mode?: "pet"|"steal",
 *   BrowserWindow?: Function,
 *   screen?: object,
 *   path?: object,
 *   rootDir?: string,
 *   protect?: boolean,
 * }} deps
 */
function setActingBezel(on, deps) {
  const mode = deps && deps.mode === "pet" ? "pet" : "steal";
  if (!on) {
    closeBezel();
    return { ok: true, on: false, mode: null };
  }
  const { BrowserWindow, screen, path, rootDir } = deps || {};
  if (!BrowserWindow || !screen || !path || !rootDir) {
    return { ok: false, on: false, error: "missing deps" };
  }
  if (isOpen() && currentMode === mode) return { ok: true, on: true, mode };

  const html = path.join(rootDir, "acting-bezel.html");
  if (isOpen()) {
    currentMode = mode;
    bezel.loadFile(html, { hash: mode }).catch(() => {});
    return { ok: true, on: true, mode };
  }

  const bounds = displayBounds(screen);
  bezel = new BrowserWindow({
    x: bounds.x,
    y: bounds.y,
    width: bounds.width,
    height: bounds.height,
    frame: false,
    transparent: true,
    alwaysOnTop: true,
    skipTaskbar: true,
    focusable: false,
    hasShadow: false,
    show: false,
    webPreferences: {
      nodeIntegration: false,
      contextIsolation: true,
    },
  });
  const protect = deps.protect !== false;
  try {
    bezel.setContentProtection(protect);
  } catch {
    /* platform may not support */
  }
  bezel.setIgnoreMouseEvents(true);
  try {
    bezel.setAlwaysOnTop(true, "screen-saver");
  } catch {
    /* ok */
  }
  currentMode = mode;
  bezel.loadFile(html, { hash: mode }).catch(() => {});
  bezel.once("ready-to-show", () => {
    if (bezel && !bezel.isDestroyed()) bezel.showInactive();
  });
  bezel.on("closed", () => {
    bezel = null;
    currentMode = null;
  });
  return { ok: true, on: true, mode };
}

function applyProtection(protect) {
  if (!isOpen()) return { ok: true, applied: false };
  try {
    bezel.setContentProtection(Boolean(protect));
    return { ok: true, applied: true };
  } catch {
    return { ok: true, applied: false };
  }
}

module.exports = { setActingBezel, applyProtection, isOpen, modeForPlan, STEAL_VERBS };
