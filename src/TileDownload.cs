using System;
using System.ComponentModel;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;

namespace FrikySOLStreaming
{
    internal static class TileDownload
    {
        internal const int MaxBytes = 1024 * 1024;
        private const int TimeoutMs = 12000;
        private static readonly string UserAgent = "FrikySOLStreaming/" + typeof(TileDownload).Assembly.GetName().Version.ToString(3);

        internal static byte[] Get(string url)
        {
            // KSP's UnityTLS fails to connect to EOX on Windows. Use the OS certificate store there.
            if (Environment.OSVersion.Platform == PlatformID.Win32NT) return GetWindows(url);

            var request = WebRequest.CreateHttp(url);
            request.UserAgent = UserAgent;
            request.Timeout = TimeoutMs;
            request.ReadWriteTimeout = TimeoutMs;
            request.AllowAutoRedirect = false;
            try
            {
                using (var response = (HttpWebResponse)request.GetResponse())
                using (var stream = response.GetResponseStream())
                {
                    if (response.StatusCode != HttpStatusCode.OK) throw new IOException("HTTP " + (int)response.StatusCode);
                    return Read(stream.Read);
                }
            }
            catch (WebException error) when (error.Response is HttpWebResponse response)
            {
                using (response)
                {
                    int status = (int)response.StatusCode;
                    if (IsNotAvailable(status)) return null;
                    throw new TileHttpException(status, response.Headers[HttpResponseHeader.RetryAfter]);
                }
            }
        }

        private static bool IsNotAvailable(int status) => status == 404 || status == 410;

        private static byte[] Read(Func<byte[], int, int, int> read)
        {
            using (var data = new MemoryStream())
            {
                byte[] buffer = new byte[16384];
                int count;
                while ((count = read(buffer, 0, buffer.Length)) > 0)
                {
                    if (data.Length + count > MaxBytes) throw new InvalidDataException("Tile exceeds 1 MiB.");
                    data.Write(buffer, 0, count);
                }
                return data.ToArray();
            }
        }

        private const uint Secure = 0x00800000;
        private const uint NoRedirect = 0x00200000;
        private const uint NoCacheWrite = 0x04000000;
        private const uint NoCookies = 0x00080000;
        private const uint NoAuth = 0x00040000;
        private const uint NoUI = 0x00000200;
        private const uint StatusCode = 19 | 0x20000000;
        private const uint RetryAfter = 36;

        private static byte[] GetWindows(string url)
        {
            IntPtr session = InternetOpen(UserAgent, 0, null, null, 0);
            if (session == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());

            IntPtr request = IntPtr.Zero;
            try
            {
                int timeout = TimeoutMs;
                // WinINet options 2 and 6 set the connect and receive timeouts.
                if (!InternetSetOption(session, 2, ref timeout, sizeof(int)) ||
                    !InternetSetOption(session, 6, ref timeout, sizeof(int)))
                    throw new Win32Exception(Marshal.GetLastWin32Error());

                request = InternetOpenUrl(session, url, null, 0,
                    Secure | NoRedirect | NoCacheWrite | NoCookies | NoAuth | NoUI, IntPtr.Zero);
                if (request == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());

                int size = sizeof(int);
                if (!HttpQueryInfo(request, StatusCode, out int status, ref size, IntPtr.Zero))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                if (IsNotAvailable(status)) return null;
                if (status != 200)
                {
                    var header = new StringBuilder(64);
                    size = header.Capacity * sizeof(char);
                    bool found = HttpQueryInfo(request, RetryAfter, header, ref size, IntPtr.Zero);
                    throw new TileHttpException(status, found ? header.ToString() : null);
                }

                return Read((buffer, offset, length) =>
                {
                    if (!InternetReadFile(request, buffer, length, out int count))
                        throw new Win32Exception(Marshal.GetLastWin32Error());
                    return count;
                });
            }
            finally
            {
                if (request != IntPtr.Zero) InternetCloseHandle(request);
                InternetCloseHandle(session);
            }
        }

        [DllImport("wininet.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr InternetOpen(string agent, int access, string proxy, string bypass, int flags);

        [DllImport("wininet.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool InternetSetOption(IntPtr session, int option, ref int value, int size);

        [DllImport("wininet.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr InternetOpenUrl(IntPtr session, string url, string headers, int length, uint flags, IntPtr context);

        [DllImport("wininet.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool HttpQueryInfo(IntPtr request, uint query, out int value, ref int size, IntPtr index);

        [DllImport("wininet.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool HttpQueryInfo(IntPtr request, uint query, StringBuilder value, ref int size, IntPtr index);

        [DllImport("wininet.dll", SetLastError = true)]
        private static extern bool InternetReadFile(IntPtr request, [Out] byte[] buffer, int size, out int count);

        [DllImport("wininet.dll")]
        private static extern bool InternetCloseHandle(IntPtr handle);
    }
}
