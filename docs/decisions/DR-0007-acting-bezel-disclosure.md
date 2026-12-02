---
status: proposed
date: 2026-09-11
decision-makers: founder
---

# DR-0007 - Acting bezel discloses when Pointer (Cortex's hand) has the keys

## Context and Problem Statement

Pointer F35 (2026-09-11) asked: when the agent steals keyboard and mouse, show a
shader and breathing light around the laptop screen. If the job is one small
task, use a virtual pet instead of the full steal overlay.

F35 routed that as a PRD amendment (not #66). Mandate chip + grant ticker already
disclose in the HUD, which is invisible while the HUD is hidden (the default).
Frame overlay (`electron/overlay.html`) is region crop, not acting-state.

Founder reply F37 (~17:23 +08): yes all, scale and build, Pointer is Cortex's
hand. That picks F35 `bezel-yes-dr` and Cortex F39 `pet-yes-dr` narrowed: pet is
a corner accent of the same overlay, not the original hidden every-refresh pet.
Hidden unattended Act stays refused. UACC stays the only OS mouse. Do not grow
`driver.js`. Do not expand Pointer#66. IDs 0005 and 0006 live on other branches;
this record is 0007.

## Considered Options

- Keep HUD chip only. Cheap. Fails when HUD is hidden, which is how the app
  launches (`docs/PRODUCT_SURFACE.md`).
- Reuse Frame `overlayWindow`. Contends with crop, eats mouse (`setIgnoreMouseEvents(false)`).
- New click-through acting overlay. Chosen.

## Decision Outcome

**Accepted as disclosure, not identity.**

- Full bezel (mode `steal`) while a multi-verb Act plan or a live mandate has
  keyboard or mouse.
- Corner accent (mode `pet`) when the plan has at most one steal verb.
- Click-through, `focusable: false`, cursor's display, no `backdrop-filter`.
- Mandate chip Stop remains the human end-control. Bezel does not eat clicks
  and does not grant anything.

**Still banned:** cursor-following chat bubbles, Clicky ring, stage orb,
hidden/unattended Act, Pointer as a second mouse, Cowork chrome copy.

`CLAUDE.md` Hard rule 3 keeps the ban list and adds this overlay as the allowed
acting disclosure.

## Consequences

Act and mandate paths in `electron/main.js` must turn the overlay on and off.
A grant the user cannot see on the glass is still not consent (same as the chip).
Confirmation: `test/invariants/acting-bezel.test.js` under `npm test`.
