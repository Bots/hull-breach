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

**Screenshots DO work in batchmode if you drop `-nographics`** (found
2026-12-15). With `-nographics`, `Camera.Render()` to a RenderTexture
segfaults (that part is still true). Without it, Unity creates a real
Vulkan device on the RTX 3070 and HDRP renders normally:

    Unity -batchmode -projectPath . -executeMethod HullBreach.Editor.ScreenshotCapture.CaptureAll -logFile L

writes PNGs of fixed viewpoints to `unity/HullBreach/Screenshots/`
(gitignored); `HB_SHOT=<substring>` limits it to matching views. It
applies DerelictAtmosphere's volume and places the network-spawned doors
and puzzle rooms, so shots match what players see. The Editor must be
closed (lock file) as with every batchmode run.
## Serena's C# server needs generated project files
Serena uses Roslyn (csharp in .serena/project.yml), which reads the .slnx/.csproj files Unity generates. Those are gitignored and only exist after a sync. If symbol lookups miss Unity types or new files, regenerate them with the editor closed:
`Unity -batchmode -quit -projectPath unity/HullBreach -executeMethod HullBreach.Editor.SolutionSync.Run`
(or Tools > Hull Breach > Write Solution Files in the editor). It needs com.unity.ide.visualstudio in Packages/manifest.json.
