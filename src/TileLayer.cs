using System;
using UnityEngine;

namespace FrikySOLStreaming
{
    // One square of imagery at a single zoom. Its rows run north, unlike the provider's Y.
    internal class TileLayer
    {
        private enum TileState { Pending, NotAvailable, Partial, Opaque }

        private struct Cell
        {
            internal TileState State;
            internal Color[] Samples;
        }

        internal readonly int Zoom;
        internal readonly int World;
        internal readonly Material Material;
        internal readonly int SamplesPerTile;
        internal int Left { get; private set; }
        internal int Bottom { get; private set; }
        internal int Size { get; private set; }
        internal int Count { get; private set; }

        private readonly int tileSize;
        private readonly TileEdgeBlend blend;
        private readonly Material twilight;
        private RenderTexture image;
        private Cell[,] tiles;
        private bool tinted;
        private bool displayDirty;
        private int revision;
        private int referenceRevision;
        private (int Zoom, int Revision) parentVersion;

        internal TileLayer(int zoom, int tileSize, int referenceZoom)
        {
            Zoom = zoom;
            World = 1 << zoom;
            this.tileSize = tileSize;

            Material = new Material(Shader.Find("Legacy Shaders/Transparent/Cutout/Diffuse"));

            // Tile edge blend
            SamplesPerTile = zoom < referenceZoom ? 0 : 32 >> (zoom - referenceZoom);
            if (zoom > referenceZoom) {
                blend = new TileEdgeBlend();
            }
            if (blend != null) Material.SetFloat("_Cutoff", 0.99f);

            Material.renderQueue = 2450 + zoom;

            // The daylight cutout shader only supports fully opaque or discarded pixels.
            var shader = Shader.Find("Legacy Shaders/Transparent/Diffuse");
            if (shader != null && shader.isSupported) {
                twilight = new Material(shader);
                twilight.renderQueue = 3000 + zoom;
            }
        }

        internal Material GetMaterial(float opacity, MaterialPropertyBlock properties)
        {
            if (opacity >= 1f || twilight == null) return Material;

            var color = Material.color;
            color.a = opacity;
            properties.SetColor("_Color", color);
            properties.SetTexture("_MainTex", Material.mainTexture);
            return twilight;
        }

        internal void SetDebug(bool enabled)
        {
            if (tinted == enabled) return;

            tinted = enabled;
            displayDirty = true;

            // Spread neighbouring zoom levels around the color wheel.
            Material.color = enabled ? Color.HSVToRGB(Mathf.Repeat(Zoom * 0.38f, 1f), 0.7f, 1f) : Color.white;
        }

        internal bool Move(double u, double v, int radius)
        {
            int size = Math.Min(World, 2 * radius);
            int left = (int)Math.Floor(u * World + 0.5d) - size / 2;
            int bottom = Mathf.Clamp((int)Math.Floor(v * World + 0.5d) - size / 2, 0, World - size);
            bool valid = image != null && image.IsCreated();
            if (valid && left == Left && bottom == Bottom && size == Size) return false;

            // Transparent outer pixels keep the shader from stretching the last tile.
            int pixels = size * tileSize + 2;
            var next = RenderTexture.GetTemporary(pixels, pixels, 0, RenderTextureFormat.ARGB32);
            next.wrapMode = TextureWrapMode.Clamp;
            var previous = RenderTexture.active;
            RenderTexture.active = next;
            GL.Clear(false, true, Color.clear);
            RenderTexture.active = previous;

            var retained = new Cell[size, size];
            Count = 0;
            if (valid)
            {
                int dx = Left - left;
                if (dx > World / 2) dx -= World;
                if (dx < -World / 2) dx += World;
                int dy = Bottom - bottom;
                int x = Math.Max(0, -dx);
                int y = Math.Max(0, -dy);
                int width = Math.Min(Size, size - dx) - x;
                int height = Math.Min(Size, size - dy) - y;

                if (width > 0 && height > 0)
                {
                    Graphics.CopyTexture(image, 0, 0, 1 + x * tileSize, 1 + y * tileSize, width * tileSize, height * tileSize, next, 0, 0, 1 + (x + dx) * tileSize, 1 + (y + dy) * tileSize);

                    for (int i = x; i < x + width; i++) {
                        for (int j = y; j < y + height; j++)
                        {
                            retained[i + dx, j + dy] = tiles[i, j];

                            if (HasImage(i, j)) {
                                Count++;
                            }
                        }
                    }
                }
            }

            if (image != null) RenderTexture.ReleaseTemporary(image);

            Left = left;
            Bottom = bottom;
            Size = size;
            tiles = retained;
            image = next;
            Material.mainTexture = image;
            revision++;
            displayDirty = true;

            return true;
        }

