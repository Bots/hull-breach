# Suggested Commands

git remote origin = https://github.com/Bots/hull-breach.git (GitHub account "Bots", capitalized login).

The gh CLI's default active account on this machine is a DIFFERENT GitHub user (wilejohnpaul). gh's git credential helper follows whichever account is currently active, not the repo owner -- pushing/pulling against this repo while wilejohnpaul is active fails with a 403. Before any push/pull here: `gh auth switch --hostname github.com --user Bots`; switch back with `--user wilejohnpaul` afterward since other repos/sessions expect that as the default.

Launch this project's Unity Editor directly (Hub is broken, see `mem:environment/unity_setup`):
```
/home/bots/Unity/Hub/Editor/6000.0.85f2/Editor/Unity -projectPath /home/bots/Work/hull-breach/unity/HullBreach
```
Batchmode example (CI-style): add `-batchmode -nographics -quit -logFile -`.

Pure-logic tests (core/HullBreach.Core.Tests) -- requires `dotnet-sdk` to
be installed (as of this writing it is NOT; only the bare `dotnet-host`/
`dotnet-runtime` packages are present, `dotnet --list-sdks` prints
nothing). Once `sudo pacman -S dotnet-sdk` has been run:
```
cd core && dotnet test
```

`git-lfs` is also NOT yet installed on this machine as of this writing
(needed before any binary Unity asset is committed -- see .gitattributes
at repo root). Check with `command -v git-lfs` before assuming it's
available; both of these need `sudo pacman -S`, which this agent cannot
run non-interactively -- hand the exact command to the user.