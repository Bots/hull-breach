# Tech Stack

Unity 6000.0.85f2 + C#. Real project exists at unity/HullBreach/.
Render pipeline: HDRP 17.0.4 (Linear color space, Vulkan-only on Linux --
HDRP rejects OpenGLCore) on branch hdrp-migration-phase1 / PR #14;
master is still Built-in RP until that merges.
Networking (Photon Fusion2 + Voice2) IS imported and wired: App IDs in
docs/PHOTON_SETUP.md, NetworkProjectConfig.fusion has PeerMode: 1
(Multiple) for local multi-peer Play Mode testing, allowUnsafeCode: 1
is deliberately set (Fusion's weaver needs it -- see
`mem:environment/unity_setup` for the SIGSEGV this prevents).

Separately, core/HullBreach.Core and core/HullBreach.Core.Tests are a
standalone netstandard2.1 class library + xunit test project holding
pure (UnityEngine-free) logic -- ClarityCalculator and Phase 4 puzzle
logic (ConfluxVentsLogic, CipherLockLogic, DeadMansSwitchLogic,
AlarmBus, 24/24 tests passing). This was written as "design here
first, verify with dotnet test, then port into Unity" but in practice
the Unity MonoBehaviour/NetworkBehaviour puzzle wrappers
(ConfluxVentsPuzzle.cs, CipherLockPuzzle.cs, DeadMansSwitchPuzzle.cs)
reimplement the same rules directly rather than calling into this
library -- the split exists and both halves are real/tested, but they
are NOT wired to each other. See `mem:environment/unity_setup` for why
this split exists and for licensing/Hub quirks on this machine, and
`mem:task_completion` for current Phase-by-phase status.