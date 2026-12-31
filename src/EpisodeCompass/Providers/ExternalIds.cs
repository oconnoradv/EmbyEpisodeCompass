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
    }
}
