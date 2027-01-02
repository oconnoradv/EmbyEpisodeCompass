using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EpisodeCompass.Badges;
using EpisodeCompass.Core;
using EpisodeCompass.Providers;
using MediaBrowser.Common;
using MediaBrowser.Controller.Net;
using MediaBrowser.Model.Services;
using MediaBrowser.Model.Tasks;

namespace EpisodeCompass.Server
{
    [Route("/EpisodeCompass/Settings", "GET")]
    public class GetSettings : IReturn<SettingsDto> { }

    [Route("/EpisodeCompass/Settings", "POST")]
    public class UpdateSettings : IReturn<SettingsDto>
    {
        public string SonarrUrl { get; set; }
        /// <summary>Blank keeps the saved key.</summary>
        public string SonarrApiKey { get; set; }
        public bool ClearSonarrApiKey { get; set; }
        public bool IncludeSpecials { get; set; }
        public bool ShowMissingBadges { get; set; }
        public bool ShowUpcomingBadges { get; set; }
        public bool SeriesBadgeCurrentSeasonOnly { get; set; }
        public bool ShowContinuingBadge { get; set; }
        public bool ShowEndedBadge { get; set; }
        /// <summary>A bundled badge language code; null keeps the saved one.</summary>
        public string BadgeLanguage { get; set; }
        /// <summary>The four words of a language without built-in lettering, drawn by the browser; by kind.</summary>
        public Dictionary<string, WordBitmap> BadgeWords { get; set; }
        /// <summary>Enabled episode sources in order (Emby, Sonarr, TvMaze); null keeps the saved order.</summary>
        public List<string> SourceOrder { get; set; }
        public bool NotifyFullScans { get; set; }
        public bool NotifySeriesScans { get; set; }
    }

    [Route("/EpisodeCompass/SeriesSource", "POST")]
    public class SetSeriesSource : IReturn<MessageDto>
    {
        public string SeriesId { get; set; }
        /// <summary>Emby, Sonarr or TvMaze; null follows the source order again.</summary>
        public string Source { get; set; }
    }

    [Route("/EpisodeCompass/BadgeWord", "POST")]
    public class SetBadgeWord : IReturn<MessageDto>
    {
        /// <summary>missing, upcoming, continuing or ended.</summary>
        public string Kind { get; set; }
        /// <summary>Null clears the override, so the bundled word is used again.</summary>
        public WordBitmap Word { get; set; }
    }

    [Route("/EpisodeCompass/BadgePreview", "POST")]
    public class GetBadgePreview : IReturn<PreviewDto>
    {
        public string BadgeLanguage { get; set; }
        /// <summary>Words drawn for a language without built-in lettering; null uses the saved ones.</summary>
        public Dictionary<string, WordBitmap> BadgeWords { get; set; }
        /// <summary>Overrides to show instead of the saved ones, by kind.</summary>
        public Dictionary<string, WordBitmap> Overrides { get; set; }
        /// <summary>Saved overrides to leave out, by kind.</summary>
        public List<string> Cleared { get; set; }
    }

    public class PreviewDto
    {
        public bool Success { get; set; }
        public string Message { get; set; }
        /// <summary>A PNG data URL.</summary>
        public string Image { get; set; }
        /// <summary>The language the preview is drawn in; English when the chosen one has no drawn words.</summary>
        public string Language { get; set; }
    }

    public class BadgeLanguageDto
    {
        public string Code { get; set; }
        public bool Reviewed { get; set; }
        public bool RightToLeft { get; set; }
        public bool BuiltIn { get; set; }
        public Dictionary<string, string> Words { get; set; }
    }

    [Route("/EpisodeCompass/Badge", "POST")]
    public class SetBadge : IReturn<MessageDto>
    {
        public string SeriesId { get; set; }
        /// <summary>Null for the series poster.</summary>
        public int? Season { get; set; }
        public bool Show { get; set; }
    }

    [Route("/EpisodeCompass/Suggestions/{SeriesId}", "GET")]
    public class GetSuggestions : IReturn<SuggestionsDto>
    {
        public string SeriesId { get; set; }
    }

    public class SuggestionsDto
    {
        public bool Success { get; set; }
        public string Message { get; set; }
        public List<SeriesSuggestion> Items { get; set; }
        public int? CurrentTvdb { get; set; }
        public string CurrentImdb { get; set; }
    }

