# Task Completion

core/HullBreach.Core(.Tests): once dotnet-sdk is installed, `cd core && dotnet test` must pass before considering any ClarityCalculator/puzzle-logic change done. As of this writing dotnet-sdk is NOT installed on this machine, so recently added logic (ClarityCalculator, ConfluxVentsLogic, CipherLockLogic, DeadMansSwitchLogic) is written carefully but UNVERIFIED by a real compiler/test run -- re-run the full suite at the first opportunity and treat any failure as higher priority than new feature work.

unity/HullBreach: no automated Unity tests exist yet (no EditMode/PlayMode test assemblies created). Opening the project and confirming it loads without console errors is the current bar; see `mem:suggested_commands` for the direct-Editor launch command (Hub is broken).

For any change: commit and push to origin master via the `gh auth switch --user Bots` dance in `mem:suggested_commands` -- this repo has been direct-to-master so far, no branch/PR flow adopted yet despite that being flagged as a future intention once multiplayer/scene content lands.