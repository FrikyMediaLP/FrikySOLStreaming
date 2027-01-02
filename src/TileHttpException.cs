using System;
using System.Globalization;
using System.IO;

namespace FrikySOLStreaming
{
    internal sealed class TileHttpException : IOException
    {
        internal readonly int StatusCode;
        internal readonly int? RetryAfter;

        internal TileHttpException(int statusCode, string retryAfter) : base("HTTP " + statusCode)
        {
            StatusCode = statusCode;
            if (string.IsNullOrWhiteSpace(retryAfter)) return;

            // convert timestamp to seconds
            if (int.TryParse(retryAfter.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int seconds)) {
                RetryAfter = seconds;
            }
            else if (DateTimeOffset.TryParse(retryAfter, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date)) {
                double delay = Math.Ceiling((date - DateTimeOffset.UtcNow).TotalSeconds);
                RetryAfter = (int)Math.Min(int.MaxValue, Math.Max(0, delay));
            }
        }
    }
}