    [Route("/EpisodeCompass/ApplyId", "POST")]
    public class ApplyId : IReturn<MessageDto>
    {
        public string SeriesId { get; set; }
        public int? Tvdb { get; set; }
        public string Imdb { get; set; }
    }

    [Route("/EpisodeCompass/TvMaze/{Id}", "GET")]
    public class GetTvMazeShow : IReturn<SuggestionsDto>
    {
        public int Id { get; set; }
    }

    [Route("/EpisodeCompass/TvMazeId", "POST")]
    public class SetTvMazeId : IReturn<MessageDto>
    {
        public string SeriesId { get; set; }
        /// <summary>Null removes the choice.</summary>
        public int? TvMazeId { get; set; }
    }

    [Route("/EpisodeCompass/SettingsLock", "POST")]
    public class SetSettingsLock : IReturn<LockDto>
    {
        public bool Locked { get; set; }
    }

    [Route("/EpisodeCompass/Ignore", "POST")]
    public class SetIgnored : IReturn<MessageDto>
    {
        public string SeriesId { get; set; }
        public bool Ignored { get; set; }
    }

    [Route("/EpisodeCompass/AcceptGaps", "POST")]
    public class SetAcceptedGaps : IReturn<MessageDto>
    {
        public string SeriesId { get; set; }
        /// <summary>True to accept the listed missing episodes; false to stop accepting them.</summary>
        public bool Accept { get; set; }
        /// <summary>Episode keys from the series result; null with Accept false removes every accepted gap.</summary>
        public List<string> Keys { get; set; }
    }

    [Route("/EpisodeCompass/EpisodeList", "POST")]
    public class SetEpisodeList : IReturn<MessageDto>
    {
        public string SeriesId { get; set; }
        /// <summary>A TVmaze alternate list ID, 0 for the aired order, or null to choose automatically.</summary>
        public int? ListId { get; set; }
    }

    public class LockDto
    {
        public bool Locked { get; set; }
    }

    [Route("/EpisodeCompass/TestSonarr", "POST")]
    public class TestSonarr : IReturn<MessageDto>
    {
        public string SonarrUrl { get; set; }
        public string SonarrApiKey { get; set; }
    }

    [Route("/EpisodeCompass/Status", "GET")]
    public class GetStatus : IReturn<StatusDto> { }

    [Route("/EpisodeCompass/Scan", "POST")]
    public class StartScan : IReturn<MessageDto> { }

    [Route("/EpisodeCompass/Scan/{SeriesId}", "POST")]
    public class StartSeriesScan : IReturn<MessageDto>
    {
        public string SeriesId { get; set; }
    }

    [Route("/EpisodeCompass/Cancel", "POST")]
    public class CancelScan : IReturn<MessageDto> { }

    [Route("/EpisodeCompass/IssueDraft", "POST")]
    public class CreateIssueDraft : IReturn<IssueDraft>
    {
        public bool Enhancement { get; set; }
        public string Description { get; set; }
    }

    public class SettingsDto
    {
        public string SonarrUrl { get; set; }
        public bool HasSonarrApiKey { get; set; }
        public bool IncludeSpecials { get; set; }
        public bool ShowMissingBadges { get; set; }
        public bool ShowUpcomingBadges { get; set; }
        public bool SeriesBadgeCurrentSeasonOnly { get; set; }
        public bool ShowContinuingBadge { get; set; }
        public bool ShowEndedBadge { get; set; }
        /// <summary>The saved badge language; null until an administrator saves one.</summary>
        public string BadgeLanguage { get; set; }
        /// <summary>The language badges are drawn in now.</summary>
        public string DrawnLanguage { get; set; }
        public List<BadgeLanguageDto> BadgeLanguages { get; set; }
        /// <summary>Override words by kind, with the text each shows.</summary>
        public Dictionary<string, string> BadgeOverrides { get; set; }
        /// <summary>Saved overrides that are unusable, so the bundled word is drawn.</summary>
        public List<string> InvalidOverrides { get; set; }
        /// <summary>Why the chosen badge language was not applied; null when it was.</summary>
        public string BadgeNote { get; set; }
        /// <summary>Enabled episode sources in the order they are tried.</summary>
        public List<string> SourceOrder { get; set; }
        /// <summary>The order used until an administrator changes it.</summary>
        public List<string> DefaultSourceOrder { get; set; }
        public bool NotifyFullScans { get; set; }
        public bool NotifySeriesScans { get; set; }
        public bool ScanNeeded { get; set; }
        public string Version { get; set; }
        public int ReviewedRevision { get; set; }
        public int CurrentRevision { get; set; }
        public bool Locked { get; set; }
    }

