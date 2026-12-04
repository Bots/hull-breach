# Task Completion

core/HullBreach.Core(.Tests): `cd core && dotnet test HullBreach.Core.Tests` must pass before considering any ClarityCalculator/puzzle-logic change done. dotnet-sdk IS installed on this machine (verified: `dotnet --list-sdks` -> 10.0.113; no net8.0 runtime present). As of the last run: 24/24 tests passing.

unity/HullBreach: two real automated test harnesses exist in
Assets/Editor/ -- SmokeTestRunner.cs (Phase 0.7: 2 peers connect +
spawn in Bootstrap.unity) and LobbySmokeTestRunner.cs (Phase 1.5:
Connector A creates a room by code, Connector B joins by that exact
code, both land in the same session with the LobbyManager singleton
spawned once). Both PASS as of the last run, re-verified together
(no regression) after Phase 1.5 landed. For ANY future networking
change, extend one of these harnesses rather than only eyeballing a
manual Play session; see `mem:environment/unity_setup` + the
unity-game-development skill for pitfalls that will SIGSEGV the Editor
or silently fake-null asset references if skipped (allowUnsafeCode,
EditorSceneManager.OpenScene reference invalidation, Spawn vs
SpawnAsync, multi-peer SceneManager.GetActiveScene unreliability).
Beyond that, a plain `-batchmode -nographics -quit` pass with
`grep -c "error CS"` == 0 is still the baseline bar for any script
change; see `mem:suggested_commands` for the direct-Editor launch
command (Hub is broken).

For any change: commit, then push to BOTH `forgejo` and (via the
`gh auth switch --user Bots` dance) `origin` -- see
`mem:suggested_commands`. Still direct-to-master, no branch/PR flow
adopted yet despite that being flagged as a future intention once
multiplayer/scene content lands.