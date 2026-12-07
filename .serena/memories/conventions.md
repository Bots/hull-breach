# Conventions

Docs-first repo originally; now a real Unity project exists at unity/HullBreach/ plus a standalone pure-logic library at core/ (see `mem:core` and `mem:tech_stack`). README.md is the pitch/overview, docs/MVP_PLAN.md and docs/ROADMAP.md hold the plans and get their checkboxes/notes updated as phases land -- keep README's "Plans" section links in sync if either doc is renamed or moved.

Unity code layout follows MVP_PLAN Phase 0's proposal:
Assets/Scripts/{Networking,Player,Gameplay,Comms,Editor-adjacent test
harnesses live in Assets/Editor/ not Assets/Scripts/}, Assets/{Scenes,
Prefabs,Art}. Note "Gameplay" ended up as the catch-all for puzzles/
airlocks/zones rather than a separate "Puzzles" folder per the
original Phase 0 proposal -- follow what Assets/Scripts actually looks
like now, not the literal Phase 0 text.

Established C# patterns (see ConfluxVentsPuzzle.cs as the reference
implementation, then CipherLockPuzzle.cs/DeadMansSwitchPuzzle.cs which
copied it): a puzzle is a self-contained NetworkBehaviour implementing
IPuzzleRoom with [Networked] state and RPC-driven attempts
(RpcSources.All, RpcTargets.StateAuthority), OnGUI for MVP-pass UI
(real Canvas/TMP is Phase 8, not now), and a runtime SetGatedAirlock()
setter rather than a prefab-time serialized reference (the airlock and
the puzzle are separate NetworkObjects spawned independently by
DiveSceneBootstrap, so neither exists at prefab-authoring time).
Interactable props (VentLever, KeypadSlot, PressurePlate) are plain
MonoBehaviours, not NetworkBehaviours -- they have no state worth
replicating themselves, they just forward "this was interacted with"
up to the puzzle NetworkBehaviour via a public Request* method, which
is the actual networked authority. core/HullBreach.Core.Puzzles has
separately-tested pure logic for these same puzzles, but the Unity
wrappers do NOT call into it -- they diverge in practice (see
`mem:task_completion`); don't assume editing one updates the other.

No code conventions beyond the above are established yet.