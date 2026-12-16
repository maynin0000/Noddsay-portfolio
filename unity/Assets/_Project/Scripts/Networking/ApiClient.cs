using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace Noddsay.Networking
{
    public sealed class ApiError
    {
        public string code, message, requestId;
        public FieldError[] details;
        public ErrorContext context;
    }
    public sealed class FieldError { public string field, reason; }
    public sealed class ErrorContext { public string roomId, raceId; public int[] missingBatchIndices; }
    public sealed class ApiException : Exception
    {
        public int StatusCode { get; }
        public ApiError Error { get; }
        public TimeSpan? RetryAfter { get; }
        public ApiException(int status, ApiError error, TimeSpan? retryAfter = null)
            : base(error?.code ?? "INVALID_API_RESPONSE") { StatusCode = status; Error = error; RetryAfter = retryAfter; }
    }

    // Pure C#: usable by Unity UI and by integration tests without a scene or MonoBehaviour.
    public sealed class ApiClient : IDisposable
    {
        private readonly HttpClient http;
        private readonly Uri baseUri;
        private const int MaxResponseBytes = 2 * 1024 * 1024;
        public static readonly JsonSerializerSettings JsonSettings = new JsonSerializerSettings
        {
            TypeNameHandling = TypeNameHandling.None, DateParseHandling = DateParseHandling.None,
            NullValueHandling = NullValueHandling.Include, Culture = System.Globalization.CultureInfo.InvariantCulture
        };
        public ApiClient(string baseUrl, HttpMessageHandler handler = null)
        {
            baseUri = new Uri(baseUrl.TrimEnd('/') + "/", UriKind.Absolute);
            if ((baseUri.Scheme != "https" && !(baseUri.Scheme == "http" && baseUri.IsLoopback))
                || !string.IsNullOrEmpty(baseUri.UserInfo) || !string.IsNullOrEmpty(baseUri.Query) || !string.IsNullOrEmpty(baseUri.Fragment))
                throw new ArgumentException("Use an HTTPS API URL (HTTP is allowed on loopback for development).");
            http = new HttpClient(handler ?? new HttpClientHandler { AllowAutoRedirect = false });
            http.Timeout = TimeSpan.FromSeconds(30);
        }
        public Task<T> SendAsync<T>(string method, string path, object body = null, string accessToken = null,
            string idempotencyKey = null, string raceToken = null, CancellationToken cancellation = default)
            => SendContentAsync<T>(method, path,
                body == null ? null : () => new StringContent(JsonConvert.SerializeObject(body, JsonSettings), Encoding.UTF8, "application/json"),
                accessToken, idempotencyKey, raceToken, cancellation);

        // Same as SendAsync with a caller-built body (e.g. multipart upload). content() is called once per request.
        public async Task<T> SendContentAsync<T>(string method, string path, Func<HttpContent> content, string accessToken = null,
            string idempotencyKey = null, string raceToken = null, CancellationToken cancellation = default)
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            deadline.CancelAfter(TimeSpan.FromSeconds(30));
            cancellation = deadline.Token;
            if (string.IsNullOrEmpty(path) || !path.StartsWith("/") || path.StartsWith("//")
                || path.Contains("..") || path.Contains("\\") || path.Contains("#")) throw new ArgumentException("Use an API-relative path.");
            using (var request = new HttpRequestMessage(new HttpMethod(method), new Uri(baseUri, path.Substring(1))))
            {
                request.Headers.Accept.ParseAdd("application/json");
                if (accessToken != null) request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
                if (idempotencyKey != null) request.Headers.Add("Idempotency-Key", Guid.Parse(idempotencyKey).ToString());
                if (raceToken != null) request.Headers.Add("X-Race-Token", raceToken);
                if (content != null) request.Content = content();
                using (var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellation).ConfigureAwait(false))
                {
                    if ((int)response.StatusCode == 204) return default;
                    using var stream = response.Content == null ? Stream.Null : await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
                    using var output = new MemoryStream();
                    var buffer = new byte[8192];
                    int read;
                    while ((read = await stream.ReadAsync(buffer, 0, buffer.Length, cancellation).ConfigureAwait(false)) > 0)
                    {
                        if (output.Length + read > MaxResponseBytes) throw new ApiException((int)response.StatusCode, new ApiError { code = "RESPONSE_TOO_LARGE" });
                        output.Write(buffer, 0, read);
                    }
                    string json = Encoding.UTF8.GetString(output.ToArray());
                    if (!response.IsSuccessStatusCode)
                    {
                        ApiError error = null;
                        try { error = JsonConvert.DeserializeObject<ApiError>(json, JsonSettings); } catch (JsonException) { }
                        if (string.IsNullOrEmpty(error?.code)) error = new ApiError { code = "HTTP_ERROR", message = "API request failed." };
                        if (response.Headers.TryGetValues("X-Request-Id", out var ids)) error.requestId = string.Join(",", ids);
                        var retry = response.Headers.RetryAfter;
                        TimeSpan? delay = retry?.Delta ?? (retry?.Date - DateTimeOffset.UtcNow);
                        if (delay < TimeSpan.Zero) delay = TimeSpan.Zero;
                        throw new ApiException((int)response.StatusCode, error, delay);
                    }
                    try
                    {
                        T value = JsonConvert.DeserializeObject<T>(json, JsonSettings);
                        if (value == null) throw new JsonException();
                        return value;
                    }
                    catch (JsonException) { throw new ApiException((int)response.StatusCode, new ApiError { code = "INVALID_API_RESPONSE" }); }
                }
            }
        }
        public static string Segment(string value) => Uri.EscapeDataString(value ?? throw new ArgumentNullException(nameof(value)));
        public void Dispose() => http.Dispose();
    }
}
