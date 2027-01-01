using System;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace EpisodeCompass.Providers
{
    public enum ProviderFailure { Configuration, Authentication, Connectivity, RateLimited, BadResponse }

    /// <summary>A provider failure whose message is safe to show and log (no keys or response bodies).</summary>
    public sealed class ProviderException : Exception
    {
        public ProviderException(ProviderFailure failure, string provider, string message) : base(provider + ": " + message)
        {
            Failure = failure;
            Provider = provider;
        }

        public ProviderFailure Failure { get; }
        public string Provider { get; }
    }

    internal static class Http
    {
        public const int MaxResponseBytes = 50 * 1024 * 1024;

        public static HttpClient Create(bool followRedirects) => Configure(new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = followRedirects,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
            UseCookies = false
        }));

        public static HttpClient Configure(HttpClient client)
        {
            client.Timeout = TimeSpan.FromSeconds(30);
            client.MaxResponseContentBufferSize = MaxResponseBytes;
            client.DefaultRequestHeaders.UserAgent.ParseAdd("EpisodeCompass-Emby/0.1 (+https://github.com/oconnoradv/EmbyEpisodeCompass)");
            client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
            return client;
        }

        public static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpRequestMessage request,
            string provider, CancellationToken token)
        {
            try
            {
                return await client.SendAsync(request, HttpCompletionOption.ResponseContentRead, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            {
                throw new ProviderException(ProviderFailure.Connectivity, provider, "the request timed out.");
            }
            catch (HttpRequestException)
            {
                throw new ProviderException(ProviderFailure.Connectivity, provider, "could not connect to the server.");
            }
        }

        public static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response, string provider)
        {
            try
            {
                using (var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    return await JsonDocument.ParseAsync(stream).ConfigureAwait(false);
            }
            catch (JsonException)
            {
                throw new ProviderException(ProviderFailure.BadResponse, provider, "returned a response that is not valid JSON.");
            }
        }

        public static string Text(JsonElement element, string name) =>
            element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) &&
            value.ValueKind == JsonValueKind.String ? value.GetString() : null;

        /// <summary>Only https addresses without credentials are handed to the browser.</summary>
        public static string ImageUrl(string url) =>
            Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && uri.UserInfo.Length == 0
                ? uri.AbsoluteUri : null;

        public static int? Number(JsonElement element, string name) =>
            element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) &&
            value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : (int?)null;

        public static bool Flag(JsonElement element, string name) =>
            element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) &&
            value.ValueKind == JsonValueKind.True;

        public static DateTimeOffset? Time(JsonElement element, string name) =>
            DateTimeOffset.TryParse(Text(element, name), CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal, out var value) ? value : (DateTimeOffset?)null;

        public static DateTime? Date(JsonElement element, string name) =>
            DateTime.TryParseExact(Text(element, name), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var value) ? value : (DateTime?)null;
    }
}
