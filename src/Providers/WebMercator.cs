using System;

namespace FrikySOLStreaming
{
    internal abstract class WebMercator
    {
        // Invert the projection at the top edge of the square map (Y = pi).
        private static readonly double LatitudeLimit = Math.Atan(Math.Sinh(Math.PI)) * (180d / Math.PI);

        public abstract string Id { get; }
        public abstract int MaxZoom { get; }
        public abstract string FileExtension { get; }
        public virtual TimeSpan CacheDuration => TimeSpan.MaxValue;
        public virtual int TileSize => 256;
        public virtual double MinLatitude => -LatitudeLimit;
        public virtual double MaxLatitude => LatitudeLimit;

        public abstract string GetTileUrl((int Zoom, int X, int Y) tile);

        public virtual (int Zoom, int X, int Y)? GetTile(double latitude, double longitude)
        {
            if (double.IsNaN(latitude) || latitude < MinLatitude || latitude > MaxLatitude || double.IsNaN(longitude) || double.IsInfinity(longitude)) return null;

            int zoom = MaxZoom;
            var position = Project(latitude, longitude, zoom);
            int x = (int)Math.Floor(position.X);
            int y = (int)Math.Floor(position.Y);

            // Keep the exact north and south edges inside the first and last rows.
            y = Math.Max(0, Math.Min(y, (1 << zoom) - 1));

            return (zoom, x, y);
        }

        public virtual (double X, double Y) Project(double latitude, double longitude, int zoom)
        {
            int tilesPerSide = 1 << zoom;

            // X runs east from the date line. Wrap longitudes into one trip around Earth.
            double u = (longitude + 180d) / 360d;
            u -= Math.Floor(u);

            // Y runs south from the top of the map. Mercator stretches distances near the poles.
            double radians = latitude * Math.PI / 180d;
            double mercator = Math.Log(Math.Tan(radians) + 1d / Math.Cos(radians));
            double v = (1d - mercator / Math.PI) / 2d;

            return (u * tilesPerSide, v * tilesPerSide);
        }

        public virtual (double Latitude, double Longitude) GetTileCenter((int Zoom, int X, int Y) tile)
        {
            int tilesPerSide = 1 << tile.Zoom;
            double longitude = (tile.X + 0.5d) / tilesPerSide * 360d - 180d;
            double mercator = Math.PI * (1d - 2d * (tile.Y + 0.5d) / tilesPerSide);
            double latitude = Math.Atan(Math.Sinh(mercator)) * 180d / Math.PI;

            return (latitude, longitude);
        }
    }
}
