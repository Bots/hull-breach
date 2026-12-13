# Hull Breach — Core

2-4 player co-op extraction roguelike. Production has started: real Unity project at unity/HullBreach/, plus a standalone pure-logic library+tests at core/HullBreach.Core(.Tests). See README.md "Status" for the latest high-level state.

Source map: README.md (pitch + session structure + puzzle room templates), docs/MVP_PLAN.md (granular build plan, phases 0-10), docs/ROADMAP.md (1.0 milestones, coarser grain), docs/HDRP_ART_UPGRADE_PLAN.md (Built-in RP -> HDRP visual upgrade, phases 1-5).

Signature mechanic: distance/interference-based voice-comms degradation (ClarityCalculator, per MVP_PLAN Phase 3) — the riskiest, most load-bearing system in the design; MVP_PLAN explicitly calls it out as validate-in-isolation-before-building-on-top.

See `mem:tech_stack` for the engine/networking stack and what's wired vs. still planned, `mem:environment/unity_setup` for Unity Hub/licensing quirks on this machine (Hub crashes, use workarounds there, not GUI), `mem:suggested_commands` for exact launch/git commands, `mem:task_completion` for what "done" means right now, per-phase status (incl. the in-flight HDRP visual upgrade, docs/HDRP_ART_UPGRADE_PLAN.md) and HDRP lighting pitfalls.