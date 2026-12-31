using System;
using System.Linq;

namespace EpisodeCompass.Providers
{
    /// <summary>A show that might be an unmatched Emby series, for an administrator to check.</summary>
    public sealed class SeriesSuggestion
    {
        public string Source { get; set; }
        public string Title { get; set; }
        public int? Year { get; set; }
        public int? Tvdb { get; set; }
        public string Imdb { get; set; }
        /// <summary>Public https poster, or null.</summary>
        public string ImageUrl { get; set; }
        /// <summary>The show's TVmaze page, or null.</summary>
        public string SourceUrl { get; set; }
        /// <summary>The last part of the series page address in Sonarr, or null when Sonarr does not have it.</summary>
        public string SonarrSlug { get; set; }
        /// <summary>What the series would hold if this suggestion were applied.</summary>
        public int? NewTvdb { get; set; }
        public string NewImdb { get; set; }
    }

    public sealed class ExternalIds
    {
        public ExternalIds(string tvdb, string imdb)
        {
            Tvdb = int.TryParse(tvdb?.Trim(), out var id) && id > 0 ? id : (int?)null;
            var value = imdb?.Trim().ToLowerInvariant();
            Imdb = value != null && value.Length > 2 && value.StartsWith("tt", StringComparison.Ordinal) &&
                value.Skip(2).All(char.IsDigit) ? value : null;
        }

        public int? Tvdb { get; }
        public string Imdb { get; }
        public bool Any => Tvdb.HasValue || Imdb != null;

        /// <summary>True when the other record shares at least one identifier and contradicts none.</summary>
        public bool Shares(ExternalIds other) =>
            (Tvdb.HasValue && Tvdb == other.Tvdb) || (Imdb != null && Imdb == other.Imdb);

        public bool Conflicts(ExternalIds other) =>
            (Tvdb.HasValue && other.Tvdb.HasValue && Tvdb != other.Tvdb) ||
            (Imdb != null && other.Imdb != null && Imdb != other.Imdb);

        /// <summary>
        /// The IDs after taking the chosen ones. When they name a different show, an old ID they do not
        /// replace is dropped so it cannot contradict them.
        /// </summary>
        public ExternalIds With(ExternalIds chosen)
        {
            var different = Conflicts(chosen);
            return new ExternalIds((chosen.Tvdb ?? (different ? null : Tvdb))?.ToString(),
                chosen.Imdb ?? (different ? null : Imdb));
        }
    }
}
