# Hull Breach — MVP Plan

**Goal:** prove the core hook — solving raid-style puzzles with friends over a
comms channel that degrades with distance/interference — is actually fun
before investing in content, art, or procedural generation.

**Scope:** 1 hand-built derelict layout, 3 puzzle room types, 1 threat, the
comms-distortion system, and a minimal skill tree (Signal + Scan branches
only). No procedural generation, no roster/permadeath, no real art pass.

**Assumed team:** 1-3 people, part-time, with a recurring friend group
available for playtests. Time estimates below are rough and meant for
re-scoping, not a promise.

**Tech:** Unity 2022 LTS, C#, Photon Fusion 2 (networking) + Photon Voice 2
(proximity voice — required for the comms mechanic), TextMeshPro, Input
System package, ProBuilder for greybox levels.

**Definition of done:** see Phase 9 checklist at the bottom. If that
checklist isn't true, it isn't MVP-complete, regardless of how much other
work has happened.

---

## Phase 0 — Project setup

0.1. Create Unity 2022 LTS project at repo root (`/Assets`, `/Packages`,
     `/ProjectSettings`). Commit `ProjectSettings/` and `Packages/`, not
     `Library/` or `Temp/`.
0.2. Add `.gitignore` for Unity (Library/, Temp/, Obj/, Build/, Logs/,
     UserSettings/, *.csproj, *.sln) and enable Git LFS for `*.png *.psd
     *.fbx *.wav *.mp3 *.ogg *.anim *.unity` (binary/large assets).
0.3. Create folder structure:
     `Assets/Scripts/{Networking,Player,Puzzles,Comms,AI,SkillTree,UI,Dive}`,
     `Assets/Scenes`, `Assets/Prefabs`, `Assets/ScriptableObjects`,
     `Assets/Audio`, `Assets/Art`.
0.4. Install packages via Package Manager: Photon Fusion 2, Photon Voice 2,
     Input System, TextMeshPro, ProBuilder.
0.5. Register a Photon app ID (Fusion + Voice), store it in a
     non-committed `Assets/Resources/PhotonAppSettings` local override or
     an env-based config — **do not commit the app secret to a public
     repo**.
0.6. Create 4 scenes: `Bootstrap`, `MainMenu`, `Lobby`, `Dive`.
0.7. Smoke test: two local Photon clients (two builds, or editor +
     build) connect to the same room and see each other's capsule move.
     **Checkpoint:** this must work before anything else is built on top
     of it.

## Phase 1 — Core player & movement

1.1. `PlayerController.cs` (networked): first-person move/look,
     walk/sprint/crouch, jump optional (likely cut — ship corridors don't
     need it, keep scope tight).
1.2. `PlayerNetworkSpawner.cs`: spawns the networked player prefab with
     Fusion input authority assigned correctly per client.
1.3. `IInteractable.cs` interface + `PlayerInteractor.cs` (raycast from
     camera, "E to interact" prompt via UI).
1.4. `Inventory.cs`: 4 fixed slots, pick up / drop / use. Only item needed
     for MVP: the relay beacon (Phase 3).
1.5. `LobbyManager.cs`: create/join Photon room by code, ready-up toggle,
     host starts the dive when all ready.
1.6. **Checkpoint:** 2-4 players join a lobby, load into a flat test room,
     walk around, and interact with a test button prop. No crashes over a
     10-minute session.

## Phase 2 — Ship layout (hand-built, single layout)

2.1. Design one layout on paper first: 3 sections (A/B/C), 2 airlocks
     (A-B, B-C), each section holds exactly one puzzle room from Phase 4,
     plus connecting corridors and 1-2 loot alcoves.
2.2. Greybox the layout in Unity with ProBuilder — primitives only, no
     final art.
2.3. `Airlock.cs`: networked door state (Locked/Unlocked), exposes an
     `Unlock()` call that puzzle/switch logic can trigger later. For now,
     wire it to a plain button so Phase 2 is testable standalone.
2.4. `CommsZone.cs` trigger volumes tagging which section (A/B/C) a player
     occupies — this is the input Phase 3 needs per-player.
2.5. **Checkpoint:** all 4 players can walk the full A→B→C layout
     end-to-end with placeholder instant-open doors.

## Phase 3 — Comms degradation (build this early; everything else depends on it)

This is the riskiest and most important system. Validate it in isolation
before building puzzles on top of it.

