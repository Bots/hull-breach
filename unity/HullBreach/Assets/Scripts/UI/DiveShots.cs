using System;
using System.Collections;
using System.IO;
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
