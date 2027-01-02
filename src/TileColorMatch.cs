using UnityEngine;

namespace FrikySOLStreaming
{
    internal static class TileColorMatch
    {
        // Keep only the average color of each patch. Roads and other fine details stay in the original image.
        internal static Color[] Sample(Texture2D texture, int size)
        {
            var colors = new Color[size * size];
            int width = texture.width / size;
            int step = Mathf.Clamp(width / 2, 1, 8);

            for (int y = step / 2; y < texture.height; y += step) {
                for (int x = step / 2; x < texture.width; x += step)
                {
                    var pixel = texture.GetPixel(x, y);
                    if (pixel.a < 0.5f) continue;

                    // Use alpha to count valid samples, excluding holes along the coast.
                    pixel.a = 1f;
                    colors[y / width * size + x / width] += pixel;
                }
            }

            for (int i = 0; i < colors.Length; i++) {
                if (colors[i].a > 0f) {
                    colors[i] /= colors[i].a;
                }
            }

            return colors;
        }

        internal static void Draw(TileLayer layer, TileLayer reference)
        {
            int n = layer.SamplesPerTile;
            int size = layer.Size * n;
            int offsetX = layer.Left * n - reference.Left * reference.SamplesPerTile;
            int offsetY = layer.Bottom * n - reference.Bottom * reference.SamplesPerTile;

            // Interpolate between sample centres across tile boundaries, including the outer half cells.
            for (int y = -1; y < size; y++)
            {
                GL.Begin(GL.TRIANGLE_STRIP);
                for (int x = -1; x <= size; x++)
                {
                    int column = Mathf.Clamp(x, 0, size - 1);
                    for (int row = y; row <= y + 1; row++)
                    {
                        int line = Mathf.Clamp(row, 0, size - 1);
                        var source = layer.Sample(column, line);
                        var target = reference.Sample(column + offsetX, line + offsetY);

                        // DstColor + SrcColor multiplies by twice the vertex color. Half alpha preserves coverage.
                        var gain = source.a == 0f || target.a == 0f ? Color.white : new Color(Gain(source.r, target.r), Gain(source.g, target.g), Gain(source.b, target.b));
                        GL.Color(gain * 0.5f);
                        GL.Vertex3((x + 0.5f) / n, (row + 0.5f) / n, 0f);
                    }
                }
                GL.End();
            }
        }

        private static float Gain(float source, float target)
        {
            // Limit corrections where clouds, shadows or different capture dates disagree.
            return Mathf.Clamp((target + 0.02f) / (source + 0.02f), 0.25f, 1.35f);
        }
    }
}
