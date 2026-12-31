using UnityEngine;

namespace FrikySOLStreaming
{
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    internal class FlightAddon : MonoBehaviour
    {
        internal void Start()
        {
            Debug.Log("[FrikySOLStreaming] Flight plugin loaded.");
        }
    }
}
