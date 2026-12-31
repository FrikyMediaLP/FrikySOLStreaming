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
        private readonly WebMercator provider = new EoxCloudlessProvider();
        private readonly TileRenderer tileRenderer = new TileRenderer();
        private readonly List<TileLayer> layers = new List<TileLayer>();
        private readonly List<TileRequest> requests = new List<TileRequest>();
        private readonly List<(double Priority, (int Zoom, int X, int Y) Tile)> missing = new List<(double, (int, int, int))>();
        private double horizon;

        internal void Start()
        {
            settings.Load(provider.TileSize);
            window = new StreamingWindow(settings);
            if (StreamingSettings.DebugEnabled) Debug.Log("[FrikySOLStreaming] Flight plugin loaded.");
        }

        internal void Update()
        {
            var vessel = FlightGlobals.ready && FlightGlobals.fetch != null ? FlightGlobals.ActiveVessel : null;
            if (!settings.Enabled || vessel == null || vessel.orbitDriver == null || vessel.orbit == null || vessel.mainBody?.bodyName != "Earth" || vessel.mainBody.pqsController == null || !vessel.mainBody.pqsController.isActive || MapView.MapIsEnabled || !provider.GetTile(vessel.latitude, vessel.longitude).HasValue)
            {
                if (layers.Count > 0) ClearLayers();
                return;
            }

            var position = provider.Project(vessel.latitude, vessel.longitude, 0);
            double u = position.X;
            double v = 1d - position.Y;
            if (UpdateLayers(vessel, u, v)) {
                SelectTiles(u, v);
            }

            LoadTiles();
            TileDownloadQueue.Update();
        }

        private bool UpdateLayers(Vessel vessel, double u, double v)
        {
            double altitude = Math.Max(0d, vessel.altitude);
            double radius = vessel.mainBody.Radius;
            horizon = Math.Max(settings.MinDistanceKm * 1000d / radius, Math.Acos(radius / (radius + altitude)));

            // Mercator stretches distances toward the poles. Use the far side of the visible area.
            double latitude = Math.Min(Math.Abs(vessel.latitude) * Math.PI / 180d + horizon, provider.MaxLatitude * Math.PI / 180d);
            double extent = horizon / (2d * Math.PI * Math.Cos(latitude));
            int detailRadius = Math.Min(settings.MaxRadius, settings.GroundRadius + (int)Math.Sqrt(altitude / (settings.AltitudeScaleKm * 1000d)));
            int count = 0;
            bool changed = false;

            for (int zoom = provider.MaxZoom; zoom >= 0; zoom--)
            {
                if (count == layers.Count) {
                    layers.Add(new TileLayer(zoom, provider.TileSize));
                }

                var layer = layers[count];
                layer.SetDebug(StreamingSettings.DebugEnabled);
                int range = Math.Max(settings.GroundRadius, detailRadius - count * settings.RadiusDropPerZoom);
                changed |= layer.Move(u, v, range);
                count++;

                // Allow half a tile for the offset between the vessel and the grid centre.
                if (layer.Size == layer.World || range - 0.5d >= extent * layer.World) break;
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
                int level = provider.MaxZoom - request.Tile.Zoom;
                if (level < layers.Count && layers[level].Contains(request.Tile)) continue;

                request.Wanted = false;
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
                        int level = provider.MaxZoom - layer.Zoom;
                        double priority = (dx * dx + dy * dy) * Math.Min(1 + level, 3);
                        if (column == Math.Floor(centerX) && row == Math.Floor(centerY)) {
                            priority = level == 0 ? -2d : -1d;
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
            bool paused = TileDownloadQueue.IsPaused(provider);
            for (int i = requests.Count - 1; i >= 0; i--)
            {
                var request = requests[i];
                if (!request.Texture.IsCompleted)
                {
                    // Keep looking for disk hits during a provider outage.
                    if (request.RetryAt <= Time.realtimeSinceStartup && !(paused && request.Download != null)) active++;
                    continue;
                }

                requests.RemoveAt(i);
                var texture = request.Texture.Result;
                if (texture != null) {
                    layers[provider.MaxZoom - request.Tile.Zoom].Paint(request.Tile, texture);
                }
            }

            while (active < MaxRequests && missing.Count > 0)
            {
                var tile = missing[missing.Count - 1].Tile;
                missing.RemoveAt(missing.Count - 1);
                requests.Add(TileCache.Request(provider, tile));
                active++;
            }
        }

        internal void LateUpdate()
        {
            if (!settings.Enabled || layers.Count == 0 || MapView.MapIsEnabled) return;

            var vessel = FlightGlobals.fetch?.activeVessel;
            if (vessel?.mainBody?.bodyName != "Earth") return;

            tileRenderer.Draw(vessel, provider, layers, horizon);
        }

        private void ClearLayers()
        {
            foreach (var request in requests) {
                request.Wanted = false;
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

        internal void OnDestroy()
        {
            window?.Destroy();
            ClearLayers();
            TileCache.Clear();
        }
    }
}
