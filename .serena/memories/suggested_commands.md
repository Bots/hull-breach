# Suggested Commands

git remote origin = https://github.com/Bots/hull-breach.git (GitHub account "Bots", capitalized login). git remote forgejo = https://git.botsone.dev/bots/hull-breach.git -- full mirror + LFS backend (origin's GitHub LFS budget was exceeded; `.lfsconfig` routes LFS blobs to forgejo while git refs/history stay on origin). Push both when pushing a commit with new/changed LFS-tracked binaries:
```
git push forgejo master   # uploads any new LFS objects there first
gh auth switch --hostname github.com --user Bots && git push origin master && gh auth switch --hostname github.com --user wilejohnpaul
```

The gh CLI's default active account on this machine is a DIFFERENT GitHub user (wilejohnpaul). gh's git credential helper follows whichever account is currently active, not the repo owner -- pushing/pulling against this repo while wilejohnpaul is active fails with a 403. Before any push/pull here: `gh auth switch --hostname github.com --user Bots`; switch back with `--user wilejohnpaul` afterward since other repos/sessions expect that as the default.

Launch this project's Unity Editor directly (Hub is broken, see `mem:environment/unity_setup`):
```
/home/bots/Unity/Hub/Editor/6000.0.85f2/Editor/Unity -projectPath /home/bots/Work/hull-breach/unity/HullBreach
```
Batchmode example (CI-style): add `-batchmode -nographics -quit -logFile -`.

Pure-logic tests (core/HullBreach.Core.Tests): dotnet-sdk and git-lfs are
BOTH installed on this machine (dotnet 10.0.113; no net8.0 runtime, so
project TargetFrameworks must match what's actually installed -- see
`mem:task_completion`). Run tests with a project/dir argument, not bare
`dotnet test` (there's no .sln in core/, so a bare `dotnet test` from
core/ fails with MSB1003):
```
cd core && dotnet test HullBreach.Core.Tests
```