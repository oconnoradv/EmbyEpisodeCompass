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
        NotAired
    }

    public sealed class ExpectedEpisode
    {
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
        public string Note { get; set; }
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
        public List<SeasonResult> Seasons { get; set; } = new List<SeasonResult>();
        public string Message { get; set; }
        public DateTimeOffset? LastAttempt { get; set; }
        /// <summary>When the season data above was computed. Older than LastAttempt if the last refresh failed.</summary>
        public DateTimeOffset? LastSuccess { get; set; }
        public string Error { get; set; }
    }
}
