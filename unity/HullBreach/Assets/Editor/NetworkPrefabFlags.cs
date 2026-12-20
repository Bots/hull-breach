using Fusion;

namespace HullBreach.Editor
{
    /// <summary>
    /// Scaffolder helper for the shared world objects the master client spawns (the room's
    /// LobbyManager, the ship's airlocks and puzzle rooms, pickups, drones). Flags them master client
    /// objects so they move over to whoever becomes master when the host quits, instead of the
    /// default "destroy when state authority leaves", which took the whole room down with the host.
    /// </summary>
    public static class NetworkPrefabFlags
    {
        public static NetworkObject MasterOwned(this NetworkObject no)
        {
            no.Flags = (no.Flags | NetworkObjectFlags.MasterClientObject)
                & ~NetworkObjectFlags.DestroyWhenStateAuthorityLeaves
                & ~NetworkObjectFlags.AllowStateAuthorityOverride;
            return no;
        }
    }
}
