# Environment: Unity install, licensing, and Hub on this machine

**Unity Hub (the Electron GUI, `unityhub` binary from the AUR `unityhub`
package) crashes unconditionally on this machine** -- SIGSEGV in a
crashpad/Chromium code path (`elf_dynamic_array_reader.h: tag not found`),
reproducible on every invocation including `--headless install` and
`editors -i`. Root cause not identified (likely AUR package/glibc version
mismatch); not worth re-attempting a fix -- use the workarounds below
instead of re-debugging Hub itself.

**Editor install workaround:** Unity Hub's own download cache
(`~/.config/unityhub/downloads/Unity-<version>.tar.xz`) is reliable even
when Hub itself crashes afterward. Extract it directly:
```
mkdir -p ~/Unity/Hub/Editor/<version>
tar -xf ~/.config/unityhub/downloads/Unity-<version>.tar.xz -C ~/Unity/Hub/Editor/<version>
```
The resulting `Editor/Unity` binary runs standalone, batchmode and all,
with no Hub dependency at runtime.

**Licensing workaround:** manual activation (`.alf`/`.ulf` file exchange)
is NO LONGER SUPPORTED for Unity Personal (Unity deprecated it) -- don't
spend time on `-createManualActivationFile` for Personal, it's a dead
end. Instead use Unity's separate, non-Electron CLI tool (`unity`,
installed via `curl -fsSL https://public-cdn.cloud.unity3d.com/hub/prod/cli/install.sh | bash`
to `~/.local/bin/unity`, NOT the same binary as `unityhub`):
```
unity auth login            # prints a browser OAuth URL, ~5min window, no password typed anywhere
unity license activate --personal --accept-eula
unity license status        # verify
```
Once activated this way, the regular Editor binary (any version already
extracted per above) picks up the license automatically via the shared
Unity Licensing Client daemon -- no per-editor re-activation needed.

**Project creation:** `Unity -batchmode -nographics -quit -createProject <path>`
works via the direct Editor binary once licensed. Without a valid
license it silently produces a BROKEN half-project (ProjectVersion.txt
says "UnknownUnityVersion", Packages/manifest.json is missing) with exit
code 0 and no error -- always verify ProjectVersion.txt and
Packages/manifest.json after creation rather than trusting the exit code.

**Photon Fusion/Voice SDK import:** see the `unity-game-development`
Hermes skill (`references/photon-fusion-voice-setup.md`) for the full
recipe -- Mono.Cecil/UPM dependency chain, com.unity.ugui requirement
for Voice's demo scripts, the two-pass compile workaround after
`-importPackage`, and the shared PhotonAppSettings.asset schema. This
project's Fusion/Voice App IDs are recorded in docs/PHOTON_SETUP.md.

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