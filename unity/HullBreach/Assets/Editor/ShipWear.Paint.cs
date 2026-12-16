using UnityEngine;

namespace HullBreach.Editor
{
    /// <summary>
    /// Paint that's been knocked about: chips back to bare metal and rust along the accent stripe,
    /// the kick plate, the corners and the door frames, the places people and carts actually hit,
    /// and big soft tonal patches so no two stretches of deck read as the same flat colour.
    /// </summary>
    internal static partial class ShipWear
    {
        private const float StripeY = 1.025f; // middle of the accent band (0.95 to 1.1)

        private static string Tone(System.Random r, out float smoothness)
        {
            double d = r.NextDouble();
            if (d < 0.4)
            {
                smoothness = 0.2f;
                return $"decal_tone_rust_{r.Next(2)}";
            }

            if (d < 0.75)
            {
                smoothness = 0.45f; // polished by boots
                return $"decal_tone_worn_{r.Next(2)}";
            }

            smoothness = 0.3f;
            return "decal_tone_dark_0";
        }

        private static void PaintRoom(Transform root, float cz, char letter, bool northDoor, bool southDoor, float doorHalf)
        {
            const float half = ShipInteriorKit.RoomInner;
            var r = new System.Random(letter * 2203 + 41);
            bool Door(char wall, float along, float width) =>
                ((wall == 'N' && northDoor) || (wall == 'S' && southDoor)) && Mathf.Abs(along) - width / 2f < doorHalf + 0.25f;

            foreach (char wall in new[] { 'N', 'S', 'E', 'W' })
            {
                // the stripe sits at trolley height: it takes the knocks
                for (int i = 0, n = 3 + r.Next(3); i < n; i++)
                {
                    float w = Range(r, 0.9f, 2.2f), along = Range(r, -half + w / 2f, half - w / 2f);
                    if (!Door(wall, along, w))
                    {
                        Decal(root, $"decal_chips_band_{r.Next(3)}", WallPoint(wall, cz, half, along, StripeY + Range(r, -0.08f, 0.08f)), Into(wall),
                            new Vector2(w, w * Range(r, 0.22f, 0.32f)), 0.15f, smoothness: 0.45f, flip: r.NextDouble() < 0.5);
                    }
                }

                // kick plate: scuffed by boots and crates
                for (int i = 0, n = 2 + r.Next(3); i < n; i++)
                {
                    float w = Range(r, 0.8f, 1.8f), along = Range(r, -half + w / 2f, half - w / 2f);
                    if (!Door(wall, along, w))
                    {
                        Decal(root, $"decal_chips_band_{r.Next(3)}", WallPoint(wall, cz, half, along, Range(r, 0.1f, 0.2f)), Into(wall),
                            new Vector2(w, Range(r, 0.22f, 0.36f)), 0.15f, smoothness: 0.45f, flip: r.NextDouble() < 0.5, upsideDown: r.NextDouble() < 0.5);
                    }
                }

                // both ends of the wall: the corner edge
                foreach (int end in new[] { -1, 1 })
                {
                    float h = Range(r, 0.7f, 2.1f);
                    Decal(root, $"decal_chips_edge_{r.Next(3)}", WallPoint(wall, cz, half, end * (half - Range(r, 0.08f, 0.2f)), Range(r, 0.05f, 0.5f) + h / 2f),
                        Into(wall), new Vector2(Range(r, 0.22f, 0.4f), h), 0.15f, smoothness: 0.45f, flip: r.NextDouble() < 0.5);
                }

                // a few random knocks mid-wall
                for (int i = 0, n = 1 + r.Next(3); i < n; i++)
                {
                    float sz = Range(r, 0.35f, 0.8f), along = Range(r, -half + 0.5f, half - 0.5f);
                    if (!Door(wall, along, sz))
                    {
                        Decal(root, $"decal_chips_patch_{r.Next(3)}", WallPoint(wall, cz, half, along, Range(r, 0.4f, 2.2f)), Into(wall),
                            new Vector2(sz, sz * Range(r, 0.7f, 1.2f)), 0.15f, smoothness: 0.45f, flip: r.NextDouble() < 0.5);
                    }
                }
            }

            // door frames: jambs worn at hand and hip height, sill worn by feet
            foreach ((char wall, bool has) in new[] { ('N', northDoor), ('S', southDoor) })
            {
                if (!has)
                {
                    continue;
                }

                foreach (int side in new[] { -1, 1 })
                {
                    float h = Range(r, 0.9f, 1.6f);
                    Decal(root, $"decal_chips_edge_{r.Next(3)}", WallPoint(wall, cz, half, side * (doorHalf + Range(r, 0.05f, 0.15f)), Range(r, 0.3f, 0.8f) + h / 2f),
                        Into(wall), new Vector2(Range(r, 0.2f, 0.32f), h), 0.3f, smoothness: 0.45f, flip: r.NextDouble() < 0.5);
                }

                Decal(root, $"decal_chips_band_{r.Next(3)}", WallPoint(wall, cz, half - 0.35f, Range(r, -0.6f, 0.6f), 0f), Quaternion.Euler(90f, 0f, 0f),
                    new Vector2(doorHalf * 1.7f, Range(r, 0.4f, 0.6f)), 0.2f, smoothness: 0.5f);
            }

            // tonal patches: no two stretches of deck the same colour
            for (int i = 0, n = 6 + r.Next(3); i < n; i++)
            {
                string tex = Tone(r, out float smooth);
                float sz = Range(r, 2.5f, 5f);
                var p = new Vector3(Range(r, -half + 1f, half - 1f), 0f, cz + Range(r, -half + 1f, half - 1f));
                Decal(root, tex, p, Quaternion.Euler(90f, Range(r, 0f, 360f), 0f), new Vector2(sz, sz * Range(r, 0.6f, 1f)), 0.25f, smoothness: smooth);
            }
        }

        private static void PaintCorridor(Transform root, float z0, float z1, float half)
        {
            var r = new System.Random(Mathf.RoundToInt(z0 * 13f) + 977);
            for (float z = z0 + 1f; z < z1 - 1f; z += Range(r, 2.5f, 5f))
            {
                char wall = r.NextDouble() < 0.5 ? 'E' : 'W';
                float sz = Range(r, 0.35f, 0.75f);
                Decal(root, $"decal_chips_patch_{r.Next(3)}", WallPoint(wall, 0f, half, z, Range(r, 0.3f, 1.6f)), Into(wall),
                    new Vector2(sz, sz * Range(r, 0.7f, 1.2f)), 0.15f, smoothness: 0.45f, flip: r.NextDouble() < 0.5);
            }

            for (float z = z0 + 2f; z < z1 - 2f; z += Range(r, 4f, 7f))
            {
                string tex = Tone(r, out float smooth);
                Decal(root, tex, new Vector3(Range(r, -0.4f, 0.4f), 0f, z), Quaternion.Euler(90f, 90f + Range(r, -20f, 20f), 0f),
                    new Vector2(Range(r, 2.5f, 4.5f), Range(r, 1.8f, 2.6f)), 0.25f, smoothness: smooth);
            }
        }
    }
}
