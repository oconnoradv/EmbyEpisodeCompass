using System;
using System.Collections.Generic;

namespace EpisodeCompass.Core
{
    public enum AiringStatus { Unknown, Continuing, Ended, Upcoming }

    public enum CompletionState
    {
        /// <summary>Availability could not be established.</summary>
        Unknown,
        /// <summary>At least one aired episode is not available in Emby.</summary>
        Missing,
        /// <summary>All known aired episodes are available, but more may follow.</summary>
        UpToDate,
        /// <summary>All episodes are aired and available.</summary>
        Complete,
        /// <summary>Nothing has aired yet.</summary>
        NotAired,
        /// <summary>None of the aired episodes are in Emby, and all of them were accepted as known gaps.</summary>
        Skipped
    }

    public sealed class ExpectedEpisode
    {
        /// <summary>The source's own episode ID, when it has one (TVmaze).</summary>
        public int? SourceId { get; set; }
        public int Season { get; set; }
        /// <summary>Null when the source does not number the episode (for example TVmaze specials).</summary>
        public int? Number { get; set; }
        public DateTimeOffset? AirTime { get; set; }
        public DateTime? AirDate { get; set; }
        public string Title { get; set; }
        public bool IsSpecial { get; set; }
    }

    public sealed class LocalEpisode
    {
        public int? Season { get; set; }
        public int? Number { get; set; }
        public int? NumberEnd { get; set; }
        public DateTimeOffset? PremiereDate { get; set; }
        public string Title { get; set; }
    }

    public sealed class ExpectedSeries
    {
        public string Source { get; set; }
        /// <summary>The show's TVmaze page, or null.</summary>
        public string SourceUrl { get; set; }
        public string SonarrSlug { get; set; }
        public AiringStatus Status { get; set; }
        public List<ExpectedEpisode> Episodes { get; set; } = new List<ExpectedEpisode>();
        /// <summary>The TVmaze show ID, when the list came from TVmaze.</summary>
        public int? TvMazeId { get; set; }
        /// <summary>The order the episode numbers follow.</summary>
        public EpisodeOrder Order { get; set; } = EpisodeOrder.Aired;
        /// <summary>Set when Emby's episode numbers may not follow this list; gaps are then unverified, not missing.</summary>
        public string NumberingNote { get; set; }
    }

    /// <summary>Episode orders Emby can display (Series.DisplayOrder), plus the TVmaze alternate lists.</summary>
    public enum EpisodeOrder { Aired, Dvd, Absolute, Other }

    /// <summary>Where the expected episode list comes from.</summary>
    public enum EpisodeSource { Emby, Sonarr, TvMaze }

    /// <summary>
    /// What Emby's own metadata says about a series: the missing-episode placeholders Emby created from its metadata
    /// provider, and the series status. Emby's real episodes are read separately.
    /// </summary>
    public sealed class EmbyMetadata
    {
        /// <summary>Emby's placeholder ("virtual") episodes, missing or not yet aired.</summary>
        public List<ExpectedEpisode> Placeholders { get; set; } = new List<ExpectedEpisode>();
        public AiringStatus Status { get; set; }
        /// <summary>TheTVDB or TheMovieDb when the series has that provider's ID; null otherwise.</summary>
        public string Provider { get; set; }
        /// <summary>When Emby last refreshed the series metadata; null when unknown.</summary>
        public DateTimeOffset? Refreshed { get; set; }
    }

    /// <summary>
    /// One source episode. Key identifies it across scans: the TVmaze episode ID when there is one (also for
    /// alternate lists, which link to the aired episode), otherwise the source, list and season/episode number.
    /// </summary>
    public sealed class EpisodeRef
    {
        public string Key { get; set; }
        public int Season { get; set; }
        public int? Number { get; set; }
        public string Title { get; set; }
    }

    public sealed class SeasonResult
    {
        public int Number { get; set; }
        public CompletionState State { get; set; }
        public int Aired { get; set; }
        public int Available { get; set; }
        public int Missing { get; set; }
        public List<int> MissingEpisodes { get; set; } = new List<int>();
        public int Upcoming { get; set; }
        public int UnknownDate { get; set; }
        public int Unverified { get; set; }
        /// <summary>Aired episodes missing from Emby that the administrator accepted as known gaps.</summary>
        public int Accepted { get; set; }
        /// <summary>Episodes matched to an Emby file by air date or by title because the numbers differ.</summary>
        public int MatchedByDate { get; set; }
        public int MatchedByTitle { get; set; }
        public string Note { get; set; }
    }

