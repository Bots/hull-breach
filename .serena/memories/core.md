# Hull Breach — Core

2-4 player co-op extraction roguelike design project. No game code yet (status: design phase, see README.md "Status" section).

Source map: README.md (pitch + session structure + puzzle room templates), docs/MVP_PLAN.md (granular build plan, phases 0-10), docs/ROADMAP.md (1.0 milestones, coarser grain).

Signature mechanic: distance/interference-based voice-comms degradation (ClarityCalculator, per MVP_PLAN Phase 3) — the riskiest, most load-bearing system in the design; MVP_PLAN explicitly calls it out as validate-in-isolation-before-building-on-top.

See `mem:tech_stack` for the planned (not yet implemented) engine/networking stack, `mem:suggested_commands` for git/push account gotchas, `mem:task_completion` for what "done" means pre-code.