---
keywords: attended-resume, yield, f38, f48, f18, f36, bezel, approve, scheduled, uacc, btn-pause, pointer-66, driver-js
main_idea: Mode B Pointer F38 / Cortex F48 / Crew F18. Bezel then Approve then Crew UACC. Yield when the human chats. Continue on Resume. Scheduled Act stays Cortex F38. HUD Pause is mic-only. Do not expand #66. F36 tokens superseded. F37 bezel pick stands.
date: 2026-09-13
kind: prd_intake
product: Pointer
---

# PRD intake - attended resume loop (Mode B)

PREFLIGHT: HIT. Reuse F36 yield, F37 bezel-yes-all, F35 overlay, Cortex F40 code-behind, F33 session grant. This dump is not F27 / Cortex F38 / F39 / F40 picks. F37/F43 bezel+pet picks stand.

## Nearness (no percent)

Artifacts this run (~17:20 +08 Sunday 2026-09-13):

1. Pointer process DOWN -- no Pointer / NetieClicks / NetiePointer PID. Buyer cannot see DR-0007 bezel or press Pause.
2. Engine `:8010/health` 200 pack dms. `:8011` DOWN.
3. Crew `:8020` and `:8023` DOWN. No live UACC Approve chip.
4. OpenVault `:5000` TCP up; `/health` 404. Control `:8040/healthz` 200. DMS `:8090` LISTEN.
5. Open gh: Pointer #66 #29 #7 #4 OPEN; zero `ready` children. Cortex GRANT #202-#205 OPEN QUEUED; zero Cortex `ready`.

Landing is Marketing-owned; Pointer has no `landing/`. Attended bezel-then-Approve-then-UACC is not a delivered path. Bezel code exists on disk (`electron/acting-bezel.html`, `electron/netie/acting-bezel.js`) but the HUD is not running.

## Analog

TAS lane 5: live Pointer `D:\Pointer`. Analog `D:\Cortex\Windows-MCP` ALREADY / frozen. UACC is the only OS mouse. BAN n8n / grok-bot / Guaca AGPL / OpenWillow wholesale GPL / leaked Claude Code / Activepieces 665. Do not load Windows-MCP beside UACC.

TAS lane 1: live Crew `D:\Cortex\CortexOS\crew`. Cortex is the only engine. Cortex has no UI organ (F3).

## Code verify (named files)

| Claim | File | Fact |
|---|---|---|
| Pause button | `electron/hud.html` `#btn-pause`; `hud.js` click returns unless mic/system armed; `hud:setPaused` | Stops hearing. Does not set `abortPlan`. Spoken resume in `capture-gate.js` is continue-recording, not Act resume. |
| Capture pause | `electron/netie/capture-gate.js` "stop hearing me" | Audio frames only. |
| Mandate Stop | `hud.html` `#mandateStopBtn`; `main.js` `hud:revokeMandates`; `mandate.js` | Revokes Pointer unattended grants. Not Crew UACC. |
| Esc kill | `main.js` `grabKillSwitch` | Plan-only. Lifetime Esc would steal Esc from every other app. |
| Acting bezel | `acting-bezel.js` / `acting-bezel.html`; `main.js` `setActingBezel` inside `executeApproved` | Turns on AFTER Affirm, during SendInput. Not bezel-then-Approve. Mandate grant also lights steal mode. |
| Who injects keys | `driver.js` SendInput leftover; Crew UACC `execute_actions` | UACC is the OS mouse. Pointer HUD confirm. Do not grow `driver.js`. |
| Crew Approve | `CortexOS/crew/policy.py` mutating -> CONFIRM | Per-call Approve KEEP. No yield-on-chat. `TAKEOVER` is login/2FA, not steal-control. |
| Yield playbook | `CortexOS/crew/skill_packs/computer-use.md` | No yield / wait-on-chat / Resume clause. |
| Scheduled | `scheduled_work.py` `OPERATOR_KINDS` github/pr_create/review/build/email | No computer-use. `routine_scheduler.start()` tests-only. |
| Crew resume | `runtime.py` resume queued user turns | Process restart, not spoken Resume. |
| #66 | live gh EPIC-P10 OPEN | Grant HUD. Do not expand into overlay identity or yield loop. |