    public class MessageDto
    {
        public bool Success { get; set; }
        public string Message { get; set; }
    }

    public class StatusDto
    {
        public ScanStatus Scan { get; set; }
        public List<SeriesResult> Series { get; set; }
        public bool SettingsLocked { get; set; }
        public DateTimeOffset? LastFullScan { get; set; }
        /// <summary>Why no scheduled scan will run; null when the task has a trigger.</summary>
        public string ScheduleProblem { get; set; }
        /// <summary>No full scan yet, or a setting that changes results was saved since the last one.</summary>
        public bool ScanNeeded { get; set; }
        /// <summary>Posters with badges turned off: a series ID, or "seriesId:season".</summary>
        public List<string> HiddenBadges { get; set; }
        /// <summary>TVmaze shows chosen by hand, by series ID.</summary>
        public Dictionary<string, int> TvMazeIds { get; set; }
        /// <summary>Series left out of scans and badges, by series ID.</summary>
        public List<string> Ignored { get; set; }
        /// <summary>Pinned episode lists by series ID; 0 is the aired order.</summary>
        public Dictionary<string, int> EpisodeLists { get; set; }
        /// <summary>Series set to one episode source, by series ID.</summary>
        public Dictionary<string, string> SeriesSources { get; set; }
    }

    [Authenticated(Roles = "Admin")]
    public class ApiService : IService
    {
        internal static readonly string PluginVersion =
            ((System.Reflection.AssemblyInformationalVersionAttribute)Attribute.GetCustomAttribute(typeof(ApiService).Assembly,
                typeof(System.Reflection.AssemblyInformationalVersionAttribute)))?.InformationalVersion
            ?? typeof(ApiService).Assembly.GetName().Version.ToString(3);
        private static Plugin Plugin => Plugin.Instance ?? throw new InvalidOperationException("EpisodeCompass is not loaded.");

        private readonly ITaskManager tasks;

        private readonly IApplicationHost host;

        public ApiService(ITaskManager tasks, IApplicationHost host)
        {
            this.tasks = tasks;
            this.host = host;
        }

        public object Post(CreateIssueDraft request)
        {
            var options = ReadSavedOrDefault();
            var secrets = new List<string> { options.SonarrApiKey, options.SonarrUrl };
            if (Uri.TryCreate(options.SonarrUrl, UriKind.Absolute, out var sonarr)) secrets.Add(sonarr.Host);

            var scan = Plugin.Scans.Status;
            var all = Plugin.Library.GetSeries();
            var names = all.Select(s => s.Name).Where(n => n != null && n.Length > 2).ToList();
            string CleanEvent(string text) => Redactor.Clean(Redactor.Clean(text, secrets), names, "[series]");

            var details = new List<string>
            {
                "EpisodeCompass " + PluginVersion,
                "Emby Server " + host.ApplicationVersion + " (" + Environment.OSVersion.Platform + ")"
            };
            if (!request.Enhancement)
            {
                var found = all.Select(s => Plugin.Results.Find(s.ItemId)).Where(r => r != null).ToList();
                details.Add("Source: " + ScanService.DescribeSources(options) +
                    "; specials " + (options.IncludeSpecials ? "included" : "excluded"));
                details.Add("Series: " + all.Count + " in Emby, " + found.Count + " scanned (" +
                    string.Join(", ", found.GroupBy(r => r.State).Select(g => g.Key + " " + g.Count())) + ")");
                details.Add("Last scan: " + scan.State + ", " + scan.Done + " of " + scan.Total + ", " + scan.FailureCount +
                    " failed" + (scan.Message == null ? "" : ". " + CleanEvent(scan.Message)));
                var problem = ScheduleProblem();
                if (problem != null) details.Add("Schedule: " + problem);
            }

            var log = Plugin.Diagnostics.Read().Select(CleanEvent).ToList();
            var description = Redactor.Clean((request.Description ?? "").Trim(), secrets);
            if (description.Length > 3000) description = description.Substring(0, 3000);
            return IssueDraftBuilder.Build(request.Enhancement, description, details, log);
        }

        public object Get(GetSettings request) => ToDto(Plugin.Settings.Read());

