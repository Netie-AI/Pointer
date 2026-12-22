# Hands

One long-lived Windows process that reads the controls of a window as short text and acts on them by ref.
Nothing to install: Windows PowerShell 5.1 and the UI Automation that ships in Windows.

| File | What it does |
|---|---|
| `core.cs` | All the rules: what is refused, the lines, refs, changes, steps, read-back, time limits. No Windows calls. |
| `uia.cs` | The Windows calls: one cached look per window, the app's own patterns first, then mouse and keys. |
| `host.ps1` | Compiles both and runs. JSON lines on stdin and stdout. Opens no port, writes no file. |
| `client.js` | Starts, restarts and talks to it from Node. Never sends a step twice. |
| `steps.js`, `observe.js` | Pointer's side: the shape check and what Cortex is asked. |
| `SelfTest.cmd` | Double-click on a Windows computer to test and time it. |

## Commands

One reply for each `id`. Unknown fields are refused.

    {"id":1,"cmd":"hello","refuse":["words that close a window"]}
    {"id":2,"cmd":"windows"}
    {"id":3,"cmd":"see","window":"w1","find":"Save","since":"k7f3a.4","budget":4000,"picture":true}
    {"id":4,"cmd":"do","look":"k7f3a.4","in":{"window":"w1","title":"notes.txt - Notepad","proc":"notepad"},"steps":[{"ref":"r12","act":"press","name":"Save","role":"button"}]}
    {"id":5,"cmd":"stop"}

A look: `look k7f3a.4 w1 "notes.txt - Notepad" notepad`, then lines like `r16 edit "File name" ="a.txt" [focus]`.
With `since`, `+` is new, `~` is changed, `- r2 r5` is gone.

Acts on a ref: press, type (replaces), add, check, uncheck, select, open, close, scroll (up, down, show), key.
Acts on an app: start (notepad, calculator, paint, excel, word, powerpoint, explorer), with `text` to write in its one
empty text box: `{"app":"notepad","act":"start","text":"hello"}`. Such a list needs no look first.
Acts on a window: front, key. Keys: enter, tab, shift+tab, space, backspace, delete, arrows, home, end, pageup,
pagedown, f2, f5, and ctrl with a s n z y f home end enter pageup pagedown. Esc stays the person's stop button.

## Rules

- A ref dies when its control is gone, renamed, or in a window that closed. It is refused, never guessed.
  The look id carries a tag for this run of the host, so a ref from before a restart is refused too.
- Every list names its one window (ref, title, app). It must still be that window, and it must be in front before each step:
  it is asked to the front once, and if another window keeps the front the list stops and nothing is sent.
- All steps are checked, on a fresh look, before the first one runs. Each step is read back. The list stops at the first miss.
- `press` cannot be checked in general. The note says what changed, or "nothing visible changed".
- Refused: Windows security and permission windows, password managers, banks and payments, Claude, Pointer and
  Crew, command windows, windows run as administrator, and a browser whose address cannot be read.
  `NETIE_HANDS_REFUSE=word;word` adds more. The bank list is names and addresses, so it can miss one: add yours.
- Password boxes are left out of the look by Windows itself. Card, PIN and code boxes are shown without their content.
- A step that runs out of time ends the process, so nothing can happen late.

Not covered: a command panel inside another app (VS Code, Cursor) looks like any other text box.

## Test

    npm run test:hands          (rules and gate, on any computer with PowerShell or mono)
    hands\SelfTest.cmd C:\out   (real Windows; writes hands-report.json and hands-report.txt there)
    npm run test:smoke:hands    (the same self test, run by CI on windows-latest)

Run on real Windows so far: Notepad and Calculator on the CI runner. Not yet: Excel, browsers, the mouse fallback,
administrator and permission screens, a scaled display.
