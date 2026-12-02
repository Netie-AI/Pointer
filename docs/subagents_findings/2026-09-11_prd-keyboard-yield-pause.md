---
keywords: keyboard-yield, pause, breathing-light, steal-control, f36, f42, f35, uacc, mandate-chip, btn-pause, abortPlan
main_idea: Mode B F36. Do not silently steal the keyboard. HUD Pause is mic-only and cannot stop Crew UACC. Type yield-chip / yield-pause / yield-loop-dr. F35 bezel tokens superseded. Recommended yield-pause.
date: 2026-09-11
kind: prd_intake
product: Pointer
---

# PRD intake - keyboard yield / pause-acting (Mode B)

PREFLIGHT: HIT. Reuse `2026-09-11_prd-steal-control-overlay.md` (F35). This dump is not F27 / F38 / F39 / F35 tokens.

## Nearness (no percent)

Artifacts this run (~17:25 +08):

1. Pointer process DOWN -- no Pointer / NetieClicks / NetiePointer PID. Buyer cannot pause a steal that is not on this HUD.
2. Engine `:8010/health` 200 pack dms. `:8011` DOWN.
3. Crew `:8020/crew/health` 200 `computer_control` true. UACC handshake failed, armed, not running, tools []. windows-mcp idle-armed (keep frozen). `:8023` DOWN.
4. OpenVault `:5000` TCP up. Control `:8040` up.
5. Open gh: Pointer #66 QUEUED, #29 #7 #4 OPEN; zero `ready` children.

Landing is Marketing-owned; Pointer has no `landing/`. Buyer-visible acting loop is not a delivered path.

## Analog

TAS lane 5: live Pointer `D:\Pointer`. Analog `D:\Cortex\Windows-MCP` ALREADY / frozen. UACC is the only OS mouse. BAN n8n / grok-bot / Guaca AGPL / OpenWillow wholesale GPL / leaked Claude Code / Activepieces 665.

## Code verify (named files)

| Claim | File | Fact |
|---|---|---|
| Pause button | `electron/hud.html` `#btn-pause`; `hud.js` click returns unless mic/system armed; `hud:setPaused` | Stops hearing. Does not set `abortPlan`. |
| Capture pause | `electron/netie/capture-gate.js` "stop hearing me" | Audio frames only. |
| Mandate Stop | `hud.html` `#mandateStopBtn`; `main.js` `hud:revokeMandates`; `mandate.js` | Revokes Pointer unattended grants. Not Crew UACC. |
| Esc kill | `main.js` `grabKillSwitch` | Plan-only. Lifetime Esc would steal Esc from every other app. |
| Acting pulse | `hud.css` `.mandate-dot` `mandate-pulse`; `#mandateChip` | HUD-only. Not a bezel. Hidden unless a mandate is live. |
| Who injects keys | `driver.js` SendInput leftover; Crew UACC; F40 `execute_actions` 09:44 | UACC is the OS mouse. Pointer HUD confirm. |
| Overlay | `overlay.html` Frame crop | Not acting-state. |

## Split

| Ask | Route |
|---|---|
| R1 keyboard yield | none -- Pointer PRD amendment NEEDS-YOU F36 + Cursor/Crew ops (do not UACC-type over the user) |
| R2 breathing light | still surface amendment; F35 tokens superseded by F36 `yield-loop-dr` |
| R3 pause-acting | none -- PRD amendment. Existing pause is capture-only |
| R4 whole take/give-back loop | none -- PRD amendment. Contends overlay/hud |
| R5 think before Act | already Affirm + `/dms/secure`. Refuse unattended |

## Refused

- Silent keyboard steal while the human is typing
- Expanding OPEN #66 into overlay identity
- Pointer as second mouse (P-05 / P-09 stay parked)
- Clicky ring / stage orb / floating buddy
- Unattended / hidden Act (F24-F27, F29 R5)
- Minting a sixth epic (open #4 #7 #66)
- Using windows-mcp because it is idle-armed
- Treating anger as `bezel-yes-dr`

## NEEDS-YOU

F36 type exactly one token (F35 `bezel-no` / `bezel-yes-dr` superseded; do not type both):

1. `yield-chip` -- yield keyboard when the human is typing; mandate chip + #66 ticker stay the only acting disclosure; HUD pause stays mic; no bezel.
2. `yield-pause` -- yield + Pause/Stop must halt Pointer driver AND Crew UACC inject (not just mic); still no screen-edge bezel; still Hard rule 3 / DR-0002. Recommended.
3. `yield-loop-dr` -- whole loop including breathing bezel; founder will accept a DR amending Hard rule 3 / PRD surface (not Frame crop, not buddy, no `backdrop-filter`). Still UACC-only. Still Affirm + `/dms/secure`.

Still required elsewhere (this dump is not those picks):

- F27 `1` / `2` / `3` / `queue`
- F38 `gated` / `narrow-ping` / `launch-ping` / `refuse`
- F39 `pet-no` / `pet-yes-dr`

## Next agents

- epic-agent: no (no #66 expansion; no new epic)
- ticket-runner: no (Pointer open issues have zero `ready` children; #66 QUEUED)

Status: NEEDS-YOU
