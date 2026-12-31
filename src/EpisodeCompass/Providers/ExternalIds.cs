using System;
using System.Linq;

namespace EpisodeCompass.Providers
{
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
