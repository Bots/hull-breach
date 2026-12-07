# Hull Breach

A 2-4 player co-op extraction roguelike. Your crew boards a procedurally
assembled derelict ship to salvage tech. The ship is sealed into isolated
sections, so the crew splits up, and the only way to coordinate is a comms
system that degrades with distance and interference — meaning the real
puzzle is "can you describe what you're looking at before the signal cuts
out," not just "can you solve the cipher." Something is loose on the ship.
You have a clock. Permadeath is per-crew-member, carried on your squad's
save file, not per-run.

Inspiration: Destiny raid encounter design (asymmetric information,
synchronized action, role rotation) crossed with the "friendslop" co-op
extraction genre (Lethal Company, R.E.P.O., Content Warning).

## Plans

- [`docs/MVP_PLAN.md`](docs/MVP_PLAN.md) — granular, phase-by-phase build
  plan for the MVP (project setup through friend-group playtesting).
- [`docs/ROADMAP.md`](docs/ROADMAP.md) — higher-level milestone roadmap
  from MVP through 1.0 launch.

## Session structure (one "dive")

1. **Lobby** — pick a derelict (difficulty/biome tier); each player picks a
   role loadout from their unlocked skill tree.
2. **Boarding** — the ship is procedurally split into 3-5 sealed sections
   connected by airlocks that require multi-player unlock sequences (the
   first puzzle, happens immediately, forces the split).
3. **Mid-dive** — players explore separate sections, hit 2-4 puzzle rooms
   plus loot/hazard rooms, relay info over degrading comms, and
   re-converge for the boss/core room.
4. **Exit** — extract via the shuttle bay (timed, often needs the whole
   crew present plus a final sync-puzzle to unseal it) or push one more
   section for better salvage at escalating risk.
5. **Debrief** — salvage is spent on skill tree nodes; dead crew are gone;
   survivors carry scars (minor permanent debuffs/buffs) into the next dive.

## The signature mechanic: degrading comms

- Comms have a range + interference meter, visualized as audio distortion
  (not a hard cutoff) — the further apart players are or the more
  electrical hazards nearby, the more words get chewed up. This is
  deliberate unreliable-narrator design: you sometimes mishear, creating
  real "wait, did you say LEFT symbol or THIRD symbol" raid-chat energy
  without scripting it.
- Comm relays are a placeable, limited resource (like Lethal Company
  walkies but one-time-use beacons) — players can burn an inventory slot
  to drop a relay that clears interference in an area, turning it into a
  build/resource-management decision rather than pure flavor.
- Some puzzle rooms *require* the degraded state (encrypted ship logs that
  only reveal symbols when comms are quiet, forcing someone to stand
  silently while others wait) — so degradation is sometimes the puzzle
  itself, not just friction.

## Puzzle room templates (raid mechanics, reskinned)

1. **Conflux Vents** (Vault of Glass confluxes) — pressure plates light up
   on a timer in a sequence visible only on one player's console; others
   must be told which vent to seal and in what order before the room
   overpressurizes.
2. **Cipher Lock** (Vow of the Disciple symbols) — one section has glowing
   glyphs etched on a bulkhead; another has a keypad with the same glyph
   set in a different order. Glyphs must be called out and matched under
   time pressure.
3. **Dead Man's Switch** (King's Fall "pay respect" sync) — multiple
   players hold position on separate plates and must release
   simultaneously on a countdown called by whoever can see the master
   timer; early or late release triggers a hull breach alarm.
4. **Core Carry** (Vow's light-carrying) — someone picks up an unstable
   reactor core that damages them over time and must hand it off
   station-to-station through doors that only open for the carrier,
   racing a meltdown timer while others clear the path.
5. **Blackout Patch** (Deep Stone Crypt operator/scanner) — one player at
   a terminal can "see" the room's hazards (turret arcs, vents) only
   through a scanner feed and must guide a blind partner physically
   walking through it in real time.
6. **Silent Room** (forced-degradation puzzle) — comms must be clear/quiet
   for an encrypted log to decrypt, forcing the team to coordinate
   silence. Leans into friendslop chaos on purpose.

## The threat

A roaming entity (or several, scaling with dive tier) that reacts to noise
and alarms (wrong-synced puzzles, stealth failures) rather than patrolling
blindly, tying combat pressure directly to puzzle performance — getting a
puzzle wrong has real stakes beyond lost time, same as a raid wipe.

## Skill tree

Four branches, chosen per-character at the lobby, respec-able between
dives using salvage. Every node changes what information you have or how
you can act on it — not generic stat bloat:

- **Signal (comms)** — extend range, reduce distortion, a free "ghost
  call" callout even at zero signal, passive relay deploys.
- **Scan (information)** — auto-reveal one extra data point in a puzzle
  room, briefly detect the threat's position, X-ray through one wall.
- **Systems (manipulation)** — faster hacking/terminal interaction,
  remote-trigger one switch from your own section, override a failed sync
  puzzle once per dive at a resource cost.
- **Mobility/Survival** — airlock sprint, one revive-from-death charge,
  carry capacity for relays/tools.

## Meta-progression / roster

A named crew roster (Hades/Darkest Dungeon style). Each dive risks
permadeath for whoever's in the field; dead characters are gone but unlock
cosmetic/lore and a small account-wide salvage bonus ("in memoriam"), so
death isn't purely punishing. New recruits start with zero skill points —
you rebuild. This keeps roguelike stakes while giving a reason to level
multiple builds across a group where people want different roles dive to
dive.

## Tech stack

- **Engine**: Unity + C# — the de facto standard for this genre (fast
  prototyping, physics jank that doubles as a feature, and the biggest
  pool of networking/asset-store tooling built for exactly this kind of
  game).
- **Networking**: Photon (PUN2/Fusion) is the likely pick over Netcode for
  GameObjects specifically because Photon Voice handles distance-based
  proximity audio natively — which the comms-degradation mechanic depends
  on.
- **Assets**: budget low-poly packs (e.g. Synty-style) plus
  Freesound.org/Kenney.nl for SFX to keep scope sane while validating the
  puzzle design first, consistent with how the rest of this genre ships.

## MVP scope (vertical slice)

- 1 derelict layout
- 3 puzzle room types: Conflux Vents, Cipher Lock, Dead Man's Switch
  (cheapest to prototype without full scanner-vision tech)
- 1 threat type
- A bare-bones comms-distortion audio filter
- 8-10 skill tree nodes split across Signal/Scan

Goal: validate the actual hook — does making friends communicate under
uncertainty feel fun or just annoying — before investing in art, roster
meta-progression, or more room types.

## Status

MVP in progress. Real Unity project at unity/HullBreach/: Phases 0-4 of
docs/MVP_PLAN.md are done and automated-test-verified (player/
movement/lobby, hand-built 5-section ship layout, comms degradation,
all 3 puzzle room types wired into a playable lobby -> dive -> solve
all 3 puzzles -> extraction loop). Phase 5 (Threat AI) and Phase 6
(skill tree) have not started. See docs/MVP_PLAN.md for granular
phase status and `.serena/memories/task_completion.md` for the exact
automated-test coverage.
