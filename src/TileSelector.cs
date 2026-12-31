using System;
using UnityEngine;

namespace FrikySOLStreaming
{
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    internal class TileSelector : MonoBehaviour
    {
        private readonly WebMercator provider = new EoxCloudlessProvider();
        private readonly TileRenderer tileRenderer = new TileRenderer();
        private (int Zoom, int X, int Y)? currentTile;
        private TileRequest currentRequest;
        internal Texture2D CurrentTexture { get; private set; }

        internal void Start()
        {
            Debug.Log("[FrikySOLStreaming] Flight plugin loaded.");
        }

        internal void Update()
        {
            var vessel = FlightGlobals.ready && FlightGlobals.fetch != null ? FlightGlobals.ActiveVessel : null;
            if (vessel == null || vessel.orbitDriver == null || vessel.orbit == null || vessel.mainBody?.bodyName != "Earth") return;

            var tile = provider.GetTile(vessel.latitude, vessel.longitude);

            if (tile != currentTile)
            {
                currentTile = tile;

                if (currentRequest != null) {
                    currentRequest.Wanted = false;
                }

                currentRequest = null;
                CurrentTexture = null;
            }

            TileDownloadQueue.Update();
            if (!tile.HasValue || currentRequest != null || CurrentTexture != null) return;

            var (zoom, x, y) = tile.Value;
            Debug.Log(FormattableString.Invariant($"[FrikySOLStreaming] {vessel.vesselName} at {vessel.latitude:F6}, {vessel.longitude:F6} | Tile {zoom}/{x}/{y}"));
            LoadTile(tile.Value);
        }

        private async void LoadTile((int Zoom, int X, int Y) tile)
        {
            var request = TileCache.Request(provider, tile);
            currentRequest = request;

            var texture = await request.Texture;
            if (this == null || currentRequest != request) return;

            CurrentTexture = texture;
            currentRequest = null;
        }

        internal void LateUpdate()
        {
            if (CurrentTexture == null || !currentTile.HasValue || MapView.MapIsEnabled) return;

            var body = FlightGlobals.currentMainBody;
            if (body == null || body.bodyName != "Earth") return;

            tileRenderer.Draw(body, provider, currentTile.Value, CurrentTexture);
        }

        internal void OnDestroy()
        {
            tileRenderer.Clear();
            TileCache.Clear();
        }
    }
}
