# Hull Breach — HDRP / realistic art upgrade plan

Decided 2026-12-11: full-game visual upgrade, migrate Built-in RP ->
HDRP (highest fidelity, accepted higher migration risk), source
higher-fidelity free/CC0 sci-fi kits to replace the current low-poly
Kenney/Quaternius placeholder art. This supersedes ROADMAP.md
Milestone C's deferred "commit to a cohesive custom look" decision --
made now, mid-MVP, deliberately (not drifted into by default, per
that doc's own stated risk).

## Hard constraint, stated up front

This machine's headless Unity batchmode **cannot render or take
screenshots** -- `Camera.Render()` to a `RenderTexture` segfaults
unconditionally (confirmed dead end, see
`mem:environment/unity_setup` / wiki `unity-headless-rendering`).
Every phase below that touches lighting/materials/shaders can only be
verified for *compile correctness* and *absence of script/console
errors* by the agent. Whether it actually looks good is **only**
checkable by the user's live Editor GUI clone (`/home/bots/hull-breach`).
Each phase ends with an explicit checkpoint: don't start the next
phase until the current one has been eyeballed.

## Phase 1 -- HDRP migration baseline (this session)

- Add `com.unity.render-pipelines.high-definition` 17.0.4 to
  `Packages/manifest.json` (bundled with the installed Editor
  6000.0.85f2 as a built-in package -- no network registry fetch,
  exact version match guaranteed).
- Switch `PlayerSettings.colorSpace` to Linear (HDRP requires it; the
  project was on Gamma).
- Create an `HDRenderPipelineAsset`, assign as
  `GraphicsSettings.defaultRenderPipeline`.
- Run HDRP's own official batch material upgrader
  (`Edit/Rendering/Materials/Convert All Built-in Materials to HDRP`,
  invoked via `EditorApplication.ExecuteMenuItem` in a one-off
  `-executeMethod` script) -- converts every Standard-shader material
  project-wide (covers the Kenney/Quaternius FBX-embedded materials)
  to `HDRP/Lit`.
- Port the one custom Built-in-RP shader
  (`UnlitTransparentDoubleSided.shader`, used only for generated
  warning-sign decals in `ShipLayoutScaffolder.BuildSignage`) to
  HDRP's stock `HDRP/Unlit` shader (confirmed exact property names
  from the shipped shader source: `_SurfaceType`, `_DoubleSidedEnable`,
  `_CullMode`; `material.mainTexture`/`material.color` still work via
  each shader's `[MainTexture]`/`[MainColor]` tags). Also fixes
  `ShipLayoutScaffolder.MakeMaterial`'s shader fallback chain, which
  already anticipated a pipeline change (tried
  `"Universal Render Pipeline/Lit"` first) but never accounted for
  HDRP -- add `"HDRP/Lit"` as the first choice.
- Verify: `-batchmode -nographics -quit`, 0 `error CS`, no new
  Console errors/exceptions in the log. Re-run LobbySmokeTestRunner +
  MvpLoopSmokeTestRunner (gameplay/networking logic shouldn't care
  about render pipeline, but prove it).
- **Checkpoint**: user opens their live Editor clone, confirms nothing
  is rendering magenta/broken, lighting isn't pitch black or blown
  out. Do not start Phase 2 before this.

## Phase 2 -- lighting + post-processing pass

- Replace the Built-in RP default lighting setup with an HDRP Volume
  stack: exposure, tonemapping, bloom, ambient occlusion, and
  (ray-traced or screen-space, pick based on what the live GUI clone's
  GPU/platform actually supports once checked) reflections/GI.
- Re-bake or re-tune light probes/reflection probes for the new
  pipeline's lighting model.
- **Checkpoint**: visual review in the live Editor before any new art
  assets go in -- lighting quality matters more than asset fidelity
  for the "realistic futuristic" look, cheaper to get right first.

## Phase 3 -- source higher-fidelity CC0/free sci-fi kits

- Replace Kenney Space Kit / Quaternius Modular Sci-Fi (both
  deliberately low-poly/stylized) with higher-fidelity free or CC0
  alternatives for walls/floors/props across all 5 ship sections.
  Candidates to evaluate (not yet vetted for license/poly-count/PBR
  texture quality): itch.io/Sketchfab CC0 sci-fi corridor packs,
  Quixel/Unity Asset Store free sci-fi packs with proper PBR texture
  sets (normal/roughness/metallic, not just base color like the
  current kits).
- Keep the same import convention as the current kits (credit/LICENSE
  files alongside, documented grid cell size like
  `QuaterniusGridCell`) so `ShipLayoutScaffolder` only needs new
  FBX/texture path constants, not a structural rewrite.
- **Checkpoint**: live-Editor review per section before wiring all 5.

## Phase 4 -- per-section integration + polish

**Done 2026-12-14 (PRs #16, #17):** doorways, per-section themes and
props, and the wall facing fix. The new-kit wiring below never happened
because Phase 3's model swap was skipped (textures only).

- Wire the new kit into `ShipLayoutScaffolder` section-by-section,
  re-verify `ClarityCalculator`/puzzle room visuals aren't obscured by
  denser/higher-fidelity geometry.
- Revisit the known-unverified wall panel facing issue now that art is
  being touched anyway.

## Phase 5 -- audio re-pass (stretch, only if time allows)

- Current Kenney CC0 SFX may read as a style mismatch against
  higher-fidelity visuals; re-evaluate once Phase 3/4 are visually
  confirmed, not before (don't tune audio against placeholder visuals).

---

Each phase is its own PR against master, same branch/PR convention as
the rest of this project (push both remotes, `gh` account `Bots`,
merge once the regression suite -- LobbySmokeTestRunner,
MvpLoopSmokeTestRunner -- is green). The regression suite proves
"still functions," never "looks right" -- that half of verification
is the user's live Editor, every phase.