        public object Post(UpdateSettings request)
        {
            var saved = ReadSavedOrDefault();
            var url = (request.SonarrUrl ?? "").Trim();
            if (url.Length > 0) SonarrClient.ParseUrl(url);
            string badgeNote = null;
            var language = saved.BadgeLanguage;
            var requested = Badges.BadgeLanguages.Find(request.BadgeLanguage);
            if (request.BadgeLanguage != null && requested == null)
                badgeNote = "That badge language is not available; the previous badge language was kept.";
            else if (requested != null && (Badges.BadgeLanguages.IsBuiltIn(requested.Code) ||
                (request.BadgeWords == null && Plugin.BadgeWords.RenderedLanguage == requested.Code)))
                language = requested.Code;
            else if (requested != null && request.BadgeWords == null)
                badgeNote = "The badge words for that language were not drawn, so the previous badge words were kept.";
            var order = saved.SourceOrder;
            if (request.SourceOrder != null)
            {
                order = ParseSources(request.SourceOrder);
                if (order.Count == 0) throw new ArgumentException("Turn on at least one episode source.");
                // The default is stored as no choice, so a later change of default reaches installs that never changed it.
                if (order.SequenceEqual(Settings.DefaultSources)) order = null;
            }
            var updated = new Settings
            {
                SonarrUrl = url,
                SonarrApiKey = request.ClearSonarrApiKey ? "" : ResolveKey(saved, url, request.SonarrApiKey),
                IncludeSpecials = request.IncludeSpecials,
                ShowMissingBadges = request.ShowMissingBadges,
                ShowUpcomingBadges = request.ShowUpcomingBadges,
                SeriesBadgeCurrentSeasonOnly = request.SeriesBadgeCurrentSeasonOnly,
                ShowContinuingBadge = request.ShowContinuingBadge,
                ShowEndedBadge = request.ShowEndedBadge,
                BadgeLanguage = language,
                SourceOrder = order,
                NotifyFullScans = request.NotifyFullScans,
                NotifySeriesScans = request.NotifySeriesScans,
                ReviewedRevision = Settings.CurrentRevision
            };
            Plugin.SettingsLock.Save(ScanRunning, () =>
            {
                if (requested != null && request.BadgeWords != null && !Badges.BadgeLanguages.IsBuiltIn(requested.Code))
                {
                    var words = request.BadgeWords.Where(p => p.Value != null).ToDictionary(p => p.Key, p => new WordBitmap
                    {
                        Text = p.Value.Text, Width = p.Value.Width, Pixels = p.Value.Pixels, RightToLeft = requested.RightToLeft
                    });
                    try
                    {
                        Plugin.BadgeWords.SetRendered(requested.Code, words);
                        updated.BadgeLanguage = requested.Code;
                    }
                    catch (ArgumentException error)
                    {
                        badgeNote = "The badge words were not saved, so the previous ones are still used. " + error.Message;
                    }
                }
                Plugin.Settings.Write(updated);
                Plugin.Results.NoteSettingsChange(saved, updated);
            });
            var dto = ToDto(Plugin.Settings.Read());
            dto.BadgeNote = badgeNote;
            return dto;
        }

        public object Post(SetBadgeWord request)
        {
            try
            {
                Plugin.SettingsLock.Change(ScanRunning, () => Plugin.BadgeWords.SetOverride(request.Kind, request.Word));
            }
            catch (Exception error) when (error is InvalidOperationException || error is ArgumentException)
            {
                return new MessageDto { Message = error.Message };
            }
            return new MessageDto { Success = true };
        }

        public object Post(GetBadgePreview request)
        {
            var saved = ReadSavedOrDefault();
            var code = Badges.BadgeLanguages.Find(request.BadgeLanguage)?.Code ?? saved.BadgeLanguage;
            var language = Badges.BadgeLanguages.Find(code);
            var rendered = request.BadgeWords?.Where(p => p.Value != null).ToDictionary(p => p.Key, p => new WordBitmap
            {
                Text = p.Value.Text, Width = p.Value.Width, Pixels = p.Value.Pixels, RightToLeft = language?.RightToLeft == true
            });
            var problems = new List<string>();
            foreach (var word in (rendered ?? new Dictionary<string, WordBitmap>()).Concat(
                request.Overrides ?? new Dictionary<string, WordBitmap>()))
            {
                string problem = null;
                if (word.Value != null && word.Value.Decode(out problem) == null) problems.Add(word.Key + ": " + problem);
            }
            var words = Plugin.BadgeWords.Preview(code, rendered, request.Overrides, request.Cleared);
            return new PreviewDto
            {
                Success = problems.Count == 0,
                Message = problems.Count == 0 ? null : string.Join(" ", problems),
                Image = "data:image/png;base64," + Convert.ToBase64String(Badges.BadgeRenderer.Preview(words)),
                Language = words.Language
            };
        }

