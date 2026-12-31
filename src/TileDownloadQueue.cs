using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace FrikySOLStreaming
{
    internal static class TileDownloadQueue
    {
        private const int MaxDownloads = 4;
        private static readonly Queue<TileRequest> Waiting = new Queue<TileRequest>();
        private static readonly Dictionary<string, float> ResumeAt = new Dictionary<string, float>();
        private static int active;

        internal static Task<byte[]> Enqueue(TileRequest request)
        {
            request.Download = new TaskCompletionSource<byte[]>();
            Waiting.Enqueue(request);

            return request.Download.Task;
        }

        internal static void Update()
        {
            for (int i = Waiting.Count; i > 0; i--)
            {
                var request = Waiting.Dequeue();

                if (!request.Wanted)
                {
                    request.Download.SetResult(null);
                    continue;
                }

                if (active >= MaxDownloads || Time.realtimeSinceStartup < request.RetryAt || IsPaused(request.Provider))
                {
                    Waiting.Enqueue(request);
                    continue;
                }

                Download(request);
            }
        }

        private static async void Download(TileRequest request)
        {
            active++;

            try
            {
                string url = request.Provider.GetTileUrl(request.Tile);
                var data = await Task.Run(() => TileDownload.Get(url));
                request.Download.SetResult(request.FlightEnded ? null : data);
            }
            catch (Exception error)
            {
                if (!request.FlightEnded) Pause(request.Provider, error.Message);
                request.Download.SetResult(null);
            }
            finally
            {
                active--;
            }
        }

        internal static bool IsPaused(WebMercator provider)
        {
            return ResumeAt.TryGetValue(provider.Id, out float until) && Time.realtimeSinceStartup < until;
        }

        internal static void Pause(WebMercator provider, string reason)
        {
            if (IsPaused(provider)) return;

            ResumeAt[provider.Id] = Time.realtimeSinceStartup + 60f;
            if (StreamingSettings.DebugEnabled) Debug.LogWarning($"[FrikySOLStreaming] Pausing {provider.Id} downloads for 60 seconds. {reason}");
        }

        internal static void Clear()
        {
            ResumeAt.Clear();

            while (Waiting.Count > 0) {
                Waiting.Dequeue().Download.SetResult(null);
            }
        }
    }
}
