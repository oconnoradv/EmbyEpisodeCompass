using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using EpisodeCompass.Core;

namespace EpisodeCompass.Providers
{
    /// <summary>TVmaze public API (CC BY-SA). Requests are spaced to stay under 20 calls per 10 seconds.</summary>
    public sealed class TvMazeClient
    {
        public const string ProviderName = "TVmaze";
        private const string Root = "https://api.tvmaze.com";
        private const int MaxAttempts = 3;
        private const int MaxCacheEntries = 2000;

        private readonly HttpClient client;
        private readonly TimeSpan spacing;
        private readonly Func<TimeSpan, CancellationToken, Task> delay;
        private readonly SemaphoreSlim gate = new SemaphoreSlim(1, 1);
        private readonly Dictionary<string, Tuple<DateTimeOffset, ExpectedSeries>> cache =
            new Dictionary<string, Tuple<DateTimeOffset, ExpectedSeries>>();
        private DateTimeOffset nextRequest = DateTimeOffset.MinValue;

        public TvMazeClient() : this(Http.Create(true), TimeSpan.FromMilliseconds(600), Task.Delay) { }

        internal TvMazeClient(HttpClient client, TimeSpan spacing, Func<TimeSpan, CancellationToken, Task> delay)
        {
            this.client = client;
            this.spacing = spacing;
            this.delay = delay;
        }

        public TimeSpan CacheLifetime { get; set; } = TimeSpan.FromHours(12);

        /// <summary>
        /// Returns null when TVmaze has no show for these identifiers. Throws <see cref="AmbiguousMatchException"/>
        /// when the show found contradicts one of them.
        /// </summary>
        public async Task<ExpectedSeries> GetAsync(ExternalIds ids, bool forceRefresh, CancellationToken token)
        {
            var key = ids.Tvdb + "|" + ids.Imdb;
            lock (cache)
                if (!forceRefresh && cache.TryGetValue(key, out var hit) && DateTimeOffset.UtcNow - hit.Item1 < CacheLifetime)
                    return hit.Item2;

            var show = ids.Tvdb.HasValue
                ? await GetJsonAsync("/lookup/shows?thetvdb=" + ids.Tvdb.Value, token).ConfigureAwait(false)
                : null;
            if (show == null && ids.Imdb != null)
                show = await GetJsonAsync("/lookup/shows?imdb=" + ids.Imdb, token).ConfigureAwait(false);
            if (show == null) return Store(key, null);

            using (show)
            {
                var root = show.RootElement;
                if (ids.Conflicts(Externals(root)))
                    throw new AmbiguousMatchException("The TVmaze record has a TVDB or IMDb ID that contradicts Emby's.");
                return Store(key, await ReadSeriesAsync(root, token).ConfigureAwait(false));
            }
        }

        /// <summary>
        /// The show an administrator chose by its TVmaze ID, so its TVDB and IMDb IDs are not compared.
        /// Returns null when TVmaze has no such show.
        /// </summary>
        public async Task<ExpectedSeries> GetByIdAsync(int id, bool forceRefresh, CancellationToken token)
        {
            var key = "id:" + id;
            lock (cache)
                if (!forceRefresh && cache.TryGetValue(key, out var hit) && DateTimeOffset.UtcNow - hit.Item1 < CacheLifetime)
                    return hit.Item2;

            using (var show = await GetJsonAsync("/shows/" + id, token).ConfigureAwait(false))
                return Store(key, show == null ? null : await ReadSeriesAsync(show.RootElement, token).ConfigureAwait(false));
        }

        /// <summary>Title, year and picture of one show, to check before choosing it; null when there is none.</summary>
        public async Task<SeriesSuggestion> ShowAsync(int id, CancellationToken token)
        {
            using (var show = await GetJsonAsync("/shows/" + id, token).ConfigureAwait(false))
                return show == null ? null : Suggestion(show.RootElement);
        }

        private async Task<ExpectedSeries> ReadSeriesAsync(JsonElement root, CancellationToken token)
        {
            var id = Http.Number(root, "id");
            if (!id.HasValue) throw Bad("returned a show without an ID.");
            var series = new ExpectedSeries
            {
                Source = ProviderName,
                SourceUrl = Http.Text(root, "url"),
                Status = MapStatus(Http.Text(root, "status"))
            };
            using (var episodes = await GetJsonAsync("/shows/" + id.Value + "/episodes?specials=1", token).ConfigureAwait(false))
            {
                if (episodes == null || episodes.RootElement.ValueKind != JsonValueKind.Array)
                    throw Bad("did not return an episode list.");
                foreach (var item in episodes.RootElement.EnumerateArray())
                {
                    var special = (Http.Text(item, "type") ?? "regular") != "regular";
                    var season = Http.Number(item, "season");
                    if (!season.HasValue) throw Bad("returned an episode without a season.");
                    var airDate = Http.Date(item, "airdate");
                    series.Episodes.Add(new ExpectedEpisode
                    {
                        Season = special ? 0 : season.Value,
                        Number = special ? null : Http.Number(item, "number"),
                        // TVmaze fills airstamp with a placeholder when the date is unknown.
                        AirTime = airDate.HasValue ? Http.Time(item, "airstamp") : null,
                        AirDate = airDate,
                        Title = Http.Text(item, "name"),
                        IsSpecial = special
                    });
                }
            }
            return series;
        }

