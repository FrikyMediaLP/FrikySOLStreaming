using System;

namespace FrikySOLStreaming
{
    internal class EoxCloudlessProvider : WebMercator
    {
        public override string Id => "s2cloudless-2024_3857";
        public override int MaxZoom => 14;
        public override string FileExtension => "jpg";
        public override TimeSpan CacheDuration => TimeSpan.FromDays(100);

        public override string GetTileUrl((int Zoom, int X, int Y) tile)
        {
            // EOX WMTS addresses a tile by row (Y) before column (X).
            return $"https://tiles.maps.eox.at/wmts/1.0.0/{Id}/default/g/{tile.Zoom}/{tile.Y}/{tile.X}.{FileExtension}";
        }
    }
}
