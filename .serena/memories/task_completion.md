# Task Completion

core/HullBreach.Core(.Tests): `cd core && dotnet test HullBreach.Core.Tests` must pass before considering any ClarityCalculator/puzzle-logic change done. dotnet-sdk IS installed on this machine (verified: `dotnet --list-sdks` -> 10.0.113; no net8.0 runtime present, so project TargetFrameworks must track whatever's actually installed, not assumed defaults -- the test project was originally net8.0 and had to be bumped to net10.0 to run here). As of the last run: 24/24 tests passing.

unity/HullBreach: a real automated test harness now exists --
Assets/Editor/SmokeTestRunner.cs enters Play Mode in batchmode, polls
for N connected NetworkRunners + spawned NetworkObjects, and exits with
code 0/1. Phase 0.7 checkpoint (MVP_PLAN.md) has been run for real and
PASSED (2 Shared-mode peers connected + spawned over Photon's real cloud
relay in 3.4s) -- not just claimed. For ANY future networking change,
extend this harness rather than only eyeballing a manual Play session;
see `mem:environment/unity_setup` for the allowUnsafeCode/domain-reload
pitfalls that will SIGSEGV the Editor if skipped when running it.
Beyond that harness, a plain `-batchmode -nographics -quit` pass with
`grep -c "error CS"` == 0 is still the baseline bar for any script
change; see `mem:suggested_commands` for the direct-Editor launch
command (Hub is broken).

For any change: commit, then push to BOTH `forgejo` and (via the
`gh auth switch --user Bots` dance) `origin` -- see
`mem:suggested_commands`. Still direct-to-master, no branch/PR flow
adopted yet despite that being flagged as a future intention once
multiplayer/scene content lands.