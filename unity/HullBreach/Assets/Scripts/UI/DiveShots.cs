using System;
using System.Linq;
using System.Collections;
using System.IO;
using HullBreach.AI;
using HullBreach.Player;
using UnityEngine;

namespace HullBreach.UI
{
    /// <summary>
    /// Dev tool, continues MenuShots when the player is also launched with -hbdiveshot: once in the
    /// ship it drives the local player by script (switch items, aim, fire, swing, throw, light,
    /// turn to the crewmate, open the pause menu) and saves a screenshot of each. The joiner holds
    /// its pistol and faces the host so the host can photograph a crewmate.
    /// </summary>
    public static class DiveShots
    {
        public static bool Enabled => Array.IndexOf(Environment.GetCommandLineArgs(), "-hbdiveshot") >= 0;

        public static IEnumerator Host(Func<string, IEnumerator> shot, string dir)
        {
            yield return Until(() => PlayerController.Local != null, 30f);
            PlayerController me = PlayerController.Local;
            if (me == null) yield break;

            LocalInput.Scripted = true;
            LocalInput.ScriptPitch = 4f;
            var inv = me.GetComponent<Inventory>();
            var weapons = me.GetComponent<PlayerWeapons>();
            yield return Wait(2.5f);

            inv.Add(ItemId.Rifle);
            inv.Add(ItemId.Sledgehammer);
            inv.SetReserve(AmmoType.Rifle, 20);

            yield return shot("10_fp_crowbar");
            yield return Select(1);
            yield return shot("11_fp_pistol");

            LocalInput.ScriptAim = true;
            yield return Wait(0.6f);
            yield return shot("12_fp_pistol_ads");
            LocalInput.ScriptAim = false;
            yield return Wait(0.4f);

            int before = weapons.ShotCount;
            LocalInput.ScriptFire = true;
            yield return Until(() => weapons.ShotCount != before, 2f);
            yield return shot("13_fp_pistol_fire");
            LocalInput.ScriptFire = false;
            for (int i = 0; i < 4; i++)
            {
                yield return Wait(0.3f);
                yield return Pulse(() => LocalInput.ScriptFire = true, () => LocalInput.ScriptFire = false);
            }

            yield return Wait(0.6f);
            yield return shot("14_fp_impacts");
            yield return Pulse(() => LocalInput.ScriptReload = true, () => LocalInput.ScriptReload = false);
            yield return Wait(0.55f);
            yield return shot("15_fp_reload");
            yield return Wait(1.2f);

            yield return Select(inv.IndexOf(ItemId.Rifle));
            yield return shot("16_fp_rifle");
            LocalInput.ScriptAim = true;
            yield return Wait(0.6f);
            yield return shot("17_fp_rifle_ads");
            LocalInput.ScriptAim = false;
            yield return Wait(0.3f);
            before = weapons.ShotCount;
            LocalInput.ScriptFire = true;
            yield return Until(() => weapons.ShotCount != before, 2f);
            yield return shot("17b_fp_rifle_fire");
            LocalInput.ScriptFire = false;
            yield return Wait(0.4f);

            yield return Select(inv.IndexOf(ItemId.Sledgehammer));
            yield return shot("18_fp_sledge");
            yield return Pulse(() => LocalInput.ScriptFire = true, () => LocalInput.ScriptFire = false);
            yield return Wait(0.12f);
            yield return shot("19_fp_sledge_swing");
            yield return Wait(1.4f);

            yield return Select(inv.IndexOf(ItemId.Crowbar));
            yield return Pulse(() => LocalInput.ScriptFire = true, () => LocalInput.ScriptFire = false);
            yield return Wait(0.18f);
            yield return shot("20_fp_crowbar_swing");
            yield return Wait(0.8f);

            yield return Select(inv.IndexOf(ItemId.Flashlight));
            yield return Pulse(() => LocalInput.ScriptFire = true, () => LocalInput.ScriptFire = false);
            LocalInput.ScriptPitch = 12f;
            yield return Wait(0.6f);
            yield return shot("21_fp_flashlight");
            LocalInput.ScriptPitch = 4f;

            inv.RemoveAt(inv.IndexOf(ItemId.Rifle));
            inv.Add(ItemId.Cutter);
            yield return Select(inv.IndexOf(ItemId.Cutter));
            LocalInput.ScriptPitch = 20f;
            LocalInput.ScriptFire = true;
            yield return Wait(0.8f);
            yield return shot("22_fp_cutter");
            LocalInput.ScriptFire = false;
            LocalInput.ScriptPitch = 4f;

            inv.RemoveAt(inv.IndexOf(ItemId.Sledgehammer));
            inv.Add(ItemId.Charge, 3);
            yield return Select(inv.IndexOf(ItemId.Charge));
            yield return shot("23_fp_charge");
            LocalInput.ScriptPitch = -10f;
            yield return Pulse(() => LocalInput.ScriptFire = true, () => LocalInput.ScriptFire = false);
            yield return Wait(0.3f);
            yield return shot("24_fp_throw");
            LocalInput.ScriptPitch = 4f;
            yield return Until(() => GameObject.Find("ThrownCharge") != null, 2f);
            yield return Until(() => GameObject.Find("ThrownCharge") == null, 5f);
            yield return Wait(0.06f);
            yield return shot("25_explosion");
            yield return Wait(2f);

            yield return Select(inv.IndexOf(ItemId.RelayBeacon));
            yield return shot("26_fp_beacon");

            // face to face with the crewmate, who photographs us holding each item
            PlayerController mate = null;
            foreach (PlayerController p in UnityEngine.Object.FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
            {
                if (p != me) mate = p;
            }

            if (mate != null)
            {
                Debug.Log($"[DiveShots] me {me.transform.position} mate {mate.transform.position}");
                Face(me, mate.transform.position);
                LocalInput.ScriptPitch = 2f;
                yield return Wait(1.2f);
                foreach (ItemId id in new[] { ItemId.Pistol, ItemId.Crowbar, ItemId.Cutter, ItemId.Flashlight, ItemId.Charge, ItemId.RelayBeacon })
                {
                    int slot = inv.IndexOf(id);
                    if (slot < 0) continue;
                    yield return Select(slot);
                    File.WriteAllText(Path.Combine(dir, "sig_" + id), "");
                    yield return Wait(1.6f);
                }

                yield return shot("27_fp_crewmate");
            }

            // a pickup on the deck, with its prompt
            ItemPickup pickup = null;
            float best = float.MaxValue;
            foreach (ItemPickup p in UnityEngine.Object.FindObjectsByType<ItemPickup>(FindObjectsSortMode.None))
            {
                float d = (p.transform.position - me.transform.position).sqrMagnitude;
                if (!p.Taken && d < best)
                {
                    best = d;
                    pickup = p;
                }
            }

            if (pickup != null)
            {
                Vector3 away = me.transform.position - pickup.transform.position;
                away.y = 0f;
                Teleport(me, pickup.transform.position + (away.sqrMagnitude > 0.01f ? away.normalized : Vector3.back) * 1.3f);
                yield return Wait(0.3f);
                Face(me, pickup.transform.position);
                Debug.Log($"[DiveShots] pickup {pickup.Item}/{pickup.Ammo} at {pickup.transform.position}, me {me.transform.position}, children {pickup.transform.childCount}");
                LocalInput.ScriptPitch = Mathf.Atan2(1.5f, 1.3f) * Mathf.Rad2Deg; // eye height over distance
                yield return Wait(1f);
                yield return shot("28_pickup");
            }

            yield return Threat(me, inv, shot, dir);

            LocalInput.ScriptPitch = 4f;
            PauseMenu.DevShow(0);
            yield return null;
            Debug.Log("[DiveShots] pause: " + PauseMenu.Describe());
            yield return Wait(0.6f);
            yield return shot("29_pause");
            for (int tab = 0; tab < 4; tab++)
            {
                PauseMenu.DevShow(1, tab);
                yield return Wait(0.4f);
                yield return shot($"3{tab}_settings_{tab}");
            }

            PauseMenu.DevShow(2);
            yield return Wait(0.4f);
            yield return shot("34_confirm");
            PauseMenu.DevShow(-1);

            File.WriteAllText(Path.Combine(dir, "host_done"), "done");
            LocalInput.Scripted = false;
        }

        /// <summary>
        /// The repo drone: calm, spotting us, winding up, a real lunge and zap, shot down with the
        /// rifle, then going down and the crewmate getting us back up, and both end screens. The
        /// drone is brought over from Section B (its airlock is still shut) and held still for
        /// the posed shots; the zap is it doing its own thing.
        /// </summary>
        private static IEnumerator Threat(PlayerController me, Inventory inv, Func<string, IEnumerator> shot, string dir)
        {
            RepoDrone drone = null;
            yield return Until(() => (drone = NearestDrone(me)) != null, 10f);
            Debug.Log($"[DiveShots] drones {RepoDrone.All.Count}: " + string.Join(", ", RepoDrone.All.Select(d => $"{d.State} home {d.Home} at {d.transform.position:F1}")));
            if (drone == null) yield break;
            var health = me.GetComponent<PlayerHealth>();
            int mateCount = UnityEngine.Object.FindObjectsByType<PlayerController>(FindObjectsSortMode.None).Length - 1;

            Teleport(me, new Vector3(-1.4f, 0f, -3.8f));
            yield return Wait(0.3f);
            Face(me, new Vector3(-1.4f, 0f, 6f));
            LocalInput.ScriptPitch = -8f;
            if (inv.IndexOf(ItemId.Rifle) < 0)
            {
                // the hotbar is full by now: swap the torch for the rifle
                int cutter = inv.IndexOf(ItemId.Cutter);
                if (cutter >= 0) inv.RemoveAt(cutter);
                inv.Add(ItemId.Rifle);
            }

            inv.SetReserve(AmmoType.Rifle, 20);
            inv.SetCount(inv.IndexOf(ItemId.Rifle), ItemCatalog.Get(ItemId.Rifle).MagSize);
            RepoDrone.Verbose = true;
            yield return Select(inv.IndexOf(ItemId.Rifle));
            Debug.Log($"[DiveShots] threat: holding {inv.Held}");
            yield return Wait(0.4f);

            Vector3 eye = me.transform.position + Vector3.up * 1.6f;
            Vector3 fwd = me.transform.forward, right = me.transform.right;
            Vector3 far = me.transform.position + fwd * 5.5f - right * 1.3f + Vector3.up * 1.75f;
            RepoDrone.DevFrozen = true;
            drone.DevPlace(far, far - right * 3f - fwd * 0.5f + Vector3.down * 1.2f, DroneState.Patrol, 0f);
            yield return Wait(1.5f);
            yield return shot("35_drone_calm");

            // the skill tree on the visor: own the scans (in memory only, MenuShots' throwaway save
            // stays as it is on disk), fire ping and wall sight, shoot the brackets and the strip
            var save = HullBreach.SkillTree.SaveData.Current;
            foreach (string id in new[] { "sig_ghost_call", "scan_pattern", "scan_wall_sight" })
            {
                if (!save.IsUnlocked(id)) save.Unlocked.Add(id);
            }

            var skills = me.GetComponent<PlayerSkills>();
            bool pinged = skills != null && skills.TryPing() && skills.TryWallSight();
            Debug.Log($"[DiveShots] skills: ping and wall sight fired {pinged}");
            yield return Wait(0.5f);
            yield return shot("35b_skill_scan");

            drone.DevPlace(far, eye, DroneState.Chase, 1f);
            yield return Wait(0.8f);
            yield return shot("36_drone_spotted");

            drone.DevPlace(me.transform.position + fwd * 2.3f - right * 0.5f + Vector3.up * 1.45f, eye, DroneState.Windup, 1f);
            yield return Wait(0.45f);
            yield return shot("37_drone_windup");

            // let it go: it should lunge and zap on its own
            int hits = health.HitCount;
            RepoDrone.DevFrozen = false;
            yield return Until(() => health.HitCount != hits, 5f);
            Debug.Log($"[DiveShots] zap landed: {health.HitCount != hits}, health {health.Health:F0}, drone {drone.State}");
            yield return Wait(0.12f);
            yield return shot("38_zapped");

            // back off, and put it down with the rifle
            RepoDrone.DevFrozen = true;
            Vector3 at = me.transform.position + fwd * 4.5f + Vector3.up * 1.6f;
            drone.DevPlace(at, eye, DroneState.Chase, 1f);
            yield return Wait(0.5f);
            Face(me, at);
            float aimPitch = -Mathf.Atan2(at.y - eye.y, Vector3.Distance(new Vector3(at.x, 0f, at.z), new Vector3(eye.x, 0f, eye.z))) * Mathf.Rad2Deg;
            LocalInput.ScriptPitch = aimPitch;
            LocalInput.ScriptAim = true;
            yield return Wait(0.7f);
            yield return Pulse(() => LocalInput.ScriptFire = true, () => LocalInput.ScriptFire = false);
            yield return Wait(0.1f);
            yield return shot("39_drone_hit");
            yield return Wait(1.3f);
            LocalInput.ScriptPitch = aimPitch; // back down after the kick
            yield return Wait(0.2f);
            yield return Pulse(() => LocalInput.ScriptFire = true, () => LocalInput.ScriptFire = false);
            yield return Wait(0.12f);
            yield return shot("40_drone_kill");
            LocalInput.ScriptAim = false;
            Debug.Log($"[DiveShots] drone after two rifle hits: {drone.State}, health {drone.Health:F0}");
            if (!drone.Dead) drone.TakeDamage(999f, drone.transform.position, fwd); // so it can't wander off and take the crewmate down mid-sequence
            yield return Wait(2.5f);
            Face(me, drone.transform.position);
            LocalInput.ScriptPitch = 25f;
            yield return Wait(0.8f);
            yield return shot("41_drone_wreck");
            RepoDrone.DevFrozen = false;

            // hurt, then down
            LocalInput.ScriptPitch = 0f;
            health.Rpc_Hit(Mathf.Max(0f, health.Health - 22f), me.transform.position + fwd * 2f);
            yield return Wait(0.8f);
            yield return shot("42_low_health");
            health.Rpc_Hit(500f, me.transform.position + fwd * 2f);
            yield return Wait(0.35f);
            yield return shot("43a_going_down"); // the ragdoll mid-flop, from the death cam
            yield return Wait(1.65f);
            yield return shot("43_downed");

            // a charge goes off right next to the body (just the bang, nobody's hurt by it): bits come off
            Ragdoll body = me.GetComponent<PlayerAvatar>()?.Ragdoll;
            if (body != null && body.Limp)
            {
                ItemEffects.Explosion(body.Centre + me.transform.right * 1.1f, me.gameObject.scene.GetPhysicsScene());
                yield return Wait(0.5f);
                yield return shot("43d_blown_apart");
                yield return Wait(2f);
                yield return shot("43e_bits");
                int splats = 0, pools = 0;
                foreach (var d in UnityEngine.Object.FindObjectsByType<UnityEngine.Rendering.HighDefinition.DecalProjector>(FindObjectsSortMode.None))
                {
                    if (d.name == "Splat") splats++;
                    else if (d.name is "Pool" or "Smear") pools++;
                }

                Debug.Log($"[DiveShots] gore: {splats} splats, {pools} pools and smears, {UnityEngine.Object.FindObjectsByType<SeveredLimb>(FindObjectsSortMode.None).Length} limbs off");
            }

            File.WriteAllText(Path.Combine(dir, "sig_revive"), "");
            yield return Wait(3.6f);
            yield return shot("43b_being_revived"); // the crewmate kneeling over us, if they're in view
            yield return Until(() => !health.Downed, 30f); // roomy: hidden test windows run slow, and their timers with them
            if (health.Downed && mateCount == 0)
            {
                health.Rpc_Revive(); // nobody else on board to do it: get up on our own to see the ragdoll stand back up
                yield return Wait(0.25f);
                yield return shot("43c_getting_up");
            }
            Debug.Log($"[DiveShots] revived: {!health.Downed}, health {health.Health:F0}");
            yield return Wait(1.2f);
            yield return shot("44_revived");

            EndScreen.DevShow(false);
            yield return Wait(0.8f);
            yield return shot("45_dive_failed");
            UnityEngine.Object.FindAnyObjectByType<HullBreach.Gameplay.ExtractionZone>()?.DebugSetPayout(3, 3, 160);
            EndScreen.DevShow(true);
            yield return Wait(0.5f);
            yield return shot("46_dive_complete");
            EndScreen.DevHide();
            LocalInput.Scripted = true;
        }

        private static RepoDrone NearestDrone(PlayerController me)
        {
            RepoDrone best = null;
            float bestD = float.MaxValue;
            foreach (RepoDrone d in RepoDrone.All)
            {
                if (d == null || d.Object == null || !d.HasStateAuthority || d.Dead || d.Runner != me.Runner) continue;
                float dd = (d.transform.position - me.transform.position).sqrMagnitude;
                if (dd < bestD)
                {
                    bestD = dd;
                    best = d;
                }
            }

            return best;
        }

        /// <summary>The crewmate's half of the revive: walk over, look down at them, hold E.</summary>
        private static IEnumerator ReviveHost(PlayerController me, Func<string, IEnumerator> shot)
        {
            PlayerController host = null;
            foreach (PlayerController p in UnityEngine.Object.FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
            {
                if (p != me) host = p;
            }

            if (host == null) yield break;
            var hostHealth = host.GetComponent<PlayerHealth>();
            Ragdoll rag = host.GetComponent<PlayerAvatar>()?.Ragdoll;
            yield return Until(() => rag != null && rag.Limp, 3f);
            Vector3 Body() => rag != null && rag.Limp ? rag.Centre : host.transform.position;
            float PitchTo(Vector3 at) => -Mathf.Atan2(at.y - (me.transform.position.y + 1.6f), Vector3.Distance(new Vector3(at.x, 0f, at.z), new Vector3(me.transform.position.x, 0f, me.transform.position.z))) * Mathf.Rad2Deg;
            Debug.Log($"[DiveShots] joiner sees host limp {rag?.Limp}, body {Body():F2}, capsule {host.transform.position:F2}");

            // from where we stand: a look, then a shot at the body to see it flop
            Face(me, Body());
            LocalInput.ScriptPitch = PitchTo(Body());
            yield return Wait(0.8f);
            yield return shot("j_downed_wide");
            Vector3 before = Body();
            yield return Pulse(() => LocalInput.ScriptFire = true, () => LocalInput.ScriptFire = false);
            yield return Wait(0.15f);
            yield return shot("j_shot_body");
            yield return Wait(1.2f);
            Debug.Log($"[DiveShots] joiner shot the body: moved {Vector3.Distance(before, Body()):F2} m, host health {hostHealth?.Health:F0}");

            // walk up to the body itself (not the capsule) and get them up off it
            Vector3 body = Body();
            Vector3 to = me.transform.position - body;
            to.y = 0f;
            Teleport(me, new Vector3(body.x, me.transform.position.y, body.z) + to.normalized * 1.2f);
            yield return Wait(0.4f);
            Face(me, Body());
            LocalInput.ScriptPitch = PitchTo(Body());
            yield return Wait(0.8f);
            var interactor = me.GetComponent<PlayerInteractor>();
            Debug.Log($"[DiveShots] joiner looking at {(interactor?.CurrentTarget as Component)?.name} ({interactor?.CurrentTarget?.GetType().Name}), prompt {interactor?.CurrentTarget?.GetInteractPrompt()}");
            yield return shot("j_downed");
            LocalInput.ScriptInteract = true;
            yield return Wait(1.6f);
            yield return shot("j_reviving");
            yield return Until(() => !hostHealth.Downed, 4f);
            LocalInput.ScriptInteract = false;
            yield return Wait(0.25f);
            yield return shot("j_getting_up");
            yield return Wait(1f);
            yield return shot("j_got_up");
            LocalInput.ScriptPitch = 0f;
            Debug.Log($"[DiveShots] joiner revive done: host downed {hostHealth.Downed}, host limp {rag?.Limp}");
        }

        public static IEnumerator Joiner(Func<string, IEnumerator> shot, string signalDir)
        {
            string doneFile = Path.Combine(signalDir, "host_done");
            var handled = new System.Collections.Generic.HashSet<string>();
            yield return Until(() => PlayerController.Local != null, 30f);
            PlayerController me = PlayerController.Local;
            if (me == null) yield break;

            LocalInput.Scripted = true;
            LocalInput.ScriptPitch = 0f;
            yield return Wait(1.5f);
            Debug.Log($"[DiveShots] joiner at {me.transform.position}");
            var inv = me.GetComponent<Inventory>();
            inv.Add(ItemId.Rifle);
            yield return Select(inv.IndexOf(ItemId.Rifle));

            // keep facing the host as they move around
            float t = 0f;
            while (!File.Exists(doneFile) && t < 240f)
            {
                foreach (PlayerController p in UnityEngine.Object.FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
                {
                    if (p != me) Face(me, p.transform.position);
                }

                foreach (string f in Directory.GetFiles(signalDir, "sig_*"))
                {
                    if (handled.Add(f))
                    {
                        if (f.EndsWith("sig_revive"))
                        {
                            yield return ReviveHost(me, shot);
                            continue;
                        }

                        yield return Wait(0.6f);
                        yield return shot("j_" + Path.GetFileName(f).Substring(4));
                    }
                }

                yield return Wait(0.25f);
                t += 0.25f;
            }

            LocalInput.Scripted = false;
        }

        private static void Face(PlayerController me, Vector3 target)
        {
            Vector3 d = target - me.transform.position;
            d.y = 0f;
            if (d.sqrMagnitude < 0.01f) return;
            float want = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            LocalInput.ScriptTurn(Mathf.DeltaAngle(me.transform.eulerAngles.y, want));
        }

        private static void Teleport(PlayerController me, Vector3 pos)
        {
            // through NetworkTransform, or it puts the player straight back
            var cc = me.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            var nt = me.GetComponent<Fusion.NetworkTransform>();
            if (nt != null) nt.Teleport(pos + Vector3.up * 0.05f);
            else me.transform.position = pos + Vector3.up * 0.05f;
            if (cc != null) cc.enabled = true;
        }

        private static IEnumerator Select(int slot)
        {
            if (slot < 0) yield break;
            LocalInput.ScriptSelect(slot);
            yield return Wait(0.8f);
        }

        private static IEnumerator Pulse(Action on, Action off)
        {
            on();
            yield return Wait(0.1f);
            off();
        }

        private static IEnumerator Wait(float s)
        {
            yield return new WaitForSecondsRealtime(s);
        }

        private static IEnumerator Until(Func<bool> done, float timeout)
        {
            float t = 0f;
            while (!done() && t < timeout)
            {
                t += Time.unscaledDeltaTime;
                yield return null;
            }
        }
    }
}