        internal bool Ready(int x, int y) => tiles[x, y].State != TileState.Pending;

        internal bool HasImage(int x, int y)
        {
            if (x < 0 || y < 0 || x >= Size || y >= Size) return false;
            var state = tiles[x, y].State;
            return state == TileState.Opaque || state == TileState.Partial;
        }

        internal Color Sample(int x, int y)
        {
            int n = SamplesPerTile;
            if (x < 0 || y < 0 || x >= Size * n || y >= Size * n) return Color.clear;

            var samples = tiles[x / n, y / n].Samples;
            return samples == null ? Color.clear : samples[y % n * n + x % n];
        }

        internal void UpdateDisplay(TileLayer reference, TileLayer parent)
        {
            if (blend == null || Count == 0) return;

            if (tinted) reference = null;
            int colors = reference?.revision ?? -1;
            var edges = (parent?.Zoom ?? -1, parent?.revision ?? -1);
            if (!displayDirty && referenceRevision == colors && parentVersion == edges) return;

            Material.mainTexture = blend.Apply(image, this, reference, parent);
            referenceRevision = colors;
            parentVersion = edges;
            revision++;
            displayDirty = false;
        }

        internal bool Covers(Vector2 min, Vector2 max)
        {
            // Bilinear filtering can bring a transparent neighbour into the last tile
            if (blend != null)
            {
                var border = Vector2.one * (0.5f / tileSize);
                min -= border;
                max += border;
            }

            if (min.x < 0 || min.y < 0 || max.x > Size || max.y > Size) return false;

            for (int x = (int)min.x; x < max.x; x++)
            {
                for (int y = (int)min.y; y < max.y; y++)
                {
                    if (tiles[x, y].State != TileState.Opaque) return false;
                }
            }

            return true;
        }

        internal Vector4 TextureTransform(Vector2 offset)
        {
            float scale = (float)tileSize / image.width;
            float border = 1f / image.width;
            return new Vector4(World * scale, World * scale, offset.x * scale + border, offset.y * scale + border);
        }

        internal bool Contains((int Zoom, int X, int Y) tile)
        {
            int x = (tile.X - Left + World) % World;
            int y = World - 1 - tile.Y - Bottom;
            return x < Size && y >= 0 && y < Size;
        }

        internal void Paint((int Zoom, int X, int Y) tile, Texture2D texture)
        {
            int x = (tile.X - Left + World) % World;
            int y = World - 1 - tile.Y - Bottom;
            if (Ready(x, y)) return;

            if (texture == null)
            {
                tiles[x, y].State = TileState.NotAvailable;
                return;
            }

            var previous = RenderTexture.active;
            var temp = RenderTexture.GetTemporary(tileSize, tileSize, 0, RenderTextureFormat.ARGB32);
            try
            {
                Graphics.Blit(texture, temp);
                Graphics.CopyTexture(temp, 0, 0, 0, 0, tileSize, tileSize, image, 0, 0, 1 + x * tileSize, 1 + y * tileSize);
                tiles[x, y].State = texture.format == TextureFormat.RGB24 ? TileState.Opaque : TileState.Partial;
                if (SamplesPerTile > 0) {
                    tiles[x, y].Samples = TileColorMatch.Sample(texture, SamplesPerTile);
                }
                Count++;
                revision++;
                displayDirty = true;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(temp);
            }
        }

        internal void Clear()
        {
            blend?.Clear();
            if (image != null) RenderTexture.ReleaseTemporary(image);
            UnityEngine.Object.Destroy(twilight);
            UnityEngine.Object.Destroy(Material);
        }
    }
}
