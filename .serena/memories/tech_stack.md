# Tech Stack

Unity 6000.0.85f2 + C#. Real project exists at unity/HullBreach/ (created
2026-12, see git log). Networking (Photon Fusion2 + Voice2) NOT yet
wired into the project -- planned per docs/MVP_PLAN.md but no Photon App
IDs configured as of this writing. Check unity/HullBreach/Packages/manifest.json
before assuming Photon packages are installed.

Separately, core/HullBreach.Core and core/HullBreach.Core.Tests are a
standalone netstandard2.1 class library + xunit test project holding
pure (UnityEngine-free) logic -- ClarityCalculator and the Phase 4 puzzle
logic (ConfluxVentsLogic, CipherLockLogic, DeadMansSwitchLogic, AlarmBus).
This is deliberate: logic is written and designed here first, verified
with `dotnet test`, and only ported into Unity MonoBehaviour wrappers
once proven. See `mem:environment/unity_setup` for why this split exists
and for licensing/Hub quirks on this machine.