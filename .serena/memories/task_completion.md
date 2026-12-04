# Task Completion

core/HullBreach.Core(.Tests): `cd core && dotnet test HullBreach.Core.Tests` must pass before considering any ClarityCalculator/puzzle-logic change done. dotnet-sdk IS installed on this machine (verified: `dotnet --list-sdks` -> 10.0.113; no net8.0 runtime present, so project TargetFrameworks must track whatever's actually installed, not assumed defaults -- the test project was originally net8.0 and had to be bumped to net10.0 to run here). As of the last run: 24/24 tests passing.

unity/HullBreach: no automated Unity tests exist yet (no EditMode/PlayMode test assemblies created). Opening the project and confirming it loads without console errors is the current bar; see `mem:suggested_commands` for the direct-Editor launch command (Hub is broken).

For any change: commit and push to origin master via the `gh auth switch --user Bots` dance in `mem:suggested_commands` -- this repo has been direct-to-master so far, no branch/PR flow adopted yet despite that being flagged as a future intention once multiplayer/scene content lands.