using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace FrikySOLStreaming
{
    internal static class TileDownloadQueue
    {
        private const int MaxDownloads = 4;
        private const int FailureLimit = 3;
        private static readonly Queue<TileRequest> Waiting = new Queue<TileRequest>();
        private static readonly Dictionary<string, float> ResumeAt = new Dictionary<string, float>();
        private static readonly Dictionary<string, int> Failures = new Dictionary<string, int>();
        private static int active;
        private static int activeNaip;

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

                if (request.Skipped)
                {
                    request.Download.SetResult(null);
                    continue;
                }

                bool naipBusy = request.Provider is MicrosoftNaipProvider && activeNaip >= MicrosoftNaipProvider.MaxRequests;
                if (active >= MaxDownloads || naipBusy || Time.realtimeSinceStartup < request.RetryAt || IsPaused(request.Provider))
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
            if (request.Provider is MicrosoftNaipProvider) activeNaip++;

            try
            {
                string url = request.Provider.GetTileUrl(request.Tile);
                var data = await Task.Run(() => TileDownload.Get(url));
                request.NotAvailable = data == null;
                request.Download.SetResult(request.FlightEnded ? null : data);
            }
            catch (Exception error)
            {
                if (!request.FlightEnded) Failed(request, error);
                request.Download.SetResult(null);
            }
            finally
            {
                active--;
                if (request.Provider is MicrosoftNaipProvider) {
                    activeNaip--;
                }
            }
        }

        internal static bool IsPaused(WebMercator provider)
        {
            return ResumeAt.TryGetValue(provider.Id, out float until) && Time.realtimeSinceStartup < until;
        }

        internal static void Succeeded(WebMercator provider)
        {
            Failures.Remove(provider.Id);
        }

        internal static void Failed(TileRequest request, Exception error)
        {
            var provider = request.Provider;
            var http = error as TileHttpException;
            if (http?.RetryAfter != null) {
                request.RetryAt = Time.realtimeSinceStartup + http.RetryAfter.Value;
            }

            // explicit rate limit by the provider
            if (http?.StatusCode == 429)
            {
                Pause(provider, http.RetryAfter ?? 30, error.Message);
                return;
            }

            if (IsPaused(provider)) return;

            Failures.TryGetValue(provider.Id, out int count);
            count++;
            if (count >= FailureLimit)
            {
                Pause(provider, 15, error.Message);
                return;
            }

            Failures[provider.Id] = count;
            if (StreamingSettings.DebugEnabled) Debug.LogWarning($"[FrikySOLStreaming] Could not download {request.Key}. {error.Message}");
        }

        private static void Pause(WebMercator provider, int seconds, string reason)
        {
            Failures.Remove(provider.Id);
            float until = Time.realtimeSinceStartup + seconds;
            if (ResumeAt.TryGetValue(provider.Id, out float current) && current >= until) return;

            ResumeAt[provider.Id] = until;
            if (StreamingSettings.DebugEnabled) Debug.LogWarning($"[FrikySOLStreaming] Pausing {provider.Id} downloads for {seconds} seconds. {reason}");
        }

        internal static void Clear()
        {
            ResumeAt.Clear();
            Failures.Clear();

            while (Waiting.Count > 0) {
                Waiting.Dequeue().Download.SetResult(null);
            }
        }
    }
}