        public object Post(SetBadge request)
        {
            var series = Plugin.Library.GetSeries().FirstOrDefault(s => s.ItemId == request.SeriesId);
            if (series == null) return new MessageDto { Message = "That series was not found in Emby." };
            try
            {
                Plugin.SettingsLock.Change(ScanRunning,
                    () => Plugin.BadgeOverrides.Set(series.ItemIds, request.Season, !request.Show));
            }
            catch (InvalidOperationException error)
            {
                return new MessageDto { Message = error.Message };
            }
            return new MessageDto { Success = true };
        }

        public async Task<object> Get(GetSuggestions request)
        {
            var series = Plugin.Library.GetSeries().FirstOrDefault(s => s.ItemId == request.SeriesId);
            if (series == null) return new SuggestionsDto { Message = "That series was not found in Emby." };
            try
            {
                var options = Plugin.Settings.Read();
                using (var sonarr = options.UsesSonarr ? new SonarrClient(options.SonarrUrl, options.SonarrApiKey) : null)
                {
                    var items = await IdSuggester.FindAsync(series, sonarr, Plugin.TvMaze, CancellationToken.None)
                        .ConfigureAwait(false);
                    return new SuggestionsDto
                    {
                        Success = true, Items = items.ToList(),
                        CurrentTvdb = series.Ids.Tvdb, CurrentImdb = series.Ids.Imdb
                    };
                }
            }
            catch (ProviderException error)
            {
                return new SuggestionsDto { Message = error.Message };
            }
        }

        public object Post(ApplyId request)
        {
            var series = Plugin.Library.GetSeries().FirstOrDefault(s => s.ItemId == request.SeriesId);
            if (series == null) return new MessageDto { Message = "That series was not found in Emby." };
            var chosen = new ExternalIds(request.Tvdb?.ToString(), request.Imdb);
            if (!chosen.Any) return new MessageDto { Message = "No valid TVDB or IMDb ID was chosen." };
            if (ScanRunning) return new MessageDto { Message = "A scan is running. Try again when it finishes." };

            Plugin.Library.SetProviderIds(series.ItemIds, series.Ids.With(chosen));
            // A hand-picked TVmaze show would otherwise still override the IDs just chosen.
            Plugin.TvMazeIds.Set(series.ItemIds, null);
            var scan = Start(series.ItemId);
            return new MessageDto
            {
                Success = true,
                Message = "The ID was updated in Emby. " +
                    (scan.Success ? "Scanning the series now." : "Scan the series to see the result.")
            };
        }

        public async Task<object> Get(GetTvMazeShow request)
        {
            if (request.Id <= 0) return new SuggestionsDto { Message = "Enter a TVmaze show ID." };
            try
            {
                var show = await Plugin.TvMaze.ShowAsync(request.Id, CancellationToken.None).ConfigureAwait(false);
                return show == null
                    ? new SuggestionsDto { Message = "TVmaze has no show with ID " + request.Id + "." }
                    : new SuggestionsDto { Success = true, Items = new List<SeriesSuggestion> { show } };
            }
            catch (ProviderException error)
            {
                return new SuggestionsDto { Message = error.Message };
            }
        }

        public object Post(SetTvMazeId request)
        {
            var series = Plugin.Library.GetSeries().FirstOrDefault(s => s.ItemId == request.SeriesId);
            if (series == null) return new MessageDto { Message = "That series was not found in Emby." };
            if (request.TvMazeId <= 0) return new MessageDto { Message = "Enter a TVmaze show ID." };
            if (ScanRunning) return new MessageDto { Message = "A scan is running. Try again when it finishes." };

            Plugin.TvMazeIds.Set(series.ItemIds, request.TvMazeId);
            // A hand-picked TVmaze show implies TVmaze, so an earlier choice of another source no longer applies.
            if (request.TvMazeId.HasValue) Plugin.SeriesSources.Set(series.ItemIds, null);
            var scan = Start(series.ItemId);
            return new MessageDto
            {
                Success = true,
                Message = (request.TvMazeId.HasValue
                        ? "The series now uses TVmaze show " + request.TvMazeId + ". "
                        : "The TVmaze choice was removed. ") +
                    (scan.Success ? "Scanning the series now." : "Scan the series to see the result.")
            };
        }

