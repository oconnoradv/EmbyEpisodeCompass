using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using EpisodeCompass.Core;

namespace EpisodeCompass.Providers
{
    /// <summary>One Sonarr connection, used for a single scan. The series list is fetched once.</summary>
    public sealed class SonarrClient : IDisposable
    {
        public const string ProviderName = "Sonarr";

        private sealed class Record
        {
            public int Id;
            public ExternalIds Ids;
            public AiringStatus Status;
            public string Title;
            public int? Year;
            public string Folder;
            public string ImageUrl;
            public string Slug;
            public string TvMazeUrl;
        }

        private readonly HttpClient client;
        private readonly Uri root;
        private readonly string apiKey;
        private List<Record> series;

        public SonarrClient(string url, string apiKey) : this(url, apiKey, Http.Create(false)) { }

        internal SonarrClient(string url, string apiKey, HttpClient client)
        {
            root = ParseUrl(url);
            if (string.IsNullOrWhiteSpace(apiKey))
                throw Fail(ProviderFailure.Configuration, "an API key is required when a URL is configured.");
            this.apiKey = apiKey.Trim();
            this.client = client;
        }

        public void Dispose() => client.Dispose();

        public static Uri ParseUrl(string url)
        {
            if (!Uri.TryCreate(url?.Trim().TrimEnd('/') + "/", UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
                uri.UserInfo.Length > 0 || uri.Query.Length > 0 || uri.Fragment.Length > 0)
                throw new ProviderException(ProviderFailure.Configuration, ProviderName,
                    "the URL must be an http or https address without credentials, query or fragment.");
            return uri;
        }

        public async Task<string> TestAsync(CancellationToken token)
        {
            using (var status = await GetJsonAsync("api/v3/system/status", token).ConfigureAwait(false))
            {
                var version = Http.Text(status.RootElement, "version");
                if (version == null) throw Fail(ProviderFailure.BadResponse, "the address does not appear to be Sonarr v3 or later.");
                return version;
            }
        }

        public async Task LoadSeriesAsync(CancellationToken token)
        {
            if (series != null) return;
            using (var document = await GetJsonAsync("api/v3/series", token).ConfigureAwait(false))
            {
                if (document.RootElement.ValueKind != JsonValueKind.Array)
                    throw Fail(ProviderFailure.BadResponse, "did not return a series list.");
                var list = new List<Record>();
                foreach (var item in document.RootElement.EnumerateArray())
                {
                    var id = Http.Number(item, "id");
                    if (!id.HasValue) continue;
                    list.Add(new Record
                    {
                        Id = id.Value,
                        Ids = new ExternalIds(Http.Number(item, "tvdbId")?.ToString(), Http.Text(item, "imdbId")),
                        Status = MapStatus(Http.Text(item, "status")),
                        Title = Http.Text(item, "title"),
                        Year = Http.Number(item, "year") > 0 ? Http.Number(item, "year") : null,
                        Folder = FolderName(Http.Text(item, "path")),
                        ImageUrl = Poster(item),
                        Slug = Http.Text(item, "titleSlug"),
                        TvMazeUrl = Http.Number(item, "tvMazeId") > 0
                            ? "https://www.tvmaze.com/shows/" + Http.Number(item, "tvMazeId") : null
                    });
                }
                series = list;
            }
        }

        /// <summary>Series stored in a folder of this name. Sonarr and Emby may see different parent paths.</summary>
        public async Task<List<SeriesSuggestion>> FindByFolderAsync(string folder, CancellationToken token)
        {
            await LoadSeriesAsync(token).ConfigureAwait(false);
            if (string.IsNullOrEmpty(folder)) return new List<SeriesSuggestion>();
            return series.Where(s => s.Ids.Any && string.Equals(s.Folder, folder, StringComparison.OrdinalIgnoreCase))
                .Select(s => new SeriesSuggestion
                {
                    Source = ProviderName, Title = s.Title, Year = s.Year, Tvdb = s.Ids.Tvdb, Imdb = s.Ids.Imdb,
                    ImageUrl = s.ImageUrl, SourceUrl = s.TvMazeUrl, SonarrSlug = s.Slug
                }).ToList();
        }

        // The public remote address, never Sonarr's own cover URL, which would need the API key.
        private static string Poster(JsonElement series)
        {
            if (!series.TryGetProperty("images", out var images) || images.ValueKind != JsonValueKind.Array) return null;
            return images.EnumerateArray().Where(i => Http.Text(i, "coverType") == "poster")
                .Select(i => Http.ImageUrl(Http.Text(i, "remoteUrl"))).FirstOrDefault(u => u != null);
        }

        /// <summary>The last segment of a Windows or Unix path.</summary>
        internal static string FolderName(string path) =>
            path?.TrimEnd('/', '\\').Split('/', '\\').LastOrDefault();

        /// <summary>Returns null only when the series list was read successfully and does not contain the series.</summary>
        public async Task<ExpectedSeries> GetAsync(ExternalIds ids, CancellationToken token)
        {
            await LoadSeriesAsync(token).ConfigureAwait(false);
            var matches = series.Where(s => ids.Shares(s.Ids)).ToList();
            if (matches.Count == 0) return null;
            if (matches.Count > 1 || ids.Conflicts(matches[0].Ids))
                throw new AmbiguousMatchException("Sonarr's TVDB/IMDb IDs for this series are ambiguous or contradict Emby's.");

            var match = matches[0];
            var result = new ExpectedSeries
            {
                Source = ProviderName, Status = match.Status, SourceUrl = match.TvMazeUrl, SonarrSlug = match.Slug
            };
            using (var document = await GetJsonAsync("api/v3/episode?seriesId=" + match.Id, token).ConfigureAwait(false))
            {
                if (document.RootElement.ValueKind != JsonValueKind.Array)
                    throw Fail(ProviderFailure.BadResponse, "did not return an episode list.");
                foreach (var item in document.RootElement.EnumerateArray())
                {
                    var season = Http.Number(item, "seasonNumber");
                    if (!season.HasValue) throw Fail(ProviderFailure.BadResponse, "returned an episode without a season.");
                    var number = Http.Number(item, "episodeNumber");
                    result.Episodes.Add(new ExpectedEpisode
                    {
                        Season = season.Value,
                        Number = number > 0 ? number : null,
                        AirTime = Http.Time(item, "airDateUtc"),
                        AirDate = Http.Date(item, "airDate"),
                        Title = Http.Text(item, "title"),
                        IsSpecial = season.Value == 0
                    });
                }
            }
            return result;
        }

        private static AiringStatus MapStatus(string status)
        {
            switch (status)
            {
                case "continuing": return AiringStatus.Continuing;
                case "ended": return AiringStatus.Ended;
                case "upcoming": return AiringStatus.Upcoming;
                default: return AiringStatus.Unknown;
            }
        }

        private static ProviderException Fail(ProviderFailure failure, string message) =>
            new ProviderException(failure, ProviderName, message);

        private async Task<JsonDocument> GetJsonAsync(string path, CancellationToken token)
        {
            using (var request = new HttpRequestMessage(HttpMethod.Get, new Uri(root, path)))
            {
                if (!request.Headers.TryAddWithoutValidation("X-Api-Key", apiKey))
                    throw Fail(ProviderFailure.Configuration, "the API key contains invalid characters.");
                using (var response = await Http.SendAsync(client, request, ProviderName, token).ConfigureAwait(false))
                {
                    if (response.StatusCode == HttpStatusCode.Unauthorized || response.StatusCode == HttpStatusCode.Forbidden)
                        throw Fail(ProviderFailure.Authentication, "the API key was rejected.");
                    var code = (int)response.StatusCode;
                    if (code >= 300 && code < 400)
                        throw Fail(ProviderFailure.Configuration, "the server redirected; enter the final URL, including any URL base.");
                    if (!response.IsSuccessStatusCode)
                        throw Fail(ProviderFailure.Connectivity, "request failed with HTTP " + code + ".");
                    return await Http.ReadJsonAsync(response, ProviderName).ConfigureAwait(false);
                }
            }
        }
    }
}
