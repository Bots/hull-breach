using UnityEngine;

namespace HullBreach.Editor
{
    /// <summary>
    /// Botsone Industries built this ship and walked away from it. Their mark is all over it:
    /// the company logo in crew staging and extraction, the builder's registry plate by the
    /// first door, morale posters in every section, and "property of" stencils down the
    /// corridors. Art comes from tools/generate_branding.py. Lore: docs/LORE.md.
    /// </summary>
    internal static class BotsoneBranding
    {
        private const float Half = ShipInteriorKit.RoomInner;

        internal static void BrandRoom(Transform section, float cz, char letter)
        {
            var root = new GameObject("Botsone").transform;
            root.SetParent(section, false);

            // Logo on the south wall's right-hand bay, across from the sector graphic.
            if (letter is 'A' or 'E')
            {
                ShipInteriorKit.Decal(root, "decal_botsone_logo", new Vector3(4.2f, 1.95f, cz - Half), Quaternion.Euler(0f, 180f, 0f), new Vector2(2.8f, 1.4f));
            }

            // Builder's plate above the fire alarm by the first pressure door.
            if (letter == 'A')
            {
                ShipInteriorKit.Decal(root, "decal_botsone_plate", new Vector3(-1.85f, 2.15f, cz + Half), Quaternion.identity, new Vector2(0.48f, 0.3f), 0.2f);
            }

            // A morale poster on the west wall, clear of the viewports (z -4..0) and the racks.
            string poster = letter % 2 == 0 ? "decal_botsone_poster_hull" : "decal_botsone_poster_safety";
            ShipInteriorKit.Decal(root, poster, new Vector3(-Half, 1.75f, cz + 1.1f), Quaternion.Euler(0f, -90f, 0f), new Vector2(0.6f, 0.9f), 0.2f);
        }

        internal static void BrandCorridor(Transform corridor, float cz, float length)
        {
            // "Property of" stencil on the east wall, between the frame numbers.
            float z0 = cz - length / 2f;
            ShipInteriorKit.Decal(corridor, "decal_botsone_stencil", new Vector3(1.35f, 1.45f, z0 + 9f), Quaternion.Euler(0f, 90f, 0f), new Vector2(1.6f, 0.32f), 0.2f); // fits inside one 2m frame bay;
        }
    }
}