        public object Post(SetSettingsLock request) =>
            new LockDto { Locked = Plugin.SettingsLock.Set(request.Locked, ScanRunning) };

        public object Post(SetIgnored request)
        {
            var series = Plugin.Library.GetSeries().FirstOrDefault(s => s.ItemId == request.SeriesId);
            if (series == null) return new MessageDto { Message = "That series was not found in Emby." };
            try
            {
                Plugin.SettingsLock.Change(ScanRunning, () =>
                {
                    Plugin.Ignored.Set(series, request.Ignored);
                    if (request.Ignored)
                    {
                        Plugin.Results.Remove(series.ItemIds.Concat(new[] { series.ItemId }));
                        Plugin.Results.Save();
                    }
                });
            }
            catch (InvalidOperationException error)
            {
                return new MessageDto { Message = error.Message };
            }
            if (request.Ignored)
                return new MessageDto { Success = true, Message = "The series is ignored. Its poster badges go when Emby next draws them." };
            var scan = Start(series.ItemId);
            return new MessageDto
            {
                Success = true,
                Message = "The series is no longer ignored. " +
                    (scan.Success ? "Scanning the series now." : "Scan the series to see the result.")
            };
        }

        public object Post(SetAcceptedGaps request)
        {
            var series = Plugin.Library.GetSeries().FirstOrDefault(s => s.ItemId == request.SeriesId);
            if (series == null) return new MessageDto { Message = "That series was not found in Emby." };
            var keys = request.Keys == null ? null : new HashSet<string>(request.Keys.Where(k => k != null), StringComparer.Ordinal);
            List<EpisodeRef> chosen = null;
            if (request.Accept)
            {
                if (keys == null || keys.Count == 0) return new MessageDto { Message = "Select at least one missing episode to accept." };
                // Only episodes the last scan reported as missing can be accepted.
                chosen = (Plugin.Results.Find(series.ItemId)?.Gaps ?? new List<EpisodeRef>()).Where(g => keys.Contains(g.Key)).ToList();
                if (chosen.Count == 0)
                    return new MessageDto { Message = "Those episodes are no longer missing. Scan the series and try again." };
            }
            try
            {
                Plugin.SettingsLock.Change(ScanRunning, () =>
                {
                    if (request.Accept) Plugin.AcceptedGaps.Accept(series, chosen);
                    else Plugin.AcceptedGaps.Remove(series, keys);
                });
            }
            catch (InvalidOperationException error)
            {
                return new MessageDto { Message = error.Message };
            }
            var scan = Start(series.ItemId);
            return new MessageDto
            {
                Success = true,
                Message = (request.Accept ? "Accepted " + chosen.Count + " missing episode(s) as known gaps. " : "The gaps are no longer accepted. ") +
                    (scan.Success ? "Scanning the series now." : "Scan the series to see the result.")
            };
        }

        public object Post(SetEpisodeList request)
        {
            var series = Plugin.Library.GetSeries().FirstOrDefault(s => s.ItemId == request.SeriesId);
            if (series == null) return new MessageDto { Message = "That series was not found in Emby." };
            if (request.ListId < 0) return new MessageDto { Message = "That episode list is not valid." };
            if (ScanRunning) return new MessageDto { Message = "A scan is running. Try again when it finishes." };
            if (request.ListId > 0 && Plugin.SeriesSources.Find(series.ItemIds) == EpisodeSource.Emby)
                return new MessageDto { Message = "This series is set to use Emby metadata, which has no alternate episode lists. Set Episode source to Automatic or TVmaze first." };

            Plugin.EpisodeLists.Set(series.ItemIds, request.ListId);
            var scan = Start(series.ItemId);
            return new MessageDto
            {
                Success = true,
                Message = (request.ListId == null ? "The episode list is chosen automatically again. "
                        : request.ListId == EpisodeListPins.Aired ? "The series now uses the aired order. "
                        : "The series now uses TVmaze list " + request.ListId + ". ") +
                    (scan.Success ? "Scanning the series now." : "Scan the series to see the result.")
            };
        }

        private static bool ScanRunning => Plugin.Scans.Status.State == JobState.Running;

