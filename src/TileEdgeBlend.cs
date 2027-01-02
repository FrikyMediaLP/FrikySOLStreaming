using UnityEngine;
using UnityEngine.Rendering;

namespace FrikySOLStreaming
{
    internal class TileEdgeBlend
    {
        private readonly Material colorMatch;
        private readonly Material edges;
        private Vector4 parentUV;
        private RenderTexture display;

        internal TileEdgeBlend()
        {
            var sprite = Shader.Find("Sprites/Default");
            if (sprite != null && sprite.isSupported) {
                edges = new Material(sprite);
            }

            var shader = Shader.Find("Hidden/Internal-Colored");
            if (shader == null || !shader.isSupported) return;

            colorMatch = new Material(shader);
            colorMatch.SetInt("_SrcBlend", (int)BlendMode.DstColor);
            colorMatch.SetInt("_DstBlend", (int)BlendMode.SrcColor);
            colorMatch.SetInt("_Cull", (int)CullMode.Off);
            colorMatch.SetInt("_ZWrite", 0);
        }

        internal RenderTexture Apply(RenderTexture image, TileLayer layer, TileLayer reference, TileLayer parent)
        {
            bool matchColors = colorMatch != null && reference != null && reference.Count > 0 && layer.SamplesPerTile > 0;
            bool blendEdges = edges != null && parent != null && parent.Count > 0;
            if (!blendEdges && !matchColors)
            {
                ReleaseDisplay();
                return image;
            }

            // Move reuses the original pixels. A faded edge can become an interior tile again.
            if (display == null || !display.IsCreated() || display.width != image.width)
            {
                ReleaseDisplay();
                display = RenderTexture.GetTemporary(image.width, image.height, 0, RenderTextureFormat.ARGB32);
                display.wrapMode = TextureWrapMode.Clamp;
            }

            Graphics.CopyTexture(image, display);
            var previous = RenderTexture.active;
            RenderTexture.active = display;
            GL.PushMatrix();
            try
            {
                // Work in tile coordinates, accounting for the one-pixel transparent border.
                float border = (float)layer.Size / (image.width - 2);
                GL.LoadPixelMatrix(-border, layer.Size + border, -border, layer.Size + border);
                if (matchColors && colorMatch.SetPass(0)) {
                    TileColorMatch.Draw(layer, reference);
                }

                if (!blendEdges) return display;

                // Sample the same ground on the parent atlas, including its one-pixel border.
                float scale = (float)parent.World / layer.World;
                var offset = new Vector2(layer.Left * scale - parent.Left, layer.Bottom * scale - parent.Bottom);
                parentUV = parent.TextureTransform(offset);
                parentUV.x /= layer.World;
                parentUV.y /= layer.World;
                edges.mainTexture = parent.Material.mainTexture;
                if (!edges.SetPass(0)) return display;

                GL.Begin(GL.QUADS);
                for (int x = 0; x < layer.Size; x++) {
                    for (int y = 0; y < layer.Size; y++)
                    {
                        if (!layer.HasImage(x, y)) continue;

                        DrawCorner(layer, x, y, -1, -1);
                        DrawCorner(layer, x, y, -1, 1);
                        DrawCorner(layer, x, y, 1, -1);
                        DrawCorner(layer, x, y, 1, 1);
                    }
                }
                GL.End();
            }
            finally
            {
                GL.PopMatrix();
                RenderTexture.active = previous;
            }

            return display;
        }

        private void DrawCorner(TileLayer layer, int x, int y, int dx, int dy)
        {
            bool horizontal = layer.HasImage(x + dx, y);
            bool vertical = layer.HasImage(x, y + dy);
            if (horizontal && vertical && layer.HasImage(x + dx, y + dy)) return;

            // Fade the parent in toward exposed edges. Both images are lit together on the terrain.
            float cx = x + 0.5f;
            float cy = y + 0.5f;
            float edgeX = cx + dx * 0.5f;
            float edgeY = cy + dy * 0.5f;
            Vertex(cx, cy, 0f);
            Vertex(edgeX, cy, horizontal ? 0f : 1f);
            Vertex(edgeX, edgeY, 1f);
            Vertex(cx, edgeY, vertical ? 0f : 1f);
        }

        private void Vertex(float x, float y, float alpha)
        {
            GL.Color(new Color(1f, 1f, 1f, alpha));
            GL.TexCoord2(parentUV.z + x * parentUV.x, parentUV.w + y * parentUV.y);
            GL.Vertex3(x, y, 0f);
        }

        private void ReleaseDisplay()
        {
            if (display != null) RenderTexture.ReleaseTemporary(display);
            display = null;
        }

        internal void Clear()
        {
            ReleaseDisplay();
            Object.Destroy(colorMatch);
            Object.Destroy(edges);
        }
    }
}