        private static ExternalIds Externals(JsonElement show)
        {
            var externals = show.TryGetProperty("externals", out var e) ? e : default;
            return new ExternalIds(Http.Number(externals, "thetvdb")?.ToString(), Http.Text(externals, "imdb"));
        }

        private static SeriesSuggestion Suggestion(JsonElement show)
        {
            var ids = Externals(show);
            return new SeriesSuggestion
            {
                Source = ProviderName,
                Title = Http.Text(show, "name"),
                Year = Http.Date(show, "premiered")?.Year,
                Tvdb = ids.Tvdb,
                Imdb = ids.Imdb,
                SourceUrl = Http.Text(show, "url"),
                ImageUrl = Http.ImageUrl(show.TryGetProperty("image", out var image) ? Http.Text(image, "medium") : null)
            };
        }

        /// <summary>Title search, used only to suggest IDs to an administrator, never to match.</summary>
        public async Task<List<SeriesSuggestion>> SearchAsync(string title, CancellationToken token)
        {
            var found = new List<SeriesSuggestion>();
            using (var document = await GetJsonAsync("/search/shows?q=" + Uri.EscapeDataString(title), token).ConfigureAwait(false))
            {
                if (document == null || document.RootElement.ValueKind != JsonValueKind.Array)
                    throw Bad("did not return search results.");
                foreach (var item in document.RootElement.EnumerateArray())
                {
                    if (!item.TryGetProperty("show", out var show) || show.ValueKind != JsonValueKind.Object) continue;
                    if (Externals(show).Any) found.Add(Suggestion(show));
                }
            }
            return found;
        }

        private ExpectedSeries Store(string key, ExpectedSeries series)
        {
            lock (cache)
            {
                if (cache.Count >= MaxCacheEntries) cache.Clear();
                cache[key] = Tuple.Create(DateTimeOffset.UtcNow, series);
            }
            return series;
        }

        private static AiringStatus MapStatus(string status)
        {
            switch (status)
            {
                case "Running": return AiringStatus.Continuing;
                case "Ended": return AiringStatus.Ended;
                case "In Development": return AiringStatus.Upcoming;
                default: return AiringStatus.Unknown;
            }
        }

        private static ProviderException Bad(string message) =>
            new ProviderException(ProviderFailure.BadResponse, ProviderName, message);

        private async Task<JsonDocument> GetJsonAsync(string path, CancellationToken token)
        {
            await gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                for (var attempt = 1; ; attempt++)
                {
                    var wait = nextRequest - DateTimeOffset.UtcNow;
                    if (wait > TimeSpan.Zero) await delay(wait, token).ConfigureAwait(false);
                    nextRequest = DateTimeOffset.UtcNow + spacing;

                    using (var request = new HttpRequestMessage(HttpMethod.Get, Root + path))
                    using (var response = await Http.SendAsync(client, request, ProviderName, token).ConfigureAwait(false))
                    {
                        if (response.StatusCode == HttpStatusCode.NotFound) return null;
                        if ((int)response.StatusCode == 429)
                        {
                            if (attempt == MaxAttempts)
                                throw new ProviderException(ProviderFailure.RateLimited, ProviderName, "rate limit exceeded; try again later.");
                            var retry = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(5 * attempt);
                            await delay(retry > TimeSpan.FromSeconds(60) ? TimeSpan.FromSeconds(60) : retry, token).ConfigureAwait(false);
                            continue;
                        }
                        if (!response.IsSuccessStatusCode)
                            throw new ProviderException(ProviderFailure.Connectivity, ProviderName,
                                "request failed with HTTP " + (int)response.StatusCode + ".");
                        return await Http.ReadJsonAsync(response, ProviderName).ConfigureAwait(false);
                    }
                }
            }
            finally { gate.Release(); }
        }
    }

    public sealed class AmbiguousMatchException : Exception
    {
        public AmbiguousMatchException(string message) : base(message) { }
    }
}
