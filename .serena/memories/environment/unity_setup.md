# Environment: Unity install, licensing, and Hub on this machine

**Unity Hub (the Electron GUI, `unityhub` binary from the AUR `unityhub`
package) crashes unconditionally on this machine** -- SIGSEGV in a
crashpad/Chromium code path (`elf_dynamic_array_reader.h: tag not found`),
reproducible on every invocation including `--headless install` and
`editors -i`. Root cause not identified (likely AUR package/glibc version
mismatch); not worth re-attempting a fix -- use the workarounds below
instead of re-debugging Hub itself.

See the `unity-game-development` Hermes skill for the full, reusable
version of every lesson below (install/licensing workaround, project
creation verification, Photon Fusion/Voice SDK import recipe, git
hygiene for nested Unity projects, Git LFS for SDK binaries, and the
FusionBootstrap multi-peer Play Mode SIGSEGV fix) -- this memory only
keeps the project-specific pointers/values.

**Editor binary for this project:**
`/home/bots/Unity/Hub/Editor/6000.0.85f2/Editor/Unity` -- extracted
directly from Hub's download cache, licensed via `unity license
activate --personal --accept-eula` (the CLI tool at `~/.local/bin/unity`,
not `unityhub`).

**Photon Fusion/Voice:** both imported and wired; App IDs recorded in
docs/PHOTON_SETUP.md. `NetworkProjectConfig.fusion` has `PeerMode: 1`
(Multiple) so local multi-peer Play Mode testing works in one process.
`ProjectSettings/ProjectSettings.asset` has `allowUnsafeCode: 1` set
deliberately -- do not revert this, Fusion's weaver needs it and
leaving it at 0 causes a mid-session SIGSEGV the first time Play Mode
starts with >1 NetworkRunner live (see the skill for why).

**GitHub LFS budget exceeded on the Bots account:** fixed by routing
this repo's LFS blobs through self-hosted Forgejo instead
(`.lfsconfig` -> `https://git.botsone.dev/bots/hull-breach.git/info/lfs`,
a full mirror of this repo also lives there as `forgejo` remote) while
git history/refs stay on GitHub via `origin`. See the
`github-repo-management` skill's "Git LFS storage/bandwidth budget"
section for the exact verified recipe if this needs to be redone for
another repo.

See `mem:suggested_commands` for the exact launch command for this
project's Editor instance.

**Camera.Render() to a RenderTexture segfaults unconditionally under
`-batchmode -nographics` on this machine** -- tried with and without
`-force-vulkan`, and with all scene lights' shadows disabled
(`QualitySettings.shadows = ShadowQuality.Disable` plus per-light
`shadows = LightShadows.None`); every variant crashed (SIGSEGV) at a
different point in the render pipeline (shadow map job, then shader
compiler launch). No Xvfb installed either. Conclusion: there is no
way to get an actual rendered screenshot out of this machine's Unity
in headless batchmode -- don't re-attempt this blind, it's a confirmed
dead end, not a config that needs tuning. For verifying 3D art
placement/orientation that can't be reasoned about from transform math
alone, either ask the user to look in their live Editor GUI clone, or
rely on `GetComponentInChildren<MeshFilter>().sharedMesh.bounds` /
temporarily-instantiated `Renderer.bounds` (works fine in batchmode,
no render needed) to get real asset dimensions and derive placement
math from measured numbers instead of guessing -- this at least
produces position/scale that's provably correct even when facing/
orientation still needs a human's eyes.