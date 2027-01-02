using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;

namespace FrikySOLStreaming
{
    internal static class TileCache
    {
        private const int MaxTextures = 128;
        private static readonly Dictionary<string, Texture2D> Textures = new Dictionary<string, Texture2D>();
        private static readonly LinkedList<string> Order = new LinkedList<string>();
        private static readonly Dictionary<string, TileRequest> Pending = new Dictionary<string, TileRequest>();
        private static int lastDecodeFrame = -1;

        internal static TileRequest Request(WebMercator provider, (int Zoom, int X, int Y) tile)
        {
            var request = new TileRequest(provider, tile);
            if (Textures.TryGetValue(request.Key, out var cached))
            {
                Order.Remove(request.Key);
                Order.AddLast(request.Key);

                if (StreamingSettings.DebugEnabled) Debug.Log($"[FrikySOLStreaming] Memory hit {request.Key}");

                request.Texture = Task.FromResult(cached);
                return request;
            }

            if (Pending.TryGetValue(request.Key, out var pending))
            {
                pending.Skipped = false;
                return pending;
            }

            Pending.Add(request.Key, request);
            request.Texture = LoadAsync(request);

            return request;
        }

        private static async Task<Texture2D> LoadAsync(TileRequest request)
        {
            try
            {
                string path = Path.Combine(KSPUtil.ApplicationRootPath, "GameData", "FrikySOLStreaming", "PluginData", "TileCache", request.Key);
                Texture2D texture = null;
                float retryDelay = 2f;

                while (!request.Skipped && !request.FlightEnded)
                {
                    try
                    {
                        texture = await LoadTextureAsync(request, path);
                        if (texture != null || request.NotAvailable) break;
                    }
                    catch (Exception error)
                    {
                        if (StreamingSettings.DebugEnabled) Debug.LogWarning($"[FrikySOLStreaming] Could not load {request.Key}. {error.Message}");
                    }

                    request.RetryAt = Math.Max(request.RetryAt, Time.realtimeSinceStartup + retryDelay);
                    retryDelay = Math.Min(30f, retryDelay * 2f);
                }

                if (texture == null) return null;

                if (request.FlightEnded)
                {
                    UnityEngine.Object.Destroy(texture);
                    return null;
                }

                if (Order.Count >= MaxTextures)
                {
                    string oldest = Order.First.Value;
                    Order.RemoveFirst();
                    UnityEngine.Object.Destroy(Textures[oldest]);
                    Textures.Remove(oldest);
                }

                Textures.Add(request.Key, texture);
                Order.AddLast(request.Key);

                return texture;
            }
            finally
            {
                if (!request.FlightEnded) Pending.Remove(request.Key);
            }
        }

        private static async Task<Texture2D> LoadTextureAsync(TileRequest request, string path)
        {
            string key = request.Key;
            var provider = request.Provider;
            byte[] fallback = null;

            if (request.RetryAt == 0f)
            {
                var file = await Task.Run(() => ReadFile(path, provider.CacheDuration));
                if (file.Expired && !TileDownloadQueue.IsPaused(provider))
                {
                    fallback = file.Data;
                }
                else
                {
                    var cached = await DecodeAsync(request, file.Data);
                    if (cached != null)
                    {
                        if (StreamingSettings.DebugEnabled) Debug.Log($"[FrikySOLStreaming] Disk hit {key}");
                        return cached;
                    }
                }
            }

            if (request.Skipped || request.FlightEnded) return null;

            byte[] data = await TileDownloadQueue.Enqueue(request);
            if (request.FlightEnded) return null;

            var texture = await DecodeAsync(request, data);
            if (request.FlightEnded) return null;

            if (texture != null || request.NotAvailable) {
                TileDownloadQueue.Succeeded(provider);
            }
            else if (data != null) {
                TileDownloadQueue.Failed(request, new InvalidDataException("Invalid tile image or dimensions."));
            }

            if (texture == null) return request.Skipped ? null : await DecodeAsync(request, fallback);

            if (StreamingSettings.DebugEnabled) Debug.Log($"[FrikySOLStreaming] Downloaded {key}");

            try
            {
                await Task.Run(() => SaveFile(path, data));
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                if (StreamingSettings.DebugEnabled) Debug.LogWarning($"[FrikySOLStreaming] Could not cache {key}. {error.Message}");
            }

            return texture;
        }

        private static async Task<Texture2D> DecodeAsync(TileRequest request, byte[] data)
        {
            if (data == null || data.Length == 0) return null;

            while (!request.FlightEnded && lastDecodeFrame == Time.frameCount) {
                await Task.Yield();
            }

            if (request.FlightEnded) return null;

            lastDecodeFrame = Time.frameCount;

            int size = request.Provider.TileSize;
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (texture.LoadImage(data, false) && texture.width == size && texture.height == size) return texture;

            UnityEngine.Object.Destroy(texture);

            return null;
        }

        private static (byte[] Data, bool Expired) ReadFile(string path, TimeSpan cacheDuration)
        {
            try
            {
                var file = new FileInfo(path);
                if (!file.Exists || file.Length > TileDownload.MaxBytes) return default;

                return (File.ReadAllBytes(path), DateTime.UtcNow - file.LastWriteTimeUtc > cacheDuration);
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                return default;
            }
        }

        private static void SaveFile(string path, byte[] data)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));

            string temp = path + ".tmp";
            File.WriteAllBytes(temp, data);

            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }

        internal static void Clear()
        {
            foreach (var request in Pending.Values) {
                request.FlightEnded = true;
            }

            Pending.Clear();
            TileDownloadQueue.Clear();

            foreach (var texture in Textures.Values)
            {
                UnityEngine.Object.Destroy(texture);
            }

            Textures.Clear();
            Order.Clear();
        }
    }
}