## Split

| Ask | Route |
|---|---|
| R1 visible acting effect THEN Approve THEN takeover | none -- Pointer PRD amendment NEEDS-YOU. F37 bezel pick stands; order today is Approve then bezel. Not #66. |
| R2 run unless scheduled (attended default; scheduled is a separate grant) | scheduled OS Act = still Cortex F38 tokens (do not rewrite). `scheduled_work` has no computer-use. Hidden unattended still refused. |
| R3 when the human chats / types, WAIT (yield keyboard) | none -- PRD amendment. F36 R1 still binds. F36 tokens superseded by this row. |
| R4 continue only on Resume | none -- PRD amendment. HUD Pause/Resume is mic. Crew resume is queue restart. |
| R5 prefer Crew/UACC code behind the grant | KEEP F40. Not this Cursor chat. Do not grow `driver.js`. Playbook yield sentences are LIVE leftover (coordinator may patch `computer-use.md` now; that does not implement detect). |

## Live vs amendment

| Ask | Live path | Amendment |
|---|---|---|
| Bezel pixels (F37 / DR-0007) | code on disk; process DOWN | -- |
| Bezel BEFORE Approve | missing; bezel is inside `executeApproved` | Pointer F38 |
| Affirm / Crew per-call Approve | already law | do not skip |
| Yield when human types | refused as silent steal (F36); no detect | F38 |
| Resume to continue Act | missing | F38 |
| Pause halts UACC | missing; Pause is mic | only if they pick `pause-halts-uacc` |
| Scheduled computer-use | none | still Cortex F38; do not pick `scheduled-takeover` |
| Crew UACC `execute_actions` | F40 KEEP | live tools [] until Crew rebind (Crew DOWN this probe) |
| Cursor chat as mouse | refuse | -- |

## Refused

- Silent keyboard steal while the human is typing
- Hidden / unattended Act (F24-F27, F29 R5)
- Expanding OPEN #66 into overlay / yield identity
- Pointer as second mouse (P-05 / P-09 stay parked)
- Growing `driver.js`
- Clicky ring / stage orb / floating buddy
- Minting a sixth epic (open #4 #7 #66)
- Using windows-mcp because it might arm
- Treating this dump as Cortex F38 `gated` / `narrow-ping` / `launch-ping` / `refuse`
- Treating this dump as F27 `3`
- Rewriting F37 `bezel-yes-dr` / F39 narrowed pet / F40 playbook KEEP

## NEEDS-YOU

F36 `yield-chip` / `yield-pause` / `yield-loop-dr` superseded (do not type those). F37 bezel pick stands. Type exactly one token:

1. `attended-resume` -- visible bezel (already F37) THEN Affirm/Approve THEN Crew UACC takeover; yield when the human chats/types; continue only on Resume (or equivalent); HUD Pause stays mic; Mandate Stop stays Pointer grants; scheduled OS Act stays Cortex F38. Recommended.
2. `pause-halts-uacc` -- yield + Pause/Stop must halt Pointer driver AND Crew UACC inject (not just mic). No Resume-as-continue. No bezel-before-Approve reorder. No scheduled.
3. `scheduled-takeover` -- attended loop PLUS scheduled OS Act without a fresh attended Approve. Hits Cortex section 3 Unattended Act. Recommended: do not pick.

Still required elsewhere (this dump is not those picks):

- F27 `1` / `2` / `3` / `queue`
- Cortex F38 `gated` / `narrow-ping` / `launch-ping` / `refuse`

## Next agents

- epic-agent: no (no #66 expansion; no new epic; wait token + WIP slot)
- ticket-runner: no (Pointer open issues have zero `ready` children; #66 OPEN; GRANT QUEUED)

Status: NEEDS-YOU
