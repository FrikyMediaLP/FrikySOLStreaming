using System;
using KSP.IO;
using UnityEngine;

namespace FrikySOLStreaming
{
    internal class StreamingSettings
    {
        internal bool Enabled = true;
        internal bool NaipEnabled = true;
        internal bool EdgeBlending = true;
        internal bool ColorMatching = true;
        internal static bool DebugEnabled;

        // Radii are in tiles on either side of the nearest grid intersection.
        internal int GroundRadius = 2;
        internal int MaxRadius = 10;
        internal int AltitudeScaleKm = 6;
        internal int RadiusDropPerZoom = 1;
        internal int MinDistanceKm = 10;

        internal int RadiusLimit { get; private set; }

        internal void Load(int tileSize)
        {
            // Each layer needs a single texture with a one-pixel border on both sides.
            RadiusLimit = Math.Min(12, (SystemInfo.maxTextureSize - 2) / (2 * tileSize));

            try
            {
                var config = PluginConfiguration.CreateForType<StreamingSettings>();
                config.load();
                Enabled = config.GetValue(nameof(Enabled), Enabled);
                NaipEnabled = config.GetValue(nameof(NaipEnabled), config.GetValue("UsgsEnabled", NaipEnabled));
                EdgeBlending = config.GetValue(nameof(EdgeBlending), EdgeBlending);
                ColorMatching = config.GetValue(nameof(ColorMatching), ColorMatching);
                DebugEnabled = config.GetValue(nameof(DebugEnabled), false);
                GroundRadius = config.GetValue(nameof(GroundRadius), GroundRadius);
                MaxRadius = config.GetValue(nameof(MaxRadius), MaxRadius);
                AltitudeScaleKm = config.GetValue(nameof(AltitudeScaleKm), AltitudeScaleKm);
                RadiusDropPerZoom = config.GetValue(nameof(RadiusDropPerZoom), RadiusDropPerZoom);
                MinDistanceKm = config.GetValue(nameof(MinDistanceKm), MinDistanceKm);
            }
            catch (Exception error)
            {
                if (DebugEnabled) Debug.LogWarning($"[FrikySOLStreaming] Could not load settings. {error.Message}");
            }

            MaxRadius = Mathf.Clamp(MaxRadius, 1, RadiusLimit);
            GroundRadius = Mathf.Clamp(GroundRadius, 1, MaxRadius);
            AltitudeScaleKm = Mathf.Clamp(AltitudeScaleKm, 1, 30);
            RadiusDropPerZoom = Mathf.Clamp(RadiusDropPerZoom, 0, RadiusLimit);
            MinDistanceKm = Mathf.Clamp(MinDistanceKm, 1, 100);
        }

        internal void Save()
        {
            try
            {
                var config = PluginConfiguration.CreateForType<StreamingSettings>();
                config.SetValue(nameof(Enabled), Enabled);
                config.SetValue(nameof(NaipEnabled), NaipEnabled);
                config.SetValue(nameof(EdgeBlending), EdgeBlending);
                config.SetValue(nameof(ColorMatching), ColorMatching);
                config.SetValue(nameof(DebugEnabled), DebugEnabled);
                config.SetValue(nameof(GroundRadius), GroundRadius);
                config.SetValue(nameof(MaxRadius), MaxRadius);
                config.SetValue(nameof(AltitudeScaleKm), AltitudeScaleKm);
                config.SetValue(nameof(RadiusDropPerZoom), RadiusDropPerZoom);
                config.SetValue(nameof(MinDistanceKm), MinDistanceKm);
                config.save();
            }
            catch (Exception error)
            {
                if (DebugEnabled) Debug.LogWarning($"[FrikySOLStreaming] Could not save settings. {error.Message}");
            }
        }
    }
}
