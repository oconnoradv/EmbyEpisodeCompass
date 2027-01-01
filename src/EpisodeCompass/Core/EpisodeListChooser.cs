using System;
using System.Collections.Generic;
using System.Linq;

namespace EpisodeCompass.Core
{
    /// <summary>How well one episode list fits the numbers of the files in Emby.</summary>
    public sealed class ListCandidate
    {
        /// <summary>TVmaze alternate list ID; null for the aired order.</summary>
        public int? ListId { get; set; }
        public string Name { get; set; }
        /// <summary>The list follows Emby's display order for the series (for example a DVD list for DVD order).</summary>
        public bool MatchesDisplayOrder { get; set; }
        public ExpectedSeries Series { get; set; }
        /// <summary>Files whose episode number in this list is confirmed by title or original air date.</summary>
        public int Confirmed { get; set; }
        /// <summary>Files that have a usable title or air date to check.</summary>
        public int Checked { get; set; }
    }

    /// <summary>
    /// Chooses between the aired order and alternate episode lists by numbering agreement: a file counts only when the
    /// list's episode with the same number has the same title or original air date. Never by fewest missing episodes.
    /// </summary>
    public static class EpisodeListChooser
    {
        public const int MinConfirmed = 3;
        public const double MinShare = 0.8;

        public static void Score(ListCandidate candidate, IReadOnlyList<LocalEpisode> local)
        {
            var byNumber = candidate.Series.Episodes.Where(e => e.Number.HasValue && e.Season > 0 && !e.IsSpecial)
                .GroupBy(e => (e.Season, Number: e.Number.Value)).ToDictionary(g => g.Key, g => g.First());
            candidate.Confirmed = candidate.Checked = 0;
            foreach (var file in local)
            {
                if (!(file.Season > 0) || !file.Number.HasValue) continue;
                if (file.NumberEnd.HasValue && file.NumberEnd != file.Number) continue;
                var titled = EpisodeComparer.SameTitle(file.Title, file.Title);
                if (!titled && !file.PremiereDate.HasValue) continue;
                candidate.Checked++;
                if (byNumber.TryGetValue((file.Season.Value, file.Number.Value), out var episode) &&
                    (EpisodeComparer.SameTitle(episode.Title, file.Title) || SameDay(episode, file)))
                    candidate.Confirmed++;
            }
        }

        private static bool SameDay(ExpectedEpisode episode, LocalEpisode file)
        {
            var expected = EpisodeComparer.ExpectedDay(episode);
            return expected.HasValue && file.PremiereDate.HasValue &&
                Math.Abs((file.PremiereDate.Value.UtcDateTime.Date - expected.Value).TotalDays) <= 1;
        }

        /// <summary>Enough agreement to switch lists without asking.</summary>
        public static bool Enough(ListCandidate c) => c.Confirmed >= MinConfirmed && c.Confirmed >= MinShare * c.Checked;

        private static int Margin(ListCandidate c) => Math.Max(2, (int)Math.Ceiling(0.2 * c.Checked));

        /// <summary>
        /// The list matching Emby's display order is tried first; another list must beat every alternative by a clear
        /// margin. Otherwise the aired order stays, and a list that fits better is returned as a suggestion.
        /// </summary>
        public static ListCandidate Choose(ListCandidate aired, IReadOnlyList<ListCandidate> lists, out ListCandidate suggestion)
        {
            suggestion = null;
            var preferred = lists.FirstOrDefault(l => l.MatchesDisplayOrder);
            if (preferred != null && Enough(preferred) && preferred.Confirmed >= aired.Confirmed) return preferred;

            var ranked = lists.OrderByDescending(l => l.Confirmed).ThenBy(l => l.Checked).ToList();
            var best = ranked.FirstOrDefault();
            if (best != null)
            {
                var runnerUp = Math.Max(aired.Confirmed, ranked.Skip(1).Select(l => l.Confirmed).DefaultIfEmpty(0).Max());
                if (Enough(best) && best.Confirmed - runnerUp >= Margin(best)) return best;
                if (best.Confirmed > aired.Confirmed) suggestion = best;
            }
            return aired;
        }
    }
}
