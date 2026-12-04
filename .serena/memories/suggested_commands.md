# Suggested Commands

git remote origin = https://github.com/Bots/hull-breach.git (GitHub account "Bots", capitalized login).

The gh CLI's default active account on this machine is a DIFFERENT GitHub user (wilejohnpaul). gh's git credential helper follows whichever account is currently active, not the repo owner — pushing/pulling against this repo while wilejohnpaul is active fails with a 403. Before any push/pull here: `gh auth switch --hostname github.com --user Bots`; switch back with `--user wilejohnpaul` afterward since other repos/sessions expect that as the default.

No build/test/lint commands exist yet — the repo is docs-only (no code). Commands will need to be added here once MVP_PLAN Phase 0 scaffolds the Unity project.