3.1. Design the clarity formula on paper:
     - `distance <= R1` → clarity = 1.0 (clear)
     - `R1 < distance <= R2` → clarity scales linearly 1.0 → 0.0
     - `distance > R2` → clarity = 0.0 (silent)
     - each active `InterferenceZone` the LISTENER stands in subtracts a
       flat penalty (e.g. -0.3) from clarity, independent of distance.
3.2. `ClarityCalculator.cs`: pure function `float GetClarity(speakerPos,
     listenerPos, listenerActiveZones)` — unit-testable in isolation
     (Unity Test Runner, EditMode test) since it has no engine
     dependencies beyond Vector3 math.
3.3. `VoiceDistortionFilter.cs`: drives an `AudioMixerSnapshot` blend (or
     a custom `AudioEffectFilter` doing bitcrush/noise injection) from a
     per-speaker `ClarityScore`, applied per-listener via Photon Voice's
     per-remote-speaker audio source.
3.4. Wire Photon Voice 2 remote speakers through `ClarityCalculator` →
     `VoiceDistortionFilter` every frame (or on a cheap interval, not
     necessarily per-frame, for perf).
3.5. `InterferenceZone.cs` trigger volume component; place 2 instances in
     the Phase-2 layout (e.g. near the reactor room).
3.6. `RelayBeacon.cs`: inventory item, on use spawns a placed object that
     acts as a temporary `ClarityOverrideZone` (forces clarity back toward
     1.0 within its radius) for a limited duration or until picked back
     up.
3.7. **Checkpoint — the most important one in the whole plan:** with 2
     players, confirm clarity audibly and correctly degrades as they walk
     apart, interference zones make it worse even at close range, and a
     dropped relay beacon measurably restores clarity. Get this checked
     by people outside the dev team before moving on — if it isn't fun or
     legible, fix it here, not after puzzles are built on top of it.

## Phase 4 — Puzzle rooms

4.1. Generic framework: `IPuzzleRoom.cs` (`OnEnter`, `OnAttempt`,
     `OnSolve`, `OnFail`), a networked `PuzzleState` enum synced via
     Fusion, and a shared `AlarmBus.cs` event (`RaiseAlert(float amount)`)
     that Phase 5's AI subscribes to.
4.2. **Conflux Vents** (`ConfluxVentsPuzzle.cs`):
     - `ConsoleDisplay.cs`: shows a sequence of N symbols (ScriptableObject
       `SymbolSet`), visible only to whoever stands at the console.
     - 3 `VentLever.cs` objects in the adjoining section; must be pulled
       in the displayed order within a time window (e.g. 45s).
     - Fail: `AlarmBus.RaiseAlert()` + minor player damage tick.
4.3. **Cipher Lock** (`CipherLockPuzzle.cs`):
     - `GlyphSet.so` ScriptableObject: 8 unique glyph sprites.
     - `BulkheadDisplay.cs` shows a randomized subset/order in one
       section; `KeypadUI.cs` (simple on-screen grid) in the other section
       must be set to match.
     - Fail: lockout timer + `AlarmBus.RaiseAlert()`.
4.4. **Dead Man's Switch** (`DeadMansSwitchPuzzle.cs`):
     - 2-4 `PressurePlate.cs` objects spread across 1-2 sections, each
       needs continuous player presence.
     - `MasterTimer.cs` visible to one player who must call the release
       moment.
     - server-authoritative tick comparison: all plates must report
       "released" within a tight window (e.g. 0.5s, measured via Fusion's
       network tick, not client time) or it fails.
     - Fail: `AlarmBus.RaiseAlert()` + hull damage.
