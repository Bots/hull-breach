# Task Completion

core/HullBreach.Core(.Tests): `cd core && dotnet test HullBreach.Core.Tests` must pass before considering any ClarityCalculator/puzzle-logic change done. dotnet-sdk IS installed (dotnet --list-sdks -> 10.0.113). 24/24 tests passing as of last run.

unity/HullBreach: three automated test harnesses in Assets/Editor/ --
SmokeTestRunner.cs (Phase 0.7 connectivity), LobbySmokeTestRunner.cs
(Phase 1.5 create/join by code), DiveSmokeTestRunner.cs (Phase 1.6
ready->dive->scene-transition->spawn chain). All 3 PASS as of the
latest run (re-verified together after every change in a batch, no
regression). For ANY future networking/gameplay change, extend one of
these or add a new one -- don't just eyeball Play Mode. See the
unity-game-development skill for pitfalls that WILL bite silently:
allowUnsafeCode/domain-reload SIGSEGV, EditorSceneManager.OpenScene
fake-nulling asset refs, Spawn vs SpawnAsync, multi-peer
SceneManager.GetActiveScene unreliability, and a cross-scene-transition
fake-null breaking an early-return guard in a poll loop (check
completion BEFORE any code path that could re-trigger a lookup for
something a scene transition just removed). Baseline bar for any
script change regardless: `-batchmode -nographics -quit` with
`grep -c "error CS"` == 0; see mem:suggested_commands for the direct
Editor launch command (Hub is broken for batchmode).

IMPORTANT: there are TWO clones of this repo on disk --
/home/bots/Work/hull-breach (where all dev/testing happens, dual-
remote-synced) and /home/bots/hull-breach (the user's separate working
copy, opened live in their Editor GUI for manual playtesting). NEVER
run a batchmode Editor process against a path while a live GUI Editor
is open on that SAME path -- two Unity processes writing the same
Library/ cache concurrently corrupts it. Check `pgrep -af hull-breach`
first. The user's clone needs its own `git pull` to pick up new
commits; it won't happen automatically.

For any change: commit, then push to BOTH `forgejo` and (via the
`gh auth switch --user Bots` dance) `origin` -- see
mem:suggested_commands. Still direct-to-master, no branch/PR flow
adopted yet.

Phase 1 (player/lobby/interact) is fully done and automated-test-
verified. Phase 2 (ship layout): 2.3 Airlock.cs and 2.4
CommsZone.cs/PlayerSectionTracker.cs are written and wired into a
test room via DiveSceneScaffolder, but NOT yet covered by a dedicated
automated test (only compile + scene-wiring + the existing regression
suite). 2.1 (paper layout design) and 2.2 (ProBuilder greybox of the
real layout) are explicitly left to the user -- that's level-design
judgment, not scripting, per the established division of labor.