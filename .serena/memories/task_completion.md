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
"is this actually fun." Phase 5 (Threat AI) is built as the repo drones
(RepoDrone.cs, PlayerHealth.cs). Phase 6 (skill tree, MVP slice) is built:
Scripts/SkillTree/, PlayerSkills.cs, UI/SkillHud.cs, UI/SkillTreePanel.cs,
SkillTreeScaffolder.cs (re-run after changing node specs). Regression:
SkillTreeVerifier.Verify (no Play Mode) and MvpLoopSmokeTestRunner (seeds a
throwaway save via SaveData.PathOverride and checks skills + payout). Tests
must never write the real save: use SaveData.PathOverride. Phase 7's crew return
(BACK TO CREW ROOM on the End screen, same session) is covered by
CrewReturnSmokeTestRunner.RunSmokeTest (3 dives back to back in one session). Phase 2 sub-items 2.1/2.2 (paper layout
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
copy, opened live in their Editor GUI for manual playtesting; as of
2026-12-13 on hdrp-migration-phase1, synced with origin -- don't assume,
check `git status`). The user's clone has ONLY the `origin` remote (no
`forgejo`), so pushes from it don't update the Forgejo mirror; LFS
objects still go to Forgejo via .lfsconfig. Native Linux builds land
in its unity/HullBreach/ folder and are gitignored there. NEVER run a batchmode Editor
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

HDRP migration Phase 1 done (see docs/HDRP_ART_UPGRADE_PLAN.md): the
project now uses HDRP 17.0.4 instead of the Built-in RP (zero
dependency on Unity's online package registry -- HDRP ships bundled
as a BuiltInPackage with Editor 6000.0.85f2, so pinning
"com.unity.render-pipelines.high-definition": "17.0.4" in
Packages/manifest.json resolves locally). PlayerSettings.colorSpace
is now Linear (HDRP requires it). `Assets/Editor/HDRPSetup.cs`
(run via `-executeMethod HullBreach.Editor.HDRPSetup.Run`, idempotent,
kept as permanent tooling not a throwaway) creates/assigns the
HDRenderPipelineAsset and runs the official
`Edit/Rendering/Materials/Convert All Built-in Materials to HDRP`
upgrader via `EditorApplication.ExecuteMenuItem`.

