using System.Collections.Generic;
using UnityEngine;

namespace HullBreach.Editor
{
    /// <summary>
    /// The crew lived here, not just worked here: a stool by the wall where someone took their
    /// break (sometimes knocked over), a thermos and cans left beside it, boots kicked off against
    /// a wall, a bin with a bag dumped next to it, a clipboard and a torch dropped by a door, a
    /// toolbox someone never put away, and a clock on the wall that stopped.
    /// </summary>
    internal static partial class ShipWear
    {
        internal static void LivedRoom(Transform section, float cz, char letter, bool northDoor, bool southDoor, float centreHalfZ)
        {
            const float half = ShipInteriorKit.RoomInner;
            Physics.SyncTransforms();
            var r = new System.Random(letter * 7919 + 41);
            Transform root = new GameObject("Belongings").transform;
            root.SetParent(section, false);

            bool Lane(Vector3 p)
            {
                float ax = Mathf.Abs(p.x), az = Mathf.Abs(p.z - cz);
                if (ax < 3.8f && az < centreHalfZ + 0.4f)
                {
                    return true; // puzzle floor
                }

                return ax < 2.4f && az > half - 2.4f && ((p.z > cz && northDoor) || (p.z < cz && southDoor));
            }

            Vector3 NearWall(char wall, float along, float dist) => wall switch
            {
                'N' => new Vector3(along, 0f, cz + half - dist),
                'S' => new Vector3(along, 0f, cz - half + dist),
                'E' => new Vector3(half - dist, 0f, cz + along),
                _ => new Vector3(-half + dist, 0f, cz + along),
            };

            // Place a model standing (or lying) on the deck; null if it would hit anything.
            GameObject Put(string model, Vector3 at, float yaw, bool tipOver = false, string part = null)
            {
                if (Lane(at))
                {
                    return null;
                }

                GameObject go = ThirdPartyProps.Place(root, model, part, at, yaw);
                if (tipOver)
                {
                    Bounds b0 = ThirdPartyProps.Bounds(go);
                    go.transform.RotateAround(b0.center, go.transform.right, 90f + Range(r, -6f, 6f));
                }

                Bounds b = ThirdPartyProps.Bounds(go);
                go.transform.position += new Vector3(0f, -b.min.y, 0f);
                b = ThirdPartyProps.Bounds(go);
                go.SetActive(false); // test against everything else, not itself
                bool hit = b.min.x < -half + 0.02f || b.max.x > half - 0.02f || b.min.z < cz - half + 0.02f || b.max.z > cz + half - 0.02f
                           || Occupied(section, new Bounds(b.center + Vector3.up * 0.03f, b.size - new Vector3(0f, 0.04f, 0f)));
                if (hit)
                {
                    Object.DestroyImmediate(go);
                    return null;
                }

                go.SetActive(true);
                Physics.SyncTransforms();
                return go;
            }

            // Try a few spots along random walls for a vignette anchored at the wall.
            bool Vignette(System.Func<char, Vector3, Vector3, bool> build)
            {
                for (int tries = 0; tries < 14; tries++)
                {
                    char wall = "NSEW"[r.Next(4)];
                    Vector3 at = NearWall(wall, Range(r, -4.8f, 4.8f), Range(r, 0.35f, 0.6f));
                    Vector3 inward = wall switch { 'N' => Vector3.back, 'S' => Vector3.forward, 'E' => Vector3.left, _ => Vector3.right };
                    if (build(wall, at, inward))
                    {
                        return true;
                    }
                }

                return false;
            }

            float Facing(Vector3 inward) => Mathf.Atan2(inward.x, inward.z) * Mathf.Rad2Deg;
            Vector3 Along(Vector3 inward) => Vector3.Cross(Vector3.up, inward);

            var kinds = new List<int> { 0, 1, 2, 3, 4 };
            for (int i = kinds.Count - 1; i > 0; i--)
            {
                int j = r.Next(i + 1);
                (kinds[i], kinds[j]) = (kinds[j], kinds[i]);
            }

            int want = 3 + r.Next(2);
            foreach (int kind in kinds)
            {
                if (want == 0)
                {
                    break;
                }

                bool placed = kind switch
                {
                    // break spot: stool, maybe knocked over, thermos and cans beside it
                    0 => Vignette((wall, at, inward) =>
                    {
                        bool tipped = r.NextDouble() < 0.45;
                        GameObject stool = Put("metal_stool_01", at + inward * 0.15f, Range(r, 0f, 360f), tipped);
                        if (stool == null)
                        {
                            return false;
                        }

                        Vector3 side = Along(inward) * (r.NextDouble() < 0.5 ? -1f : 1f);
                        Put("modified_thermos", at + side * Range(r, 0.45f, 0.6f) + inward * Range(r, -0.05f, 0.2f), Range(r, 0f, 360f), r.NextDouble() < 0.3);
                        Put("russian_food_cans_01", at - side * Range(r, 0.45f, 0.65f) + inward * Range(r, 0f, 0.25f), Range(r, 0f, 360f));
                        return true;
                    }),
                    // boots kicked off against the wall
                    1 => Vignette((wall, at, inward) =>
                        Put("rubber_boots", at - inward * 0.12f, Facing(inward) + Range(r, -25f, 25f), r.NextDouble() < 0.25) != null),
                    // bin in the corner and a bag dumped beside it
                    2 => Vignette((wall, at, inward) =>
                    {
                        Vector3 corner = at + inward * 0.3f;
                        GameObject bin = Put("metal_trash_can", corner, Range(r, 0f, 360f), part: "metal_trash_can_rust"); // the file holds a clean and a rusty bin side by side
                        if (bin == null)
                        {
                            return false;
                        }

                        Put("trashbag", corner + Along(inward) * Range(r, 0.55f, 0.75f) * (r.NextDouble() < 0.5 ? -1f : 1f) + inward * 0.15f, Range(r, 0f, 360f));
                        return true;
                    }),
                    // dropped on the way out: a clipboard or binder, and a torch
                    3 => Vignette((wall, at, inward) =>
                    {
                        Vector3 p = at + inward * Range(r, 0.3f, 0.9f);
                        GameObject paper = Put(r.NextDouble() < 0.5 ? "clipboard" : "binder_notebook", p, Range(r, 0f, 360f), true);
                        if (paper == null)
                        {
                            return false;
                        }

                        Put("signal_flashlight", p + new Vector3(Range(r, -0.7f, 0.7f), 0f, Range(r, -0.7f, 0.7f)), Range(r, 0f, 360f), true);
                        return true;
                    }),
                    // a job left half done: toolbox open on the deck, oil can by it
                    _ => Vignette((wall, at, inward) =>
                    {
                        GameObject box = Put("metal_toolbox", at, Facing(inward) + Range(r, -20f, 20f));
                        if (box == null)
                        {
                            return false;
                        }

                        Put("small_oil_can_01", at + Along(inward) * Range(r, 0.45f, 0.6f) + inward * Range(r, 0f, 0.3f), Range(r, 0f, 360f), r.NextDouble() < 0.4);
                        return true;
                    }),
                };

                if (placed)
                {
                    want--;
                }
            }

            // a clock that stopped, high on a side wall (the end walls carry the sector signs), in
            // about half the rooms, clear of the window bay and the company branding
            var brand = new List<Vector3>();
            foreach (Transform t in section.GetComponentsInChildren<Transform>(true))
            {
                if (t.parent != null && t.parent.name == "Botsone")
                {
                    brand.Add(t.position);
                }
            }

            if (r.NextDouble() < 0.55)
            {
                for (int tries = 0; tries < 10; tries++)
                {
                    char wall = r.NextDouble() < 0.5 ? 'E' : 'W';
                    float along = Range(r, -4.6f, 4.6f);
                    if (along > -4.8f && along < 0.8f && letter is 'A' or 'E')
                    {
                        continue; // viewport bay (A east, E west; skip both sides, cheap and safe)
                    }

                    GameObject clock = ThirdPartyProps.OnWall(root, "wall_clock", null, wall, cz, along, 2.15f, false);
                    Bounds b = ThirdPartyProps.Bounds(clock);
                    clock.SetActive(false);
                    bool clash = Occupied(section, new Bounds(b.center, b.size + new Vector3(0.3f, 0.3f, 0.3f)))
                                 || brand.Exists(p => (p - b.center).sqrMagnitude < 2.4f * 2.4f);
                    if (!clash)
                    {
                        clock.SetActive(true);
                        Physics.SyncTransforms();
                        break;
                    }

                    Object.DestroyImmediate(clock);
                }
            }
        }
    }
}
