using System;

namespace FrikySOLStreaming
{
    internal class MicrosoftNaipProvider : WebMercator
    {
        internal const int MaxRequests = 2;
        private const string Tiles = "https://planetarycomputer.microsoft.com/api/data/v1/mosaic/collections/naip/tiles/WebMercatorQuad";
        private static readonly string HighResolution = Uri.EscapeDataString("{\"gsd\":{\"lte\":0.31}}");

        public override string Id => "microsoft-naip";
        public override int MaxZoom => 19;
        public override string FileExtension => "jpgpng";

        public override TimeSpan CacheDuration => TimeSpan.FromDays(30);

        public bool InRange(double latitude, double longitude)
        {
            // Approximate coverage of the contiguous US
            return latitude >= 24.48 && latitude <= 49.58 && longitude >= -124.84 && longitude <= -66.85;
        }

        public override string GetTileUrl((int Zoom, int X, int Y) tile)
        {
            // Mosaic the newest surveys first. Let the server choose JPEG or PNG for partial coverage
            string url = $"{Tiles}/{tile.Zoom}/{tile.X}/{tile.Y}" + "?api-version=2026-04-15&assets=image&bidx=1&bidx=2&bidx=3&sortby=-datetime";

            // Only request native 30 cm imagery at the finest level => ground surface detail < 0.31
            return tile.Zoom == MaxZoom ? url + "&query=" + HighResolution : url;
        }
    }
}
