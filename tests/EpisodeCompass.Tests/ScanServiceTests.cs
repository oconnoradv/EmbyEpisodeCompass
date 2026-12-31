using System.Net;
using EpisodeCompass.Core;
using EpisodeCompass.Providers;
using EpisodeCompass.Server;
using Xunit;

namespace EpisodeCompass.Tests;

/// <summary>Scan, source selection and matching behaviour against fake Sonarr/TVmaze responses.</summary>
public class ScanServiceTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("episodecompass").FullName;
    private readonly FakeHttp sonarr = new();
    private readonly FakeHttp tvMaze = new();
    private readonly FakeLibrary library = new();
    private readonly SettingsStore settings;
    private readonly ResultStore results;
    private readonly ScanService service;

    public ScanServiceTests()
    {
        settings = new SettingsStore(Path.Combine(folder, "settings.json"), Path.Combine(folder, "secret.key"));
        results = new ResultStore(Path.Combine(folder, "results.json"));
        var client = new TvMazeClient(new HttpClient(tvMaze), TimeSpan.Zero, (_, _) => Task.CompletedTask);
        service = new ScanService(library, settings, results, client,
            s => new SonarrClient(s.SonarrUrl, s.SonarrApiKey, new HttpClient(sonarr)), () => DateTimeOffset.UtcNow, _ => { });
    }

    public void Dispose() => Directory.Delete(folder, true);

    private void UseSonarr() => settings.Write(new Settings { SonarrUrl = "http://sonarr.test/base", SonarrApiKey = "test-key" });

    private void TvMazeShow(int tvdb, string imdb = "tt0000001", string status = "Ended")
    {
        tvMaze.On("/lookup/shows?thetvdb=" + tvdb,
            $$$"""{"id":7,"url":"https://www.tvmaze.com/shows/7/x","status":"{{{status}}}","externals":{"thetvdb":{{{tvdb}}},"imdb":"{{{imdb}}}"}}""");
        tvMaze.On("/shows/7/episodes?specials=1",
            """
            [{"season":1,"number":1,"type":"regular","airdate":"2020-01-01","airstamp":"2020-01-01T12:00:00+00:00","name":"One"},
             {"season":1,"number":2,"type":"regular","airdate":"2020-01-08","airstamp":"2020-01-08T12:00:00+00:00","name":"Two"},
             {"season":1,"number":3,"type":"regular","airdate":"","airstamp":"2020-01-15T12:00:00+00:00","name":"TBA"}]
            """);
    }

    private async Task<SeriesResult> Scan(string itemId = null)
    {
        await service.TryStart(itemId, true, CancellationToken.None);
        return results.Find("1");
    }

    [Fact]
    public async Task OnlyCompletedFullScansRecordLastFullScan()
    {
        library.Add("1", "Show", "100", null, (1, 1));
        TvMazeShow(100);
        await Scan("1");
        Assert.Null(results.LastFullScan);
        await Scan();
        Assert.NotNull(results.LastFullScan);
        Assert.Equal(results.LastFullScan, new ResultStore(Path.Combine(folder, "results.json")).LastFullScan);
    }

    [Theory]
    [InlineData(1, false, 0)]
    [InlineData(7, false, 1)]
    [InlineData(1, true, 1)]
    public async Task UnfinishedFullScanIsResumedOnlyWhileRecentAndUnderTheSameSettings(int hoursAgo, bool specialsChanged, int lookups)
    {
        library.Add("1", "Show", "100", null, (1, 1));
        TvMazeShow(100);
        await Scan();
        results.Unfinished = new UnfinishedScan { Started = DateTimeOffset.UtcNow.AddHours(-hoursAgo), SonarrUrl = "" };
        if (specialsChanged) settings.Write(new Settings { IncludeSpecials = true });
        tvMaze.Requests.Clear();

        await Scan();

        Assert.Equal(lookups, tvMaze.Requests.Count(r => r.StartsWith("/lookup")));
        Assert.Equal(1, service.Status.Done);
        Assert.Null(results.Unfinished);
    }

    [Fact]
    public async Task CancelledFullScanStaysUnfinishedAcrossRestart()
    {
        library.Add("1", "Show", "100", null, (1, 1));
        using var cancelled = new CancellationTokenSource();
        library.OnGetSeries = cancelled.Cancel;
        await service.TryStart(null, false, cancelled.Token);

        Assert.Equal(JobState.Cancelled, service.Status.State);
        Assert.NotNull(new ResultStore(Path.Combine(folder, "results.json")).Unfinished);
    }

    [Fact]
    public async Task SeveralChangedSeriesAreScannedTogether()
    {
        library.Add("1", "Show", "100", null, (1, 1));
        library.Add("2", "Other", null, null);
        library.Add("3", "Untouched", null, null);
        TvMazeShow(100);

        await service.TryStartSeries(new[] { "1", "2" }, CancellationToken.None);

        Assert.Equal(new[] { "2", "1" }, results.All().Select(r => r.ItemId));
        Assert.Null(results.LastFullScan);
        Assert.Null(results.Unfinished);
    }

    [Fact]
    public async Task HandChosenTvMazeShowOverridesSonarrAndEmbyIds()
    {
        UseSonarr();
        sonarr.On("/base/api/v3/series", "[]");
        tvMaze.On("/shows/7", """{"id":7,"url":"https://www.tvmaze.com/shows/7/x","status":"Ended","externals":{}}""");
        tvMaze.On("/shows/7/episodes?specials=1",
            """[{"season":1,"number":1,"type":"regular","airdate":"2020-01-01","airstamp":"2020-01-01T12:00:00+00:00"}]""");
        // Neither Emby ID is looked up, and a show without external IDs still matches.
        library.Add("1", "Show", "100", null, (1, 1));
        var chosen = new TvMazeIds(Path.Combine(folder, "tvmaze-ids.json"));
        chosen.Set(new[] { "1" }, 7);
        var pinned = new ScanService(library, settings, results,
            new TvMazeClient(new HttpClient(tvMaze), TimeSpan.Zero, (_, _) => Task.CompletedTask),
            s => new SonarrClient(s.SonarrUrl, s.SonarrApiKey, new HttpClient(sonarr)), () => DateTimeOffset.UtcNow,
            _ => { }, chosen: new TvMazeIds(Path.Combine(folder, "tvmaze-ids.json")));

        await pinned.TryStart("1", true, CancellationToken.None);

        var result = results.Find("1");
        Assert.Equal(CompletionState.Complete, result.State);
        Assert.Equal("TVmaze", result.Source);
        Assert.DoesNotContain(tvMaze.Requests, r => r.StartsWith("/lookup"));

        chosen.Set(new[] { "1" }, null);
        Assert.Null(new TvMazeIds(Path.Combine(folder, "tvmaze-ids.json")).Find(new[] { "1" }));
    }

    [Fact]
    public async Task UsesTvMazeWithoutSonarrAndTreatsPlaceholderAirstampAsUnknown()
    {
        library.Add("1", "Show", "100", null, (1, 1));
        TvMazeShow(100);
        var result = await Scan();
        Assert.Equal("TVmaze", result.Source);
        Assert.Equal(1, result.Missing);
        Assert.Equal(1, result.UnknownDate);
        Assert.Empty(sonarr.Requests);
        Assert.Equal(JobState.Completed, service.Status.State);
    }

    [Fact]
    public async Task UsesSonarrWhenItHasTheSeries()
    {
        UseSonarr();
        library.Add("1", "Show", "100", null, (1, 1));
        sonarr.On("/base/api/v3/series",
            """[{"id":5,"tvdbId":100,"imdbId":"tt1","status":"continuing","titleSlug":"show","tvMazeId":42}]""");
        sonarr.On("/base/api/v3/episode?seriesId=5",
            """[{"seasonNumber":1,"episodeNumber":1,"airDateUtc":"2020-01-01T00:00:00Z"},{"seasonNumber":1,"episodeNumber":2,"airDateUtc":"2999-01-01T00:00:00Z"}]""");
        var result = await Scan();
        Assert.Equal("Sonarr", result.Source);
        Assert.Equal(("show", "https://www.tvmaze.com/shows/42"), (result.SonarrSlug, result.SourceUrl));
        Assert.Equal(CompletionState.UpToDate, result.State);
        Assert.Equal(1, result.Upcoming);
        Assert.Empty(tvMaze.Requests);
        Assert.All(sonarr.Keys, key => Assert.Equal("test-key", key));
    }

    [Fact]
    public async Task FallsBackToTvMazeOnlyForSeriesSonarrDoesNotHave()
    {
        UseSonarr();
        library.Add("1", "Show", "100", null, (1, 1), (1, 2));
        sonarr.On("/base/api/v3/series", "[]");
        TvMazeShow(100);
        Assert.Equal("TVmaze", (await Scan()).Source);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.Redirect)]
    public async Task SonarrFailureIsReportedAndPreviousResultKeptWithoutSwitchingSource(HttpStatusCode code)
    {
        library.Add("1", "Show", "100", null, (1, 1));
        TvMazeShow(100);
        await Scan();
        tvMaze.Requests.Clear();
        UseSonarr();
        sonarr.On("/base/api/v3/series", "nope", code);

        var result = await Scan();

        Assert.Equal(JobState.Failed, service.Status.State);
        Assert.Contains("Sonarr", service.Status.Message);
        Assert.Equal(1, service.Status.FailureCount);
        Assert.Empty(tvMaze.Requests);
        Assert.NotNull(result.Error);
        Assert.Equal(1, result.Missing);
        Assert.True(result.LastAttempt > result.LastSuccess);
        Assert.DoesNotContain("test-key", service.Status.Message + result.Error);
    }

    [Fact]
    public async Task ContradictingExternalIdsStayUnknown()
    {
        library.Add("1", "Show", "100", "tt9999999", (1, 1));
        TvMazeShow(100, imdb: "tt0000001");
        var result = await Scan();
        Assert.Equal(CompletionState.Unknown, result.State);
        Assert.Empty(result.Seasons);
        Assert.Contains("contradicts", result.Message);
    }

    [Fact]
    public async Task SeriesWithoutIdsIsNotMatchedByTitle()
    {
        library.Add("1", "Show", null, null, (1, 1));
        var result = await Scan();
        Assert.Equal(CompletionState.Unknown, result.State);
        Assert.Empty(tvMaze.Requests);
    }

    [Fact]
    public async Task RateLimitResponsesAreRetried()
    {
        library.Add("1", "Show", "100", null, (1, 1));
        TvMazeShow(100);
        tvMaze.Once("/lookup/shows?thetvdb=100", (HttpStatusCode)429);
        Assert.Equal("TVmaze", (await Scan()).Source);
        Assert.Equal(2, tvMaze.Requests.Count(r => r.StartsWith("/lookup")));
    }

    [Fact]
    public async Task ResultsSurviveRestartAndRemovedSeriesArePruned()
    {
        library.Add("1", "Show", "100", null, (1, 1));
        library.Add("2", "Gone", null, null);
        TvMazeShow(100);
        await Scan();
        library.Remove("2");
        await Scan();

        var reloaded = new ResultStore(Path.Combine(folder, "results.json"));
        Assert.Equal("1", Assert.Single(reloaded.All()).ItemId);
    }

    [Fact]
    public void CopiesOfOneShowAreMergedButContradictingOnesAreNot()
    {
        static LocalSeries Series(string id, string tvdb, string imdb) =>
            new() { ItemId = id, ItemIds = new List<string> { id }, Name = id, Ids = new ExternalIds(tvdb, imdb) };

        var merged = EmbyLibrary.Merge(new[] { Series("1", "5", null), Series("2", "5", "tt5"), Series("3", "6", "tt1"), Series("4", "6", "tt2") });

        Assert.Equal(3, merged.Count);
        Assert.Equal(new[] { "1", "2" }, merged.Single(s => s.ItemId == "1").ItemIds);
    }

    [Fact]
    public async Task ScanIsNeededAfterAChangeThatAffectsResultsUntilTheNextFullScan()
    {
        library.Add("1", "Show", "100", null, (1, 1));
        TvMazeShow(100);
        Assert.True(results.ScanNeeded(settings.Read()));
        await Scan();
        Assert.False(results.ScanNeeded(new Settings { ShowEndedBadge = true }));

        var changed = new Settings { IncludeSpecials = true };
        results.NoteSettingsChange(settings.Read(), changed);
        settings.Write(changed);
        Assert.True(results.ScanNeeded(changed));
        Assert.True(new ResultStore(Path.Combine(folder, "results.json")).ScanNeeded(changed));

        await Scan();
        Assert.False(results.ScanNeeded(changed));
    }

    [Fact]
    public async Task SuggestsIdsFromSonarrByFolderThenTvMazeByTitle()
    {
        using var sonarrClient = new SonarrClient("http://sonarr.test", "test-key", new HttpClient(sonarr));
        var client = new TvMazeClient(new HttpClient(tvMaze), TimeSpan.Zero, (_, _) => Task.CompletedTask);
        sonarr.On("/api/v3/series", """[{"id":5,"tvdbId":100,"title":"In Sonarr","year":2024,"path":"/tv/My Show (2024)"}]""");
        tvMaze.On("/search/shows?q=My%20Show",
            """
            [{"show":{"name":"Old","premiered":"1990-01-01","externals":{"thetvdb":7,"imdb":null}}},
             {"show":{"name":"No IDs","premiered":"2024-01-01","externals":{"thetvdb":null,"imdb":null}}},
             {"show":{"name":"New","premiered":"2024-02-02","externals":{"thetvdb":null,"imdb":"tt0000002"}}}]
            """);
        var local = new LocalSeries { Name = "My Show (2024)", Year = 2024, Folder = "my show (2024)" };

        var fromSonarr = Assert.Single(await IdSuggester.FindAsync(local, sonarrClient, client, CancellationToken.None));
        Assert.Equal(("Sonarr", 100), (fromSonarr.Source, fromSonarr.Tvdb));
        Assert.Empty(tvMaze.Requests);

        local.Folder = "Elsewhere";
        var fromTvMaze = Assert.Single(await IdSuggester.FindAsync(local, sonarrClient, client, CancellationToken.None));
        Assert.Equal(("TVmaze", "New", "tt0000002"), (fromTvMaze.Source, fromTvMaze.Title, fromTvMaze.Imdb));
    }

    [Fact]
    public async Task SuggestionsCarryPublicPostersAndOnlyOfferChanges()
    {
        using var sonarrClient = new SonarrClient("http://sonarr.test", "test-key", new HttpClient(sonarr));
        var client = new TvMazeClient(new HttpClient(tvMaze), TimeSpan.Zero, (_, _) => Task.CompletedTask);
        sonarr.On("/api/v3/series",
            """
            [{"id":5,"tvdbId":100,"title":"In Sonarr","path":"/tv/Show","images":[
              {"coverType":"banner","remoteUrl":"https://images.test/banner.jpg"},
              {"coverType":"poster","url":"/MediaCover/5/poster.jpg","remoteUrl":"https://images.test/poster.jpg"}]}]
            """);
        tvMaze.On("/search/shows?q=Show",
            """
            [{"show":{"name":"Right","externals":{"thetvdb":200,"imdb":null},"image":{"medium":"http://images.test/plain.jpg"}}},
             {"show":{"name":"Other","externals":{"thetvdb":300,"imdb":null},"image":null}}]
            """);
        var local = new LocalSeries { Name = "Show", Folder = "Show", Ids = new ExternalIds("999", "tt0000009") };

        var replace = Assert.Single(await IdSuggester.FindAsync(local, sonarrClient, client, CancellationToken.None));
        Assert.Equal("https://images.test/poster.jpg", replace.ImageUrl);
        // The old IMDb ID belonged to the wrong show, so it is not kept.
        Assert.Equal((100, (string)null), (replace.NewTvdb, replace.NewImdb));

        // A source that agrees with Emby's ID means there is nothing to change.
        local.Ids = new ExternalIds("100", null);
        Assert.Empty(await IdSuggester.FindAsync(local, sonarrClient, client, CancellationToken.None));
        local.Ids = new ExternalIds("200", null);
        Assert.Empty(await IdSuggester.FindAsync(local, null, client, CancellationToken.None));

        local.Ids = new ExternalIds(null, null);
        var found = await IdSuggester.FindAsync(local, null, client, CancellationToken.None);
        Assert.All(found, s => Assert.Null(s.ImageUrl));
        Assert.Equal(new int?[] { 200, 300 }, found.Select(s => s.NewTvdb));
    }

    [Theory]
    [InlineData("ftp://host")]
    [InlineData("http://user:pass@host")]
    [InlineData("http://host/?apikey=x")]
    [InlineData("sonarr:8989")]
    public void RejectsUnsafeSonarrUrls(string url) =>
        Assert.Throws<ProviderException>(() => SonarrClient.ParseUrl(url));

    private sealed class FakeLibrary : ILocalLibrary
    {
        private readonly List<(LocalSeries Series, List<LocalEpisode> Episodes)> items = new();

        public void Add(string id, string name, string tvdb, string imdb, params (int Season, int Number)[] episodes) =>
            items.Add((new LocalSeries { ItemId = id, ItemIds = new List<string> { id }, Name = name, Ids = new ExternalIds(tvdb, imdb) },
                episodes.Select(e => new LocalEpisode { Season = e.Season, Number = e.Number }).ToList()));

        public void Remove(string id) => items.RemoveAll(i => i.Series.ItemId == id);
        public Action OnGetSeries { get; set; }

        public IReadOnlyList<LocalSeries> GetSeries()
        {
            OnGetSeries?.Invoke();
            return items.Select(i => i.Series).ToList();
        }
        public IReadOnlyList<LocalEpisode> GetEpisodes(LocalSeries series) => items.Single(i => i.Series == series).Episodes;
        public void SetProviderIds(IReadOnlyCollection<string> itemIds, ExternalIds ids) { }
    }

    private sealed class FakeHttp : HttpMessageHandler
    {
        private readonly Dictionary<string, (HttpStatusCode Code, string Body)> routes = new();
        private readonly Dictionary<string, HttpStatusCode> once = new();

        public List<string> Requests { get; } = new();
        public List<string> Keys { get; } = new();

        public void On(string path, string body, HttpStatusCode code = HttpStatusCode.OK) => routes[path] = (code, body);
        public void Once(string path, HttpStatusCode code) => once[path] = code;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri.PathAndQuery;
            Requests.Add(path);
            if (request.Headers.TryGetValues("X-Api-Key", out var keys)) Keys.AddRange(keys);
            if (once.Remove(path, out var code)) return Task.FromResult(new HttpResponseMessage(code));
            return Task.FromResult(routes.TryGetValue(path, out var route)
                ? new HttpResponseMessage(route.Code) { Content = new StringContent(route.Body) }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }
}