    /// <summary>Which TVmaze episode list a series was compared with, and why.</summary>
    public sealed class EpisodeListChoice
    {
        /// <summary>TVmaze alternate list ID; null for the aired order.</summary>
        public int? ListId { get; set; }
        public string Name { get; set; }
        public bool Pinned { get; set; }
        /// <summary>Chosen automatically instead of the aired order.</summary>
        public bool Automatic { get; set; }
        /// <summary>Emby files whose number is confirmed by title or original air date, out of those that could be checked.</summary>
        public int Confirmed { get; set; }
        public int Checked { get; set; }
        /// <summary>A better-fitting list that did not have enough evidence to be chosen automatically.</summary>
        public int? SuggestedListId { get; set; }
        public string SuggestedName { get; set; }
        public int SuggestedConfirmed { get; set; }
        public int SuggestedChecked { get; set; }
        /// <summary>Set when an automatic choice differs from the previous scan.</summary>
        public string Change { get; set; }
    }

    /// <summary>A series or season image that Emby shows without a badge because it is not JPEG or PNG.</summary>
    public sealed class ArtworkIssue
    {
        /// <summary>The Emby item (series or season) whose image it is.</summary>
        public string ItemId { get; set; }
        /// <summary>Null for the series itself.</summary>
        public int? Season { get; set; }
        /// <summary>Primary (poster) or Thumb.</summary>
        public string ImageType { get; set; }
        /// <summary>The format found from the file's first bytes, for example WebP.</summary>
        public string Format { get; set; }
    }

    public sealed class SeriesResult
    {
        public string ItemId { get; set; }
        /// <summary>Emby items (one per library copy) covered by this result.</summary>
        public List<string> ItemIds { get; set; } = new List<string>();
        public string Name { get; set; }
        public string Source { get; set; }
        public string SourceUrl { get; set; }
        public string SonarrSlug { get; set; }
        public AiringStatus Airing { get; set; }
        public CompletionState State { get; set; }
        public int Missing { get; set; }
        public int Upcoming { get; set; }
        public int UnknownDate { get; set; }
        public int Unverified { get; set; }
        public int MatchedByDate { get; set; }
        public int MatchedByTitle { get; set; }
        /// <summary>Emby's display order for the series.</summary>
        public EpisodeOrder? DisplayOrder { get; set; }
        /// <summary>The TVmaze list used, when the source is TVmaze.</summary>
        public EpisodeListChoice EpisodeList { get; set; }
        /// <summary>Reasons to review the series even though nothing is unverified, such as differing episode orders.</summary>
        public List<string> Attention { get; set; } = new List<string>();
        /// <summary>Information about how the series was checked, such as which episode lists were looked at; needs no action.</summary>
        public List<string> Notes { get; set; } = new List<string>();
        /// <summary>Aired episodes missing from Emby, which the administrator can accept as known gaps.</summary>
        public List<EpisodeRef> Gaps { get; set; } = new List<EpisodeRef>();
        /// <summary>Missing episodes the administrator accepted; they count as neither missing nor in badges.</summary>
        public List<EpisodeRef> AcceptedGaps { get; set; } = new List<EpisodeRef>();
        /// <summary>Accepted episodes that are now in Emby, so their acceptance is no longer needed.</summary>
        internal List<string> AcceptedNowAvailable { get; set; } = new List<string>();
        public List<SeasonResult> Seasons { get; set; } = new List<SeasonResult>();
        /// <summary>Posters and thumbs that cannot show a badge; checked on every scan of the series.</summary>
        public List<ArtworkIssue> UnbadgeableArtwork { get; set; } = new List<ArtworkIssue>();
        public string Message { get; set; }
        public DateTimeOffset? LastAttempt { get; set; }
        /// <summary>When the season data above was computed. Older than LastAttempt if the last refresh failed.</summary>
        public DateTimeOffset? LastSuccess { get; set; }
        public string Error { get; set; }
    }
}
