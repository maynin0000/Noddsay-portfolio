using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Noddsay.Networking.Dtos;
namespace Noddsay.Networking.Services
{
    public sealed class ReleaseApi
    {
        private readonly ApiClient api;
        public ReleaseApi(ApiClient api) { this.api = api; }
        public async Task<ClientRelease> LatestAsync(string platform, string architecture, CancellationToken ct = default)
        {
            var release = await api.SendAsync<ClientRelease>("GET", "/client-releases/latest?platform=" + Uri.EscapeDataString(platform) + "&architecture=" + Uri.EscapeDataString(architecture), cancellation: ct).ConfigureAwait(false);
            if (release == null || !Uri.TryCreate(release.downloadUrl, UriKind.Absolute, out var url) || url.Scheme != "https" || !string.IsNullOrEmpty(url.UserInfo) || !string.IsNullOrEmpty(url.Fragment)
                || release.sizeBytes <= 0 || release.sha256 == null || !System.Text.RegularExpressions.Regex.IsMatch(release.sha256, "\\A[0-9a-f]{64}\\z"))
                throw new ApiException(200, new ApiError { code = "INVALID_API_RESPONSE" });
            return release;
        }
        // Use on a worker thread after a separate download. This does not install or execute files.
        public static bool VerifyFile(string path, ClientRelease release)
        {
            using var file = File.OpenRead(path);
            if (file.Length != release.sizeBytes) return false;
            using var sha = SHA256.Create();
            string actual = BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "").ToLowerInvariant();
            return string.Equals(actual, release.sha256, StringComparison.Ordinal);
        }
    }
}
