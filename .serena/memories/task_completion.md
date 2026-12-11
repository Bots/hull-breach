# Task Completion

core/HullBreach.Core(.Tests): `cd core && dotnet test HullBreach.Core.Tests` must pass before considering any ClarityCalculator/puzzle-logic change done. dotnet-sdk IS installed (dotnet --list-sdks -> 10.0.113). 24/24 tests passing as of last run.

unity/HullBreach: automated test harnesses in Assets/Editor/ --
SmokeTestRunner.cs (Phase 0.7 connectivity), LobbySmokeTestRunner.cs
(Phase 1.5 create/join by code), DiveSmokeTestRunner.cs (Phase 1.6
ready->dive->scene-transition->spawn chain), BootstrapSmokeTestRunner.cs
(Bootstrap->Lobby scene chain), MvpLoopSmokeTestRunner.cs (the real
end-to-end check: lobby -> dive -> airlock -> all 3 Phase 4 puzzles
solved in sequence through their real RPC paths -> extraction, ~5-6s).
All PASS as of the latest run (re-verified together after every change
in a batch, no regression). For ANY future networking/gameplay change,
extend one of these or add a new one -- don't just eyeball Play Mode.
See the unity-game-development skill for pitfalls that WILL bite
silently: allowUnsafeCode/domain-reload SIGSEGV, EditorSceneManager.OpenScene
fake-nulling asset refs, Spawn vs SpawnAsync, multi-peer
SceneManager.GetActiveScene unreliability, and a cross-scene-transition
fake-null breaking an early-return guard in a poll loop (check
completion BEFORE any code path that could re-trigger a lookup for
something a scene transition just removed). Baseline bar for any
script change regardless: `-batchmode -nographics -quit` with
`grep -c "error CS"` == 0 (compile-only); for actually RUNNING a
Play-Mode smoke test via `-executeMethod`, do NOT also pass `-quit` --
`-quit` exits the batch process before the test's async
EditorApplication.update loop ever finishes, producing a false
"exit 0, no PASS/FAIL logged" result. Let the test's own
EditorApplication.Exit() inside its Finish() method be what terminates
the process. See mem:suggested_commands for the direct Editor launch
command (Hub is broken for batchmode).

Phase 4 (puzzle rooms) is now fully done: all 3 types (Conflux Vents,
Cipher Lock, Dead Man's Switch) exist as Unity NetworkBehaviour
wrappers in Assets/Scripts/Gameplay/ and are wired into
ShipLayoutScaffolder's 5-section layout (A spawn -> B Conflux Vents ->
C Cipher Lock -> D Dead Man's Switch -> E Extraction), each gating the
airlock into the next section. core/HullBreach.Core.Tests has
separately-tested pure logic for Cipher Lock and Dead Man's Switch
(CipherLockLogic/DeadMansSwitchLogic), but the Unity puzzles do NOT
call into that core library -- they reimplement the same rules
directly as NetworkBehaviours with Networked state, matching
ConfluxVentsPuzzle's established pattern (the core library and the
Unity wrapper have diverged in practice; don't assume one calls the
other). Phase 4.6's human/friend-group playtest checkpoint is still
open -- MvpLoopSmokeTestRunner proves completable/failable/wired, not
"is this actually fun." Phase 5 (Threat AI) and Phase 6 (skill tree)
have not been started -- no ThreatAI.cs, PlayerHealth.cs, SkillNode.so,
or SkillTreeUI.cs exist yet. Phase 2 sub-items 2.1/2.2 (paper layout
design, real ProBuilder greybox) are still explicitly left to the
user, same division of labor as before.

Phase 8.3 (audio) and part of 8.4 (art) are now done: see
Assets/Audio/ (CC0 Kenney SFX, LICENSE files included) wired into
Airlock/puzzle/interactable scripts, and section rooms have real
Quaternius wall/floor geometry (12x12, 4m grid) over the original
primitive colliders. Door-open/close and puzzle-solve/fail SFX are
wired through each NetworkBehaviour's Render() (diffing Networked
state), not OnSolve/OnFail/RPC_* directly -- those run authority-only,
so audio triggered there would only play for the state-authority peer.
KNOWN GAP: AlarmSfxListener still subscribes directly to AlarmBus,
which IS raised from OnFail() (authority-only) -- so the alarm stinger
today only plays for the state-authority peer, unlike the solve/fail
cues. KNOWN UNVERIFIED: wall panel visual facing (which side is the
textured face) -- see `mem:environment/unity_setup` for why a
screenshot-based check wasn't possible here and needs the user's live
Editor GUI clone instead.

IMPORTANT: there are TWO clones of this repo on disk --
/home/bots/Work/hull-breach (where all dev/testing happens, dual-
remote-synced) and /home/bots/hull-breach (the user's separate working
copy, opened live in their Editor GUI for manual playtesting, last
observed on master a few commits behind). NEVER run a batchmode Editor
process against a path while a live GUI Editor is open on that SAME
path -- two Unity processes writing the same Library/ cache
concurrently corrupts it. Check `pgrep -af -i unity` first. The user's
clone needs its own `git pull` to pick up new commits; it won't happen
automatically.

Branch/PR flow IS adopted (as of PR #1, continued through #6):
create a feature branch off master, push to both remotes, open a PR
via gh (account Bots, see mem:suggested_commands), and merge it once
the regression suite is green -- do not push feature work straight to
master. .serena/memories/ edits count as code changes under this same
PR flow: commit them on their own branch immediately, don't leave them
uncommitted while doing anything else that might checkout/reset over
them (see the serena-project-memories skill's pitfalls section).

Fixed (PR #13): user-reported "I can't create a room" in the native
build. A prior session had already left uncommitted diagnostic
logging in `LobbyDebugUI` (`Update()` polling `Application.isFocused`,
plus per-mouse-event `Debug.Log` in `OnGUI`) and a throwaway
`Assets/Editor/DiagnosticBuilder.cs` (headless `BuildPlayer` to
`/home/bots/hull-breach/.../hullbreach.x86_64`) used to capture real
click coordinates from a native build, logged to
`~/.config/unity3d/DefaultCompany/HullBreach/Player.log`. That log
showed clicks landing at y~390-394 inside a `GUILayout.BeginArea`
box that was a fixed `Rect(20, 20, 360, 400)` regardless of state,
even though the pre-join content only occupies ~170px -- a large
dead click zone below "Create Room"/"Join Room" that looked
clickable but wasn't. Fix: size the box to the actual state's content
(170px pre-join, 300px in-room). Diagnostic logging and
`DiagnosticBuilder.cs` were removed once root-caused; don't recreate
them unless a similar native-build-only input bug needs the same
technique again. Re-verified LobbySmokeTestRunner and
MvpLoopSmokeTestRunner both PASS after the cleanup, 0 `error CS`.