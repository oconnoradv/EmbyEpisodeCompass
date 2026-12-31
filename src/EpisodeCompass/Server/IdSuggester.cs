using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using EpisodeCompass.Providers;

namespace EpisodeCompass.Server
{
    /// <summary>
    /// Proposes TVDB/IMDb IDs for a series Emby could not be matched on. Suggestions are only shown to the
    /// administrator; they are never used for matching or written to Emby.
    /// </summary>
    public static class IdSuggester
    {
        private const int MaxSuggestions = 3;

        public static async Task<IReadOnlyList<SeriesSuggestion>> FindAsync(LocalSeries series, SonarrClient sonarr,
            TvMazeClient tvMaze, CancellationToken token)
        {
            if (sonarr != null)
            {
                var byFolder = await sonarr.FindByFolderAsync(series.Folder, token).ConfigureAwait(false);
                if (byFolder.Count > 0) return byFolder.Take(MaxSuggestions).ToList();
            }

            var title = Regex.Replace(series.Name ?? "", @"\s*\(\d{4}\)\s*$", "").Trim();
            if (title.Length == 0) return new List<SeriesSuggestion>();
            var found = await tvMaze.SearchAsync(title, token).ConfigureAwait(false);
            var sameYear = found.Where(s => series.Year.HasValue && s.Year == series.Year).ToList();
            return (sameYear.Count > 0 ? sameYear : found).Take(MaxSuggestions).ToList();
        }
    }
}