IMPORTANT PITFALL found the hard way: that official upgrader only
scans real `.mat` files on disk (`AssetDatabase.FindAssets` with a
`glob:"**/*.mat"` filter) -- it is blind to FBX-embedded materials,
which is how 100% of the Kenney/Quaternius kit materials existed
before this. `HDRPSetup.ExtractEmbeddedFbxMaterials()` extracts every
embedded Material sub-asset under Assets/Art/ into a real `.mat` file
first (mirrors the Model Importer's own "Extract Materials" button),
THEN the upgrader runs. Also found the hard way:
`AssetDatabase.IsForeignAsset(subAsset)` is `true` for EVERY sub-asset
of an FBX (Mesh, Material, GameObject, Transform, all of them) --
"foreign" means "produced by a non-native importer" (i.e. the FBX
importer itself), not "already extracted to its own file". The
correct embedded-vs-extracted signal is `AssetDatabase.IsSubAsset`.
Don't reach for IsForeignAsset for this check again.

HDRP's public runtime API for this stuff: `HDMaterial.SetSurfaceType
(material, transparent: bool)` (namespace
UnityEngine.Rendering.HighDefinition) is the one officially exposed
setter and handles keyword/render-queue cleanup internally. There is
NO equivalent public setter for double-sided -- set `_DoubleSidedEnable`
and `_CullMode` (CullMode.Off) directly by property name; both
confirmed from HDRP/Unlit's own shipped shader source
(Runtime/Material/Unlit/Unlit.shader in the package). `.mainTexture`/
`.color` on a Material still work normally on HDRP/Lit and HDRP/Unlit
because their base-map/base-color properties carry `[MainTexture]`/
`[MainColor]` attributes.

Known loose end from the extraction step: several kit materials that
shared the same name across different source FBX files (e.g. three
different corridor pieces all embedding a material called "metal")
extracted into separate numbered duplicates ("metal.mat", "metal
1.mat", "metal 2.mat"...) instead of one shared material -- harmless
for rendering today, but worth deduplicating before Phase 3 (new art
kits) adds more material count. HDRenderPipelineGlobalSettings
(Assets/HDRPDefaultResources/HDRenderPipelineGlobalSettings.asset)
and the pipeline asset (Assets/Settings/HDRenderPipelineAsset.asset)
were both auto-created by this process -- confirmed present and
wired into ProjectSettings/GraphicsSettings.asset, no manual HDRP
Wizard run needed. Re-verified LobbySmokeTestRunner and
MvpLoopSmokeTestRunner both PASS after the full migration, 0
`error CS`.

HDRP status (all on master as of 2026-12-14): Phases 1-4 of
docs/HDRP_ART_UPGRADE_PLAN.md are merged (PRs #14, #16, #17) and the
user has checked the look in their live Editor. Phase 5 (audio) not
started; the Phase 3 "replace the low-poly kits with higher-fidelity
models" swap was never done -- geometry is still Kenney/Quaternius
with CC0 PBR textures, and props are primitives.
- Phase 2 (b38b123): DerelictAtmosphere.cs builds the whole HDRP Volume
  stack IN CODE at Awake (VisualEnvironment+GradientSky as ambient-only
  sky, Fog, Exposure, Bloom, ColorAdjustments, Vignette) -- deliberately
  no baked .asset profile, so it behaves the same in batchmode/Play/
  builds. Tune lighting there (serialized fields), not via a scene/
  asset Volume. Scaffolder lights use AddHDLight(); corridors have
  their own ceiling fixtures (BuildCorridorLighting); the scene's
  leftover Directional Light is a 0.3 lux fill.
- Phase 3 (259791d): ambientCG CC0 PBR sets packed to HDRP MaskMap,
  wired by Assets/Editor/PbrMaterialUpgrade.cs; emissive indicator
  props via MakeMaterial(emissiveIntensity). Sources in
  Assets/Art/Generated/Textures/SOURCES.md.
- Near-black fix (a7a1c0a): Exposure -> AutomaticHistogram clamped
  EV100 [0,7], ignoring darkest 40%/brightest 10%; brighter ambient
  sky. Fixed the user-reported "everything black except the door
  panel and dust motes" bug.
- Window fix (175e10a): Assets/Editor/DevMachineWindowModeFix.cs forces
  Windowed 1280x720 -- multi-monitor Hyprland fullscreen left the
  backbuffer at the wrong size, offsetting every OnGUI click. Dev-box
  workaround, revisit before a release build.
- Black/see-through fix (PR #16): MetalPlates013 capped at 0.3
  metallic via `_MetallicRemapMax` (TextureSet.MaxMetallic in
  PbrMaterialUpgrade); north/south room walls turned to face inward;
  room floors raised to y=0; room ceilings added; corridor floor
  tiles added.
- Phase 4 section look pass (PR #17): doorways (2.4m wide, 2.2m tall)
  in room walls wherever a corridor joins, collision AND visuals;
  corridors use open tube segments all the way (corridor_end.fbx is a
  closed cap -- don't reintroduce it). Each section has a SectionTheme
  in ShipLayoutScaffolder (light colour, accent strips/doorway frames,
  flicker strength, props): A amber lockers/crates, B teal pipes/floor
  vents, C blue server racks, D red hazard floor/debris, E green
  hazard border/beacons. Props stay out of the puzzle area (about
  |x|<3.5, |z|<2.5 from room centre; 4m for the extraction zone) and
  the doorway lanes. Signs moved to x=3.6 beside the doorways.

Geometry facts measured from triangle data (use these, don't re-guess):
- Quaternius ShortWall_MetalPlates_Straight: one face only, local -X;
  native 4m long (local Z) x 1m tall, pivot offset to centre (2,0.5,0).
  Platform_Metal: one face, +Y, 4x4m. Unity Quad faces -Z.
- Kenney corridor.fbx (1m cube unit, placed x3 in X/Y at y=-0.5): no
  upward floor face; inner walls at x=+/-1.2m, inner ceiling 2.2m,
  outer top 2.5m. End rims sit exactly in the room wall plane, so
  doorway panels are pulled 2cm into the room to avoid z-fighting.
- Front face of a triangle (a,b,c) is Cross(b-a, c-a). Euler(0,90,0)
  maps -X to +Z; Euler(0,-90,0) maps -X to -Z.

HDRP lighting pitfalls (all hit for real, see `mem:environment/unity_setup` for why no screenshots):
- Symptom "only emissive/unlit things visible, everything else black"
  = exposure/light-unit problem, not materials. HDRP/Unlit base color
  is NOT scaled by exposure (ShaderPassForwardUnlit uses
  DeExposureMultiplier, normally 1); only emissive is. So signage,
  particles and emissive panels stay visible while lit surfaces vanish.
- Exposure values are absolute EV100: outdoor-ish values (~9+) render
  interiors lit by a few hundred lumens essentially black. Interior
  emergency lighting sits around EV100 0-3.
- Punctual Light.intensity is stored in CANDELA internally whatever
  Light.lightUnit says (lightUnit is display only). Set lumens with
  LightUnitUtils.ConvertIntensity(light, lm, LightUnit.Lumen,
  LightUnit.Candela). HDAdditionalLightData.legacyLight is internal --
  use GetComponent<Light>() after AddHDLight().
- Built-in RenderSettings.fog/ambient* are silently ignored by HDRP;
  anything still writing them does nothing.
- Intensity-based effects (LightFlicker) must scale relative to base
  intensity: absolute offsets tuned for Built-in units (~1) are
  invisible at candela scale (~25-60).