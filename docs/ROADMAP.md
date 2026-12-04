# Hull Breach — 1.0 Roadmap

This is intentionally less granular than `docs/MVP_PLAN.md`. Treat it as a
milestone map to re-plan from once the MVP checklist (Phase 9 of the MVP
plan) is actually true — don't start building 1.0 content on an unproven
core loop.

Each milestone below assumes the previous one shipped internally and was
played, not just built.

---

## Milestone A — Alpha: "content pass 1"

Goal: prove the loop holds up with more variety and less hand-holding than
the MVP's single fixed layout.

- Expand the puzzle room library from 3 to 6 types: add **Core Carry**
  (unstable reactor core hand-off), **Blackout Patch** (scanner/blind
  partner guidance), and **Silent Room** (comms-must-be-quiet decryption).
- Add a 2nd threat type, plus a basic "elite" variant of the first threat
  for higher-tier dives.
- Replace the single hand-built layout with a procedural section/airlock
  generator: a room-graph generator that picks N sections, assigns one
  puzzle room per section from the now-6-wide pool, and randomizes
  connection order. Keep it simple (template-based room graphs, not fully
  freeform) — this genre consistently over-invests in procgen before
  validating the moment-to-moment loop; resist that here too.
- 2-3 derelict "biomes" — reskins with distinct visual/audio theming and a
  difficulty tier (interference baseline, threat density, puzzle timers).
- Finish the skill tree: add the Systems and Mobility/Survival branches,
  bringing the full tree to ~30-40 nodes across 4 branches.
- Named crew roster with real permadeath (replacing MVP's shared currency
  pool with per-character progress) and the "in memoriam" bonus for
  characters lost.
- "Scars" system: minor permanent buffs/debuffs applied to survivors after
  a dive where the crew took heavy losses.

## Milestone B — Beta: "content complete, systems polish"

Goal: everything a reviewer or a new friend group would judge the game on
exists in a rough-but-complete state.

- Difficulty/tier scaling across derelicts, feeding a real risk/reward
  dive-selection screen (replacing the Alpha's flat difficulty knobs).
- Fully implement the "push deeper" escalating-risk choice (MVP/Alpha had
  this as a stub) with real escalating hazard/reward curves.
- Light cosmetics/crew customization (skins, name tags) — scope small,
  this is not the game's selling point.
- Accessibility pass: a visual transcript/subtitle option for degraded
  comms (so hearing-impaired players or bad-mic situations aren't locked
  out of the core mechanic), colorblind-safe puzzle symbol palettes,
  remappable controls (should already be close to free from Phase 8 of
  the MVP).
- Steam integration: achievements, rich presence, friend invites/lobby
  join. Decide here whether Photon remains the net layer at scale or
  whether Steam's own networking/relay makes more sense given expected
  concurrent player counts and Photon's pricing tiers.
- Closed beta with friend groups *outside* the original dev/test circle;
  structured feedback intake (the shared doc from MVP Phase 10 should
  evolve into a real survey/bug-tracker flow here).

## Milestone C — Release candidate

Goal: ready to show strangers money for it.

- Full audio/art pass — either commit properly to a cohesive custom look,
  or deliberately commit to staying on purchased low-poly packs
  (Synty-style) cheaply and lean into the stylization rather than half-
  upgrading. Decide based on budget/team, don't drift into it by default.
- Store page, trailer, capsule art, press kit.
- Performance and stability pass: crash reporting, opt-in telemetry,
  server/relay cost modeling for Photon (or whatever net layer Milestone B
  settled on) at expected launch concurrency.
- Localization: UI/text only — voice comms are player-generated, so there
  is no VO localization burden, which is a genuine structural advantage of
  this design versus a narrated game.

## Milestone D — 1.0 launch

- Ship on Steam (and optionally itch.io in parallel).
- Launch-week support plan: hotfix cadence, live monitoring of
  crash/telemetry data, a lightweight on-call rotation if the team is more
  than one person.
- Post-launch roadmap teaser to publish at launch (don't leave players
  wondering if it's dead on day one): seasonal/rotating derelicts, new
  threat types, community puzzle-room voting, and a look at whether mod
  support makes sense — this genre's closest comparables (Lethal Company,
  R.E.P.O.) got significant long-tail engagement from their modding
  communities, and the puzzle-room framework from the MVP plan
  (`IPuzzleRoom`) is already shaped in a way that could be exposed to
  modders without much extra work.

---

## Open risks to revisit before committing to this roadmap

- **Procgen vs. curated content**: Milestone A bets on procedural section
  generation. If Alpha playtests show hand-curated layouts play
  meaningfully better (common in this genre — see PEAK/Lethal Company
  leaning on curated or lightly-randomized spaces over deep procgen),
  cut procgen scope and go curated-layouts-with-randomized-puzzle-
  placement instead. Don't sink Beta-level effort into procgen on faith.
- **Networking cost/scale**: Photon's per-CCU pricing needs real modeling
  before Milestone B's Steam integration decisions, not after.
- **Team bandwidth**: this roadmap assumes the team grows somewhat past
  MVP's 1-3 people (an artist, in particular, becomes necessary around
  Milestone C). If that growth doesn't happen, Milestone C's art pass is
  the piece most likely to need re-scoping down.
- **Playtest logistics**: the entire design depends on having a
  reasonably reliable 2-4 person test group through Alpha and Beta. If
  that group isn't sustainable, prioritize solo/duo-viable design
  adjustments (more AI-assistable puzzle variants) before adding more
  4-player-only content.