        public object Post(SetSeriesSource request)
        {
            var series = Plugin.Library.GetSeries().FirstOrDefault(s => s.ItemId == request.SeriesId);
            if (series == null) return new MessageDto { Message = "That series was not found in Emby." };
            EpisodeSource? source = null;
            if (!string.IsNullOrEmpty(request.Source))
            {
                var parsed = ParseSources(new[] { request.Source });
                if (parsed.Count == 0) return new MessageDto { Message = "That episode source is not valid." };
                source = parsed[0];
            }
            if (source.HasValue && source != EpisodeSource.TvMaze && Plugin.TvMazeIds.Find(series.ItemIds).HasValue)
                return new MessageDto { Message = "This series is matched by hand to a TVmaze show. Remove the TVmaze match first." };
            if (source == EpisodeSource.Emby && Plugin.EpisodeLists.Find(series.ItemIds) > 0)
                return new MessageDto { Message = "A TVmaze episode list is chosen for this series. Set Episode list to Choose automatically first." };
            if (source == EpisodeSource.Sonarr && !ReadSavedOrDefault().UsesSonarr)
                return new MessageDto { Message = "Sonarr is not set up. Enter its URL and API key in the settings first." };
            try
            {
                Plugin.SettingsLock.Change(ScanRunning, () => Plugin.SeriesSources.Set(series.ItemIds, source));
            }
            catch (InvalidOperationException error)
            {
                return new MessageDto { Message = error.Message };
            }
            var scan = Start(series.ItemId);
            return new MessageDto
            {
                Success = true,
                Message = (source.HasValue
                        ? "The series now uses " + ScanService.SourceName(source.Value) + " only. "
                        : "The series follows the source order again. ") +
                    (scan.Success ? "Scanning the series now." : "Scan the series to see the result.")
            };
        }

        private static List<EpisodeSource> ParseSources(IEnumerable<string> names) =>
            names.Select(n => Enum.TryParse<EpisodeSource>((n ?? "").Trim(), true, out var s) && Enum.IsDefined(typeof(EpisodeSource), s)
                    ? (EpisodeSource?)s : null)
                .Where(s => s.HasValue).Select(s => s.Value).Distinct().ToList();

        public async Task<object> Post(TestSonarr request)
        {
            try
            {
                var key = ResolveKey(ReadSavedOrDefault(), (request.SonarrUrl ?? "").Trim(), request.SonarrApiKey);
                using (var client = new SonarrClient(request.SonarrUrl, key))
                {
                    var version = await client.TestAsync(CancellationToken.None).ConfigureAwait(false);
                    return new MessageDto { Success = true, Message = "Connected to Sonarr " + version + "." };
                }
            }
            catch (ProviderException error)
            {
                return new MessageDto { Success = false, Message = error.Message };
            }
        }

        public object Get(GetStatus request)
        {
            var local = Plugin.Library.GetSeries();
            var ignored = new List<string>();
            var series = local.Select(s =>
            {
                if (Plugin.Ignored.Contains(s))
                {
                    ignored.Add(s.ItemId);
                    return new SeriesResult
                    {
                        ItemId = s.ItemId, ItemIds = s.ItemIds, Name = s.Name, State = CompletionState.Unknown,
                        Message = "Ignored: not scanned and no poster badges."
                    };
                }
                return Plugin.Results.Find(s.ItemId) ?? new SeriesResult
                {
                    ItemId = s.ItemId,
                    Name = s.Name,
                    State = CompletionState.Unknown,
                    Message = "Not scanned yet."
                };
            }).ToList();
            var hidden = new List<string>();
            var chosen = new Dictionary<string, int>();
            var pinned = new Dictionary<string, int>();
            var forced = new Dictionary<string, string>();
            for (var i = 0; i < local.Count; i++)
            {
                var ids = local[i].ItemIds;
                var id = series[i].ItemId;
                var tvMazeId = Plugin.TvMazeIds.Find(ids);
                if (tvMazeId.HasValue) chosen[id] = tvMazeId.Value;
                var list = Plugin.EpisodeLists.Find(ids);
                if (list.HasValue) pinned[id] = list.Value;
                var source = Plugin.SeriesSources.Find(ids);
                if (source.HasValue) forced[id] = source.Value.ToString();
                if (Plugin.BadgeOverrides.IsHidden(ids, null)) hidden.Add(id);
                hidden.AddRange(series[i].Seasons.Where(s => Plugin.BadgeOverrides.IsHidden(ids, s.Number))
                    .Select(s => id + ":" + s.Number));
            }
            var scan = Plugin.Scans.Status;
            return new StatusDto
            {
                HiddenBadges = hidden,
                TvMazeIds = chosen,
                Ignored = ignored,
                EpisodeLists = pinned,
                SeriesSources = forced,
                ScanNeeded = Plugin.Results.ScanNeeded(ReadSavedOrDefault()),
                Scan = scan,
                Series = series,
                SettingsLocked = Plugin.SettingsLock.IsLocked(scan.State == JobState.Running),
                LastFullScan = Plugin.Results.LastFullScan,
                ScheduleProblem = ScheduleProblem()
            };
        }

