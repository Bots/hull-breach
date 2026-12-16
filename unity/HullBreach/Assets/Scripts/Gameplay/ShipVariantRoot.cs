using UnityEngine;

namespace HullBreach.Gameplay
{
    /// <summary>
    /// Parent of dressing that only belongs to one ship condition (see ShipCondition). Space
    /// roots are active in the saved scene and crash roots inactive, so anything that never
    /// hears from ShipCondition (offline tools, a late join before the value arrives) shows
    /// the usual derelict-in-space.
    /// </summary>
    public class ShipVariantRoot : MonoBehaviour
    {
        public enum Variant { Space, Crashed }

        [SerializeField] private Variant _variant;

        public Variant Shows => _variant;

        public static void ApplyAll(bool crashed)
        {
            foreach (ShipVariantRoot root in FindObjectsByType<ShipVariantRoot>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                root.gameObject.SetActive((root._variant == Variant.Crashed) == crashed);
            }
        }
    }
}
