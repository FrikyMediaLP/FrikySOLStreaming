using System;
using System.Collections.Generic;
using UnityEngine;

namespace FrikySOLStreaming
{
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    internal class TileSelector : MonoBehaviour
    {
        private const int MaxRequests = 8;

        private readonly StreamingSettings settings = new StreamingSettings();
        private StreamingWindow window;
        private readonly EoxCloudlessProvider eox = new EoxCloudlessProvider();
        private readonly MicrosoftNaipProvider naip = new MicrosoftNaipProvider();
        private readonly TileRenderer tileRenderer = new TileRenderer();
        private readonly List<TileLayer> layers = new List<TileLayer>();
        private readonly List<TileRequest> requests = new List<TileRequest>();
        private readonly List<(double Priority, (int Zoom, int X, int Y) Tile)> missing = new List<(double, (int, int, int))>();
        private double horizon;

        internal void Start()
        {
            settings.Load(eox.TileSize);
            window = new StreamingWindow(settings);
            if (StreamingSettings.DebugEnabled) Debug.Log("[FrikySOLStreaming] Flight plugin loaded.");
        }

        internal void Update()
        {
            var vessel = FlightGlobals.ready && FlightGlobals.fetch != null ? FlightGlobals.ActiveVessel : null;
            if (!settings.Enabled || vessel == null || vessel.orbitDriver == null || vessel.orbit == null || vessel.mainBody?.bodyName != "Earth" || vessel.mainBody.pqsController == null || !vessel.mainBody.pqsController.isActive || MapView.MapIsEnabled || !eox.GetTile(vessel.latitude, vessel.longitude).HasValue)
            {
                if (layers.Count > 0) ClearLayers();
                return;
            }

            var position = eox.Project(vessel.latitude, vessel.longitude, 0);
            double u = position.X;
            double v = 1d - position.Y;
            if (UpdateLayers(vessel, u, v)) {
                SelectTiles(u, v);
            }

            LoadTiles();
            TileDownloadQueue.Update();
        }

        private WebMercator ProviderForZoom(int zoom)
        {
            if (zoom <= eox.MaxZoom) return eox;
            return naip;
        }

        private int MaxZoom(Vessel vessel, double u)
        {
            if (!settings.NaipEnabled || !naip.InRange(vessel.latitude, u * 360d - 180d)) return eox.MaxZoom;

            // Skip extra detail if we cross a whole tile in under a second.
            double circumference = 2d * Math.PI * vessel.mainBody.Radius * Math.Cos(vessel.latitude * Math.PI / 180d);
            int zoom = naip.MaxZoom;
            while (zoom > eox.MaxZoom && circumference / (1 << zoom) < vessel.horizontalSrfSpeed * TimeWarp.CurrentRate) {
                zoom--;
            }

            return zoom;
        }

        private bool UpdateLayers(Vessel vessel, double u, double v)
        {
            double altitude = Math.Max(0d, vessel.altitude);
            double radius = vessel.mainBody.Radius;
            horizon = Math.Max(settings.MinDistanceKm * 1000d / radius, Math.Acos(radius / (radius + altitude)));

            // Mercator stretches distances toward the poles. Use the far side of the visible area.
            double latitude = Math.Min(Math.Abs(vessel.latitude) * Math.PI / 180d + horizon, eox.MaxLatitude * Math.PI / 180d);
            double extent = horizon / (2d * Math.PI * Math.Cos(latitude));
            int detailRadius = Math.Min(settings.MaxRadius, settings.GroundRadius + (int)Math.Sqrt(altitude / (settings.AltitudeScaleKm * 1000d)));
            int maxZoom = MaxZoom(vessel, u);
            int count = 0;
            bool changed = false;

            // Keep the existing EOX layers when entering or leaving NAIP coverage.
            while (layers.Count > 0 && layers[0].Zoom > maxZoom)
            {
                layers[0].Clear();
                layers.RemoveAt(0);
                changed = true;
            }

            for (int zoom = maxZoom; zoom >= 0; zoom--)
            {
                if (count == layers.Count || layers[count].Zoom != zoom) {
                    layers.Insert(count, new TileLayer(zoom, ProviderForZoom(zoom).TileSize, eox.MaxZoom));
                }

                var layer = layers[count];
                layer.SetDebug(StreamingSettings.DebugEnabled);
                int range = zoom > eox.MaxZoom ? settings.GroundRadius : Math.Max(settings.GroundRadius, detailRadius - (eox.MaxZoom - zoom) * settings.RadiusDropPerZoom);
                changed |= layer.Move(u, v, range);
                count++;

                // Allow half a tile for the offset between the vessel and the grid centre.
                if (zoom <= eox.MaxZoom && (layer.Size == layer.World || range - 0.5d >= extent * layer.World)) break;
            }

            while (layers.Count > count)
            {
                layers[layers.Count - 1].Clear();
                layers.RemoveAt(layers.Count - 1);
                changed = true;
            }

            return changed;
        }

        private void SelectTiles(double u, double v)
        {
            for (int i = requests.Count - 1; i >= 0; i--)
            {
                var request = requests[i];
                int level = layers[0].Zoom - request.Tile.Zoom;
                if (level >= 0 && level < layers.Count && layers[level].Contains(request.Tile)) continue;

                request.Skipped = true;
                requests.RemoveAt(i);
            }

            missing.Clear();
            foreach (var layer in layers)
            {
                double centerX = u * layer.World;
                double centerY = v * layer.World;
                for (int x = 0; x < layer.Size; x++)
                {
                    for (int y = 0; y < layer.Size; y++)
                    {
                        if (layer.Ready(x, y)) continue;

                        int column = layer.Left + x;
                        int row = layer.Bottom + y;
                        var tile = (layer.Zoom, (column + layer.World) % layer.World, layer.World - 1 - row);
                        if (IsRequested(tile)) continue;

                        double dx = column + 0.5d - centerX;
                        double dy = row + 0.5d - centerY;

                        // Cover the vessel at every zoom first, then favour the nearest sharp tiles.
                        int level = layers[0].Zoom - layer.Zoom;
                        double priority = (dx * dx + dy * dy) * Math.Min(1 + level, 3);
                        if (column == Math.Floor(centerX) && row == Math.Floor(centerY)) {
                            priority = layer.Zoom == eox.MaxZoom ? -3d : level == 0 ? -2d : -1d;
                        }

                        missing.Add((priority, tile));
                    }
                }
            }

            missing.Sort((a, b) => b.Priority.CompareTo(a.Priority));
        }

        private bool IsRequested((int Zoom, int X, int Y) tile)
        {
            foreach (var request in requests) {
                if (request.Tile == tile) return true;
            }

            return false;
        }

        private void LoadTiles()
        {
            int active = 0;
            int activeNaip = 0;
            for (int i = requests.Count - 1; i >= 0; i--)
            {
                var request = requests[i];
                if (!request.Texture.IsCompleted)
                {
                    // Keep looking for disk hits during a provider outage.
                    if (request.RetryAt > Time.realtimeSinceStartup) continue;
                    if (request.Download != null && TileDownloadQueue.IsPaused(request.Provider)) continue;

                    if (request.Provider == naip) activeNaip++;
                    else active++;

                    continue;
                }

                requests.RemoveAt(i);
                var texture = request.Texture.Result;
                if (texture != null || request.NotAvailable) {
                    layers[layers[0].Zoom - request.Tile.Zoom].Paint(request.Tile, texture);
                }
            }

            // A backlog of NAIP retries must leave room for the global base.
            active += Math.Min(activeNaip, MicrosoftNaipProvider.MaxRequests);
            for (int i = missing.Count - 1; i >= 0 && active < MaxRequests; i--)
            {
                var tile = missing[i].Tile;
                var provider = ProviderForZoom(tile.Zoom);
                if (provider == naip && activeNaip >= MicrosoftNaipProvider.MaxRequests) continue;

                missing.RemoveAt(i);
                requests.Add(TileCache.Request(provider, tile));
                if (provider == naip) activeNaip++;
                active++;
            }
        }

        internal void LateUpdate()
        {
            if (layers.Count == 0) return;

            var vessel = FlightGlobals.fetch?.activeVessel;
            if (!settings.Enabled || MapView.MapIsEnabled || vessel?.mainBody?.bodyName != "Earth")
            {
                tileRenderer.Clear();
                return;
            }

            // Finish the coarser imagery before using it to blend the next level's edges.
            int baseIndex = layers[0].Zoom - eox.MaxZoom;
            var parent = layers[baseIndex];
            var reference = settings.ColorMatching ? parent : null;
            for (int i = baseIndex - 1; i >= 0; i--)
            {
                if (layers[i].Count == 0) continue;

                layers[i].UpdateDisplay(reference, settings.EdgeBlending ? parent : null);
                parent = layers[i];
            }

            tileRenderer.Draw(vessel, eox, layers, horizon);
        }

        private void ClearLayers()
        {
            foreach (var request in requests) {
                request.Skipped = true;
            }

            foreach (var layer in layers) {
                layer.Clear();
            }

            requests.Clear();
            TileDownloadQueue.Update();
            layers.Clear();
            missing.Clear();
            tileRenderer.Clear();
        }

        internal void OnDisable()
        {
            tileRenderer.Clear();
        }

        internal void OnDestroy()
        {
            window?.Destroy();
            ClearLayers();
            TileCache.Clear();
        }
    }
}