        private string ScheduleProblem()
        {
            var task = tasks.ScheduledTasks.FirstOrDefault(w => w.ScheduledTask is ScanTask);
            if (task == null) return "Emby has not registered the Scan TV series availability task; restart Emby Server.";
            return task.Triggers == null || !task.Triggers.Any()
                ? "The Scan TV series availability task has no triggers. Add one under Scheduled Tasks."
                : null;
        }

        public object Post(StartScan request) => Start(null);

        public object Post(StartSeriesScan request)
        {
            if (string.IsNullOrEmpty(request.SeriesId)) return new MessageDto { Message = "No series was specified." };
            return Start(request.SeriesId);
        }

        public object Post(CancelScan request)
        {
            Plugin.Scans.Cancel();
            return new MessageDto { Success = true, Message = "Cancellation requested." };
        }

        private static MessageDto Start(string itemId)
        {
            // A single-series scan asks for fresh source data; full scans use the cache.
            var job = Plugin.Scans.TryStart(itemId, itemId != null, CancellationToken.None);
            if (job != null) Plugin.SettingsLock.Set(true, true);
            return job == null
                ? new MessageDto { Message = "A scan is already running." }
                : new MessageDto { Success = true, Message = "Scan started." };
        }

        private static Settings ReadSavedOrDefault()
        {
            try { return Plugin.Settings.Read(); }
            catch (System.IO.InvalidDataException) { return new Settings(); }
        }

        // The saved key is only reused for the saved URL, so it cannot be redirected to another server.
        private static string ResolveKey(Settings saved, string url, string entered)
        {
            if (!string.IsNullOrWhiteSpace(entered)) return entered.Trim();
            return string.Equals(url.TrimEnd('/'), (saved.SonarrUrl ?? "").TrimEnd('/'), StringComparison.OrdinalIgnoreCase)
                ? saved.SonarrApiKey : "";
        }

        private static SettingsDto ToDto(Settings s) => new SettingsDto
        {
            SonarrUrl = s.SonarrUrl,
            HasSonarrApiKey = !string.IsNullOrEmpty(s.SonarrApiKey),
            IncludeSpecials = s.IncludeSpecials,
            ShowMissingBadges = s.ShowMissingBadges,
            ShowUpcomingBadges = s.ShowUpcomingBadges,
            SeriesBadgeCurrentSeasonOnly = s.SeriesBadgeCurrentSeasonOnly,
            ShowContinuingBadge = s.ShowContinuingBadge,
            ShowEndedBadge = s.ShowEndedBadge,
            SourceOrder = s.Sources.Select(x => x.ToString()).ToList(),
            DefaultSourceOrder = Settings.DefaultSources.Select(x => x.ToString()).ToList(),
            NotifyFullScans = s.NotifyFullScans,
            NotifySeriesScans = s.NotifySeriesScans,
            BadgeLanguage = s.BadgeLanguage,
            DrawnLanguage = Plugin.BadgeWords.For(s.BadgeLanguage).Language,
            BadgeLanguages = Badges.BadgeLanguages.All.Select(l => new BadgeLanguageDto
            {
                Code = l.Code, Reviewed = l.Reviewed, RightToLeft = l.RightToLeft,
                BuiltIn = Badges.BadgeLanguages.IsBuiltIn(l.Code), Words = l.Words
            }).ToList(),
            BadgeOverrides = Plugin.BadgeWords.OverrideTexts(),
            InvalidOverrides = Plugin.BadgeWords.InvalidOverrides(),
            ScanNeeded = Plugin.Results.ScanNeeded(s),
            Version = PluginVersion,
            ReviewedRevision = s.ReviewedRevision,
            CurrentRevision = Settings.CurrentRevision,
            Locked = Plugin.SettingsLock.IsLocked(ScanRunning)
        };
    }
}
