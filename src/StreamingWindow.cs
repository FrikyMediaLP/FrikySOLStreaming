using System;
using System.IO;
using KSP.UI.Screens;
using UnityEngine;

namespace FrikySOLStreaming
{
    internal class StreamingWindow
    {
        private readonly StreamingSettings settings;
        private ApplicationLauncherButton button;
        private Texture2D icon;
        private PopupDialog dialog;

        internal StreamingWindow(StreamingSettings settings)
        {
            this.settings = settings;
            GameEvents.onGUIApplicationLauncherReady.Add(AddButton);
            if (ApplicationLauncher.Ready) AddButton();
        }

        private void AddButton()
        {
            if (button != null || ApplicationLauncher.Instance == null) return;

            if (icon == null)
            {
                using (var stream = typeof(StreamingWindow).Assembly.GetManifestResourceStream("icon.png"))
                using (var reader = new BinaryReader(stream))
                {
                    icon = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    icon.LoadImage(reader.ReadBytes((int)stream.Length), true);
                }
            }

            button = ApplicationLauncher.Instance.AddModApplication(
                Show, Close, null, null, null, null,
                ApplicationLauncher.AppScenes.FLIGHT | ApplicationLauncher.AppScenes.MAPVIEW,
                icon
            );
        }

        private void ToggleStreaming()
        {
            settings.Enabled = !settings.Enabled;
            settings.Save();
        }

        private void ToggleDebug(bool enabled)
        {
            StreamingSettings.DebugEnabled = enabled;
            settings.Save();
        }

        private void Show()
        {
            if (dialog != null) return;

            // Only resize the layer textures once, when the player applies the changes.
            bool naip = settings.NaipEnabled;
            bool edgeBlending = settings.EdgeBlending;
            bool colorMatching = settings.ColorMatching;
            int ground = settings.GroundRadius;
            int max = settings.MaxRadius;
            int scale = settings.AltitudeScaleKm;
            int drop = settings.RadiusDropPerZoom;
            int distance = settings.MinDistanceKm;

            void Apply()
            {
                settings.NaipEnabled = naip;
                settings.EdgeBlending = edgeBlending;
                settings.ColorMatching = colorMatching;
                settings.GroundRadius = ground;
                settings.MaxRadius = max;
                settings.AltitudeScaleKm = scale;
                settings.RadiusDropPerZoom = drop;
                settings.MinDistanceKm = distance;
                settings.Save();
            }

            var content = new DialogGUIVerticalLayout(false, false, 6f, new RectOffset(8, 8, 4, 8), TextAnchor.UpperCenter,
                new DialogGUIHorizontalLayout(false, false,
                    new DialogGUILabel(() => settings.Enabled ? "Streaming is on" : "Streaming is off", 245f, 28f),
                    new DialogGUIButton(() => settings.Enabled ? "Disable streaming" : "Enable streaming", ToggleStreaming, 190f, 28f, false)),
                new DialogGUIHorizontalLayout(false, false,
                    new DialogGUIToggle(() => naip, "Microsoft NAIP", value => naip = value, 215f, 26f),
                    new DialogGUIToggle(() => StreamingSettings.DebugEnabled, "Debug", ToggleDebug, 215f, 26f)),
                new DialogGUIHorizontalLayout(false, false,
                    new DialogGUIToggle(() => edgeBlending, "Edge blending", value => edgeBlending = value, 215f, 26f),
                    new DialogGUIToggle(() => colorMatching, "Color matching", value => colorMatching = value, 215f, 26f)),
                Slider("Ground radius", "Radius in tiles at sea level and the minimum for every layer.",
                    1, settings.RadiusLimit, () => ground, value => { ground = value; max = Math.Max(max, ground); }, RadiusText),
                Slider("Maximum radius", "Limits the high-detail radius. Larger areas use more GPU memory.",
                    1, settings.RadiusLimit, () => max, value => { max = value; ground = Math.Min(ground, max); }, RadiusText),
                Slider("Altitude scale", "The radius grows by one tile at this altitude. Higher values slow growth.",
                    1, 30, () => scale, value => scale = value, value => value + " km"),
                Slider("Radius drop", "Reduces the radius per coarser zoom level. Zero keeps it constant.",
                    0, settings.RadiusLimit, () => drop, value => drop = value, value => value == 1 ? "1 tile" : value + " tiles"),
                Slider("Minimum distance", "Keeps imagery out to this distance when the horizon is closer.",
                    1, 100, () => distance, value => distance = value, value => value + " km"),
                new DialogGUIHorizontalLayout(false, false,
                    new DialogGUIButton("Cancel", Close, 150f, 28f, false),
                    new DialogGUIButton("Apply", Apply, 150f, 28f, false)));

            var window = new MultiOptionDialog("FrikySOLStreaming", "", "SOL Streaming", HighLogic.UISkin, 480f, content);
            dialog = PopupDialog.SpawnPopupDialog(window, false, HighLogic.UISkin, false, "");
            dialog.SetDraggable(true);
            dialog.OnDismiss += ResetButton;
        }

        private static string RadiusText(int radius) => $"{radius} ({2 * radius} x {2 * radius})";

        private static DialogGUIBase Slider(string name, string description, int min, int max, Func<int> get, Action<int> set, Func<int, string> format)
        {
            return new DialogGUIVerticalLayout(false, false, 0f, new RectOffset(), TextAnchor.UpperLeft,
                new DialogGUIHorizontalLayout(false, false,
                    new DialogGUILabel(name, 150f, 24f),
                    new DialogGUISlider(() => get(), min, max, true, 180f, 22f, value => set((int)value)),
                    new DialogGUILabel(() => format(get()), 100f, 24f)),
                new DialogGUILabel($"<color=#b5c9d6>{description}</color>", 440f, 24f));
        }

        private void ResetButton()
        {
            dialog = null;
            if (button != null) button.SetFalse(false);
        }

        private void Close()
        {
            if (dialog != null) dialog.Dismiss();
            ResetButton();
        }

        internal void Destroy()
        {
            GameEvents.onGUIApplicationLauncherReady.Remove(AddButton);
            Close();

            if (button != null && ApplicationLauncher.Instance != null) {
                ApplicationLauncher.Instance.RemoveModApplication(button);
            }

            if (icon != null) UnityEngine.Object.Destroy(icon);
        }
    }
}
