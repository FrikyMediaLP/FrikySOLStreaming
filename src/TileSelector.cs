using UnityEngine;

namespace FrikySOLStreaming
{
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    internal class TileSelector : MonoBehaviour
    {
        internal void Start()
        {
            Debug.Log("[FrikySOLStreaming] Flight plugin loaded.");
        }

        internal void Update()
        {
            var vessel = FlightGlobals.ready && FlightGlobals.fetch != null ? FlightGlobals.ActiveVessel : null;
            if (vessel == null || vessel.orbitDriver == null || vessel.orbit == null || vessel.mainBody?.bodyName != "Earth") return;
            Debug.Log(FormattableString.Invariant($"[FrikySOLStreaming] {vessel.vesselName} at {vessel.latitude:F6}, {vessel.longitude:F6}"));
        }
    }
}
