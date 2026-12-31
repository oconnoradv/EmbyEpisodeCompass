using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using EpisodeCompass.Providers;

namespace EpisodeCompass.Server
{
    /// <summary>
    /// Proposes TVDB/IMDb IDs for a series that could not be matched or checked. Suggestions are never used for
    /// matching; they reach Emby only when the administrator chooses one and confirms it.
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
                if (byFolder.Count > 0) return Useful(series.Ids, byFolder);
            }

            var title = Regex.Replace(series.Name ?? "", @"\s*\(\d{4}\)\s*$", "").Trim();
            if (title.Length == 0) return new List<SeriesSuggestion>();
            var found = await tvMaze.SearchAsync(title, token).ConfigureAwait(false);
            var sameYear = found.Where(s => series.Year.HasValue && s.Year == series.Year).ToList();
            return Useful(series.Ids, sameYear.Count > 0 ? sameYear : found);
        }

        // Keeps only suggestions that would change something. When a source confirms an ID Emby already has,
        // other shows with a similar name are not offered.
        private static List<SeriesSuggestion> Useful(ExternalIds current, List<SeriesSuggestion> found)
        {
            ExternalIds Ids(SeriesSuggestion s) => new ExternalIds(s.Tvdb?.ToString(), s.Imdb);
            var confirming = found.Where(s => current.Shares(Ids(s)) && !current.Conflicts(Ids(s))).ToList();
            var useful = new List<SeriesSuggestion>();
            foreach (var suggestion in confirming.Count > 0 ? confirming : found)
            {
                var result = current.With(Ids(suggestion));
                if (result.Tvdb == current.Tvdb && result.Imdb == current.Imdb) continue;
                suggestion.NewTvdb = result.Tvdb;
                suggestion.NewImdb = result.Imdb;
                useful.Add(suggestion);
            }
            return useful.Take(MaxSuggestions).ToList();
        }
    }
}