4.5. Place one puzzle type per section from the Phase 2 layout. DONE as
     of the "phase4-remaining-puzzles" branch: ShipLayoutScaffolder now
     builds 5 sections (A spawn, B Conflux Vents, C Cipher Lock, D Dead
     Man's Switch, E Extraction), each puzzle gating the airlock into
     the next section, and MvpLoopSmokeTestRunner solves all 3 in
     sequence end to end (automated PASS, not yet a human playtest).
4.6. **Checkpoint:** a 2-3 person test group completes all 3 puzzles using
     only in-game voice (not Discord) with comms degradation live between
     the relevant stations. This is the first checkpoint that actually
     tests the full pitch together. STILL OPEN -- the automated smoke
     test above proves the puzzles are completable/failable and wired
     into progression, but a human/friend-group pass hasn't happened.

## Phase 5 — Threat AI (1 enemy type)

**Status:** built as the Botsone repo drone (`Scripts/AI/RepoDrone.cs`).
Two changes from the plan below: it paths on a hand-placed waypoint graph
(`ThreatNav.cs`) instead of a baked NavMesh, since each Fusion runner has
its own physics scene, and a downed player can be revived by a crewmate
(hold E for 3s) instead of being out for the dive. The 5.5 checkpoint
still needs a human playtest.

5.1. `ThreatAI.cs` state machine: Idle/Patrol → Investigate (on alert) →
     Chase → Attack → Search → Return to Patrol.
5.2. NavMesh-baked patrol route through the Phase-2 layout.
5.3. Subscribe to `AlarmBus`; alert level above a threshold triggers
     Investigate at the alarm's source position. Also react to loud
     player actions (sprinting near it, voice volume above a threshold).
5.4. `PlayerHealth.cs`: hit → Downed state. MVP has no revive — a downed
     player is out for the rest of the dive (simplifies scope; revive
     charges come later via the skill tree in 1.0).
5.5. **Checkpoint:** failing a puzzle visibly/audibly draws the threat
     toward the alarm's section within ~10 seconds, and its pathing reads
     as intentional, not random.

## Phase 6 — Skill tree (minimum slice: Signal + Scan only)

6.1. `SkillNode.so` ScriptableObject: id, branch enum, salvage cost,
     effect type enum, prerequisite node references.
6.2. `SaveData.cs` + simple JSON file persistence: unlocked node ids +
     salvage currency total. No per-character roster yet — MVP uses one
     shared crew currency pool.
6.3. `SkillTreeUI.cs`: node grid screen, shows locked/unlocked/affordable
     states, spend-currency-to-unlock button.
6.4. Signal nodes (4-5): clarity range +X%, interference penalty -X%,
     one free "ghost call" (a guaranteed-clear one-shot callout even at
     zero clarity, consumed on use), one extra relay beacon carry slot.
     Wire directly into `ClarityCalculator` as multipliers/flags read from
     `SaveData`.
6.5. Scan nodes (3-5): auto-reveal one symbol/step of a puzzle sequence
     without needing to see the console, briefly ping the threat's
     position on a short cooldown, see through one wall layer for 3s.
     Wire into the Phase 4 puzzle scripts and Phase 5 AI as optional
     reveal calls gated by `SaveData` flags.
6.6. Award salvage currency on successful extraction (Phase 7), scaled by
     puzzles solved.
6.7. **Checkpoint:** unlocking a Signal node produces a measurable,
     repeatable change in the Phase 3 checkpoint test (e.g. clarity now
     holds past the old R1 boundary).

     **Status:** built (MVP slice). `Scripts/SkillTree/` (SkillNode,
     SkillTreeCatalog, SaveData, SkillUnlocks/SkillEffects/SalvageAward),
     `Scripts/Player/PlayerSkills.cs` (G/F/X keys), `Scripts/UI/SkillHud.cs`
     (ability strip, Pattern Read, scan brackets, inside the HUD) and
     `Scripts/UI/SkillTreePanel.cs` (SKILL TREE on the main menu and in the
     crew room). Node assets are generated by `Editor/SkillTreeScaffolder.cs`
     into `Resources/SkillTree/`. 7 nodes: Boosted Carrier, Shielded Headset,
     Ghost Call, Beacon Rack (Signal); Pattern Read, Threat Ping, Wall Sight
     (Scan). Threat Ping and Wall Sight mark the repo drones. Deviations: Wall
     Sight draws scanner brackets round the crew and the drones instead of
     rendering geometry through walls; the save is per machine, and every
     player on a dive gets the same payout so friend groups stay in step. A
     clean dive pays 160; tier 1 nodes cost 100, tier 2 cost 150.
     `Editor/SkillTreeVerifier.cs` covers 6.7 (9m clarity 0.917 -> 1.0 with
     Boosted Carrier) and the save/unlock rules; `MvpLoopSmokeTestRunner`
     also checks skills in a live dive and the payout on extraction. The end
     screen shows what the dive paid (7.4).

## Phase 7 — Dive loop & extraction

7.1. `DiveStateMachine.cs`, replicated: Lobby → Boarding → MidDive →
     Extraction → Debrief.
7.2. Extraction trigger: shuttle bay door requires all living players
     present in its radius AND a short final sync check (reuse the Dead
     Man's Switch logic as the "unseal" gate — cheap to reuse, don't build
     a new system here).
7.3. Escalating-risk "push deeper" choice: MVP can stub this as a single
     optional 4th section with slightly better loot, chosen via a vote UI
     before extraction locks in.
7.4. `DebriefUI.cs`: shows salvage earned this dive, returns to
     lobby/skill-tree screen.
7.5. **Checkpoint:** a full dive (lobby → board → solve 3 puzzles →
     extract → debrief → spend salvage) is completable start to finish,
     in one sitting, by a 2-4 person friend group, without a crash.

     **Status:** the loop closes. No separate DiveStateMachine yet: the
     lobby, the dive scene and the End screen carry the states between them.
     Extraction (7.2) needs every LIVING player on the pad, so someone who's
     down doesn't block it; they get pulled in on the tether and the End
     screen says so. The End screen (7.4) shows the payout ledger, and the
     host gets BACK TO CREW ROOM, which reloads the Lobby for the whole crew
     in the same Fusion session: same crew code, nobody ready, everyone can
     spend salvage in SKILL TREE and dive again. Each peer tidies what it
     owns on the way out (`PlayerNetworkSpawner.LeaveDive`), the drone and
     pickup spawners reset, and the LobbyManager is spawned
     DontDestroyOnLoad so the room survives the dive. 7.3 (push deeper) is
     not built. `Editor/CrewReturnSmokeTestRunner.cs` runs 3 dives back to
     back in one session and checks each one pays, returns to a clean room
     and spawns fresh drones and pickups; MenuShots checks the return with
     two real processes (`49_back_in_room`, `j3_back_in_room`).

## Phase 8 — Minimum UX/polish

8.1. HUD: health, inventory slots, interact prompt, and a self-clarity
     indicator (shows your own outgoing transmit clarity, not just what
     you hear — players need to know when THEY are the one who's unclear).
8.2. Settings menu: microphone device select, voice volume slider,
     rebindable keys (Input System makes this close to free).
8.3. Audio pass with sourced SFX (Freesound.org CC0/CC-BY, Kenney.nl):
     footsteps, door open/close, ambient hum, alarm stinger.
8.4. Cheap art pass: apply a single affordable low-poly asset pack
     (Synty-style) over the greybox layout — enough to not read as pure
     grey for playtest legibility, not a final art pass.

## Phase 9 — MVP definition of done

Do not call this "MVP complete" until every box below is checked, ideally
by people outside the core dev team:

- [ ] 2-4 players complete a full dive end-to-end over the real internet
      (not LAN-only — Photon's relay should make this automatic, confirm
      it).
- [ ] Comms degradation is audible and *actually affects how puzzles get
      solved*, confirmed across at least 3 separate friend-group
      playtests.
- [ ] All 3 puzzle types are both completable and failable, with correct,
      distinct fail consequences.
- [ ] The threat responds to alarms/noise and can cause a dive-ending
      player down.
- [ ] Skill tree unlocks persist between dives and visibly change
      gameplay (not just a number going up).
- [ ] Five consecutive full dives in one playtest session, zero crashes.
- [ ] Post-session survey question "would you play this again with
      friends" scores positively from at least 3 of 4 testers.

## Phase 10 — Distribution for playtesting

10.1. Build target: itch.io private/unlisted page is simplest for a
      friend group (no Steam App ID overhead needed yet).
10.2. Confirm Photon's cloud relay handles NAT traversal so testers don't
      need to port-forward — call this out explicitly in the instructions
      you send friends, it's the #1 thing that kills a playtest session
      otherwise.
10.3. Keep a shared feedback doc/form per playtest session; feed notes
      directly into the 1.0 backlog (`docs/ROADMAP.md`).

---

### Rough sequencing note

Phases 0-2 and Phase 3 are foundational and mostly sequential. Phases 4-6
can be parallelized across contributors once Phase 3 is validated (one
person on puzzles, one on AI, one on skill tree) since they mostly plug
into the same `AlarmBus`/`SaveData`/`ClarityCalculator` seams rather than
depending on each other directly. Phase 7 needs Phases 4-6 substantially
done. Phases 8-10 are a short tail at the end.
