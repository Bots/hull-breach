namespace HullBreach.Player
{
    /// <summary>
    /// MVP_PLAN Phase 1.3. Anything a player can aim at and press "E" on
    /// implements this -- puzzle levers/keypads (Phase 4), item pickups,
    /// airlock buttons (Phase 2), the relay beacon (Phase 3), etc.
    /// </summary>
    public interface IInteractable
    {
        /// <summary>
        /// Short label for the interact prompt UI, e.g. "Pull Lever",
        /// "Pick Up Relay Beacon". Return null/empty to suppress the
        /// prompt for this object (e.g. already-used one-shots).
        /// </summary>
        string GetInteractPrompt();

        /// <summary>Whether this object currently accepts an interact (e.g. false while on cooldown).</summary>
        bool CanInteract();

        /// <summary>
        /// Called when the local player presses interact while looking
        /// at this object within range. Implementations that need
        /// network authority must check it themselves (e.g. via
        /// HasStateAuthority on a NetworkBehaviour) -- this interface
        /// deliberately has no Fusion dependency so pure-logic puzzle
        /// pieces can implement it too.
        /// </summary>
        void Interact(PlayerInteractor interactor);
    }
}
