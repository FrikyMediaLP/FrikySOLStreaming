using System.Threading.Tasks;
using UnityEngine;

namespace FrikySOLStreaming
{
    internal sealed class TileRequest
    {
        internal readonly WebMercator Provider;
        internal readonly (int Zoom, int X, int Y) Tile;
        internal readonly string Key;
        internal bool Skipped;
        internal bool FlightEnded;
        internal bool NotAvailable;
        internal float RetryAt;
        internal Task<Texture2D> Texture;
        internal TaskCompletionSource<byte[]> Download;

        internal TileRequest(WebMercator provider, (int Zoom, int X, int Y) tile)
        {
            Provider = provider;
            Tile = tile;
            Key = $"{provider.Id}/{tile.Zoom}/{tile.X}/{tile.Y}.{provider.FileExtension}";
        }
    }
}
