using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Noddsay.Networking
{
    // TcpListener reserves an ephemeral IPv4-loopback port without Windows HTTP.sys URL ACLs.
    internal sealed class GoogleLoopbackReceiver : IDisposable
    {
        private readonly TcpListener listener;
        private readonly int port;
        public string RedirectUri => "http://127.0.0.1:" + port + "/oauth2/callback/";
        public GoogleLoopbackReceiver()
        {
            listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start(4);
            port = ((IPEndPoint)listener.LocalEndpoint).Port;
        }

        public async Task<string> ReceiveAsync(string state, CancellationToken ct)
        {
            using var cancel = ct.Register(listener.Stop);
            try
            {
                while (true)
                {
                    ct.ThrowIfCancellationRequested();
                    using var connection = await listener.AcceptTcpClientAsync().ConfigureAwait(false);
                    using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    deadline.CancelAfter(TimeSpan.FromSeconds(3));
                    using var stream = connection.GetStream();
                    try
                    {
                        string header = await ReadHeader(stream, deadline.Token).ConfigureAwait(false);
                        var lines = header.Split(new[] { "\r\n" }, StringSplitOptions.None);
                        var request = lines[0].Split(' ');
                        bool hostValid = false; int hostCount = 0;
                        foreach (string line in lines)
                            if (line.StartsWith("Host:", StringComparison.OrdinalIgnoreCase))
                            { hostCount++; hostValid = line.Substring(5).Trim() == "127.0.0.1:" + port; }
                        if (request.Length != 3 || request[0] != "GET" || request[2] != "HTTP/1.1" || !hostValid || hostCount != 1
                            || !request[1].StartsWith("/oauth2/callback/?", StringComparison.Ordinal))
                        { await Respond(stream, false, deadline.Token).ConfigureAwait(false); continue; }
                        var values = ParseQuery(request[1].Substring(request[1].IndexOf('?') + 1));
                        if (!values.TryGetValue("state", out string received) || !Same(state, received))
                        { await Respond(stream, false, deadline.Token).ConfigureAwait(false); continue; }
                        bool denied = values.ContainsKey("error");
                        bool hasCode = values.TryGetValue("code", out string code) && !string.IsNullOrEmpty(code) && code.Length <= 4096;
                        if (denied == hasCode) { await Respond(stream, false, deadline.Token).ConfigureAwait(false); continue; }
                        await Respond(stream, true, deadline.Token).ConfigureAwait(false);
                        if (denied) throw new OperationCanceledException("Google login was declined.", ct);
                        return code;
                    }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested && deadline.IsCancellationRequested) { }
                    catch (IOException) { }
                    catch (FormatException) { }
                }
            }
            catch (SocketException) when (ct.IsCancellationRequested) { throw new OperationCanceledException(ct); }
            catch (ObjectDisposedException) when (ct.IsCancellationRequested) { throw new OperationCanceledException(ct); }
        }

        private static async Task<string> ReadHeader(NetworkStream stream, CancellationToken ct)
        {
            var data = new byte[8192]; int count = 0;
            while (count < data.Length)
            {
                int n = await stream.ReadAsync(data, count, 1, ct).ConfigureAwait(false);
                if (n == 0) throw new IOException("Incomplete callback.");
                count += n;
                if (count >= 4 && data[count - 4] == 13 && data[count - 3] == 10 && data[count - 2] == 13 && data[count - 1] == 10)
                    return Encoding.ASCII.GetString(data, 0, count);
            }
            throw new IOException("Callback too large.");
        }
        private static Dictionary<string, string> ParseQuery(string query)
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var part in query.Split('&'))
            {
                int at = part.IndexOf('=');
                if (at < 0) continue;
                string key = Uri.UnescapeDataString(part.Substring(0, at).Replace('+', ' '));
                string value = Uri.UnescapeDataString(part.Substring(at + 1).Replace('+', ' '));
                if (result.ContainsKey(key)) throw new FormatException("Duplicate callback parameter.");
                result.Add(key, value);
            }
            return result;
        }
        private static bool Same(string a, string b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            int difference = 0;
            for (int i = 0; i < a.Length; i++) difference |= a[i] ^ b[i];
            return difference == 0;
        }
        private static async Task Respond(NetworkStream stream, bool accepted, CancellationToken ct)
        {
            string body = accepted ? "<!doctype html><meta charset=utf-8><title>noddsay</title><p>Return to noddsay. You can close this window.</p>"
                : "Invalid login callback.";
            byte[] bytes = Encoding.UTF8.GetBytes("HTTP/1.1 " + (accepted ? "200 OK" : "400 Bad Request")
                + "\r\nContent-Type: text/html; charset=utf-8\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer"
                + "\r\nContent-Security-Policy: default-src 'none'\r\nConnection: close\r\nContent-Length: " + Encoding.UTF8.GetByteCount(body) + "\r\n\r\n" + body);
            await stream.WriteAsync(bytes, 0, bytes.Length, ct).ConfigureAwait(false);
        }
        public void Dispose() => listener.Stop();
    }
}
