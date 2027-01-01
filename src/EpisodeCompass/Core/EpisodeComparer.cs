using System;
using System.Collections.Generic;
using System.Linq;

namespace EpisodeCompass.Core
{
    /// <summary>
    /// Compares the episodes a source expects with the episodes Emby can play. Anything that cannot be
    /// established reliably is reported as unverified or unknown rather than missing or complete.
    /// </summary>
    public static class EpisodeComparer
    {
        private const int MaxMultiEpisodeSpan = 50;

        private enum AirState { Aired, Upcoming, Unknown }

        public static void Compare(SeriesResult result, ExpectedSeries expected, IReadOnlyList<LocalEpisode> local,
            bool includeSpecials, DateTimeOffset now, ICollection<string> accepted = null, string listScope = null)
        {
            result.Source = expected.Source;
            result.SourceUrl = expected.SourceUrl;
            result.SonarrSlug = expected.SonarrSlug;
            result.Airing = expected.Status;
            result.Seasons = new List<SeasonResult>();
            result.Message = null;
            result.Gaps = new List<EpisodeRef>();
            result.AcceptedGaps = new List<EpisodeRef>();
            result.AcceptedNowAvailable = new List<string>();
            var gaps = new List<EpisodeRef>();

            var wanted = expected.Episodes.Where(e => includeSpecials || !IsSpecial(e)).ToList();
            var numbered = wanted.Where(e => e.Number.HasValue)
                .GroupBy(e => (e.Season, Number: e.Number.Value))
                .ToDictionary(g => g.Key, g => g.OrderBy(e => e.AirTime ?? DateTimeOffset.MaxValue).First());
            var unnumberedExpected = wanted.Where(e => !e.Number.HasValue).ToList();

            // 1. By season and episode number.
            var localKeys = new HashSet<(int Season, int Number)>();
            var leftovers = new List<LocalEpisode>();
            foreach (var episode in local)
            {
                var keys = Keys(episode).ToList();
                foreach (var key in keys) localKeys.Add(key);
                if (episode.Season != 0 && !keys.Any(numbered.ContainsKey)) leftovers.Add(episode);
            }

            // 2. Files whose numbers the source does not list, by original air date and then by title.
            var matching = MatchLeftovers(numbered.Where(p => p.Key.Season > 0 && !localKeys.Contains(p.Key))
                .ToDictionary(p => p.Key, p => p.Value), leftovers);
            var reassigned = new HashSet<(int Season, int Number)>(matching.Used.SelectMany(e => Keys(e)));

            var unnumberedLocal = matching.Unmatched.Count(e => !e.Season.HasValue || !e.Number.HasValue);
            // Specials numbering differs widely between sources, so only regular seasons signal numbering conflicts.
            var extras = localKeys.Where(k => k.Season > 0 && !numbered.ContainsKey(k) && !reassigned.Contains(k)).ToList();
            foreach (var key in matching.ByDate.Concat(matching.ByTitle)) localKeys.Add(key);
            var seasons = new SortedDictionary<int, SeasonResult>();
            SeasonResult Season(int number) =>
                seasons.TryGetValue(number, out var s) ? s : seasons[number] = new SeasonResult { Number = number };

            var undated = new Dictionary<int, List<int?>>();
            void Track(int number, AirState air, bool available, int? episode)
            {
                if (air != AirState.Unknown || available) return;
                if (!undated.TryGetValue(number, out var list)) undated[number] = list = new List<int?>();
                list.Add(episode);
            }

            var ambiguous = new Dictionary<int, List<int>>();
            foreach (var pair in numbered.OrderBy(p => p.Key.Season).ThenBy(p => p.Key.Number))
            {
                var season = Season(pair.Key.Season);
                var available = localKeys.Contains(pair.Key);
                var air = GetAirState(pair.Value, now);
                if (matching.ByDate.Contains(pair.Key)) season.MatchedByDate++;
                if (matching.ByTitle.Contains(pair.Key)) season.MatchedByTitle++;
                if (!available && air == AirState.Aired && matching.Ambiguous.Contains(pair.Key))
                {
                    // A file may be this episode or another one from the same day; neither missing nor complete.
                    season.Aired++;
                    season.Unverified++;
                    Add(ambiguous, pair.Key.Season, pair.Key.Number);
                    continue;
                }
                Track(pair.Key.Season, air, available, pair.Key.Number);
                var reference = Reference(pair.Value, pair.Key.Season, pair.Key.Number, expected.Source, listScope);
                if (accepted != null && accepted.Contains(reference.Key))
                {
                    if (available) result.AcceptedNowAvailable.Add(reference.Key);
                    else if (air == AirState.Aired)
                    {
                        // A known gap the administrator accepted: aired, but neither missing nor in badges.
                        season.Aired++;
                        season.Accepted++;
                        result.AcceptedGaps.Add(reference);
                        continue;
                    }
                }
                if (!available && air == AirState.Aired) gaps.Add(reference);
                Count(season, air, available, pair.Key.Number);
            }

            var localSpecials = local.Where(e => e.Season == 0).ToList();
            var unmatchedSpecials = 0;
            foreach (var special in unnumberedExpected)
            {
                var number = IsSpecial(special) ? 0 : special.Season;
                var season = Season(number);
                var available = number == 0 && localSpecials.Any(l => SameSpecial(special, l));
                var air = GetAirState(special, now);
                Track(number, air, available, null);
                if (air == AirState.Aired && !available) { season.Aired++; season.Unverified++; unmatchedSpecials++; }
                else Count(season, air, available, null);
            }

            var unverified = new Dictionary<int, List<int>>();
            foreach (var season in seasons.Values)
            {
                if (season.Missing == 0) continue;
                var extraHere = extras.Any(k => k.Season == season.Number);
                var absentSeason = season.Number > 0 && !localKeys.Any(k => k.Season == season.Number);
                string reason = null;
                if (season.Number == 0 && localSpecials.Count > 0)
                    reason = "Specials numbering may differ from the source.";
                else if (extraHere || (absentSeason && extras.Count > 0))
                    reason = "Emby and the source appear to number episodes differently.";
                else if (season.Number > 0 && unnumberedLocal > 0)
                    reason = "Some Emby episodes have no season/episode number.";
                else if (season.Number > 0 && expected.NumberingNote != null)
                    reason = expected.NumberingNote;
                if (reason == null) continue;
                season.Unverified += season.Missing;
                season.Missing = 0;
                unverified[season.Number] = season.MissingEpisodes.ToList();
                season.MissingEpisodes.Clear();
                season.Note = reason;
            }

            foreach (var group in extras.GroupBy(k => k.Season))
            {
                var season = Season(group.Key);
                if (season.Note == null)
                    season.Note = group.Count() + " Emby episode(s) are not listed by the source.";
            }

            var latestAired = seasons.Values.Where(s => s.Number > 0 && s.Aired > 0).Select(s => s.Number).DefaultIfEmpty(0).Max();
            foreach (var season in seasons.Values)
                season.State = SeasonState(season, expected.Status, season.Number >= latestAired);

            // An undated season after everything a continuing series has released is only announced, not a gap.
            if (expected.Status == AiringStatus.Continuing && seasons.Values.Any(s => s.Number > 0 && s.Available > 0))
            {
                foreach (var season in seasons.Values)
                    if (season.Number > latestAired && season.UnknownDate > 0)
                        season.State = CompletionState.NotAired;
            }

            result.Seasons = seasons.Values.ToList();
            // Only gaps still reported as missing can be accepted; those made unverified above cannot.
            result.Gaps = gaps.Where(g => seasons[g.Season].MissingEpisodes.Contains(g.Number.Value)).ToList();
            result.Missing = result.Seasons.Sum(s => s.Missing);
            result.Upcoming = result.Seasons.Sum(s => s.Upcoming);
            result.UnknownDate = result.Seasons.Sum(s => s.UnknownDate);
            result.Unverified = result.Seasons.Sum(s => s.Unverified);
            result.MatchedByDate = result.Seasons.Sum(s => s.MatchedByDate);
            result.MatchedByTitle = result.Seasons.Sum(s => s.MatchedByTitle);
            result.State = SeriesState(result, wanted.Count, extras.Count);
            result.Attention = new List<string>();
            if (matching.ByDate.Count > 0)
                result.Attention.Add(Describe("matched to Emby files by original air date, not by episode number", matching.ByDate));
            if (matching.ByTitle.Count > 0)
                result.Attention.Add(Describe("matched to Emby files by title, not by episode number", matching.ByTitle));
            if (wanted.Count == 0) result.Message = "The source lists no episodes.";
            else if (result.Unverified > 0 || result.State == CompletionState.Unknown)
                result.Message = Reasons(result, expected.Source, unverified, undated, unmatchedSpecials, ambiguous);
        }

        private static void Add(Dictionary<int, List<int>> map, int season, int episode)
        {
            if (!map.TryGetValue(season, out var list)) map[season] = list = new List<int>();
            list.Add(episode);
        }

        private static string SeasonName(int number) => number == 0 ? "Specials" : "Season " + number;

        // "Season 1 E5, E7 matched ..."
        private static string Describe(string what, IEnumerable<(int Season, int Number)> keys) =>
            string.Join("; ", keys.GroupBy(k => k.Season).OrderBy(g => g.Key)
                .Select(g => Label(SeasonName(g.Key), g.Select(k => k.Number)))) + " " + what + ".";

        private static IEnumerable<(int Season, int Number)> Keys(LocalEpisode episode)
        {
            if (!episode.Season.HasValue || !episode.Number.HasValue) yield break;
            var end = episode.NumberEnd ?? episode.Number.Value;
            if (end < episode.Number.Value || end - episode.Number.Value > MaxMultiEpisodeSpan) end = episode.Number.Value;
            for (var n = episode.Number.Value; n <= end; n++) yield return (episode.Season.Value, n);
        }

        private sealed class Matching
        {
            public HashSet<(int Season, int Number)> ByDate { get; } = new HashSet<(int Season, int Number)>();
            public HashSet<(int Season, int Number)> ByTitle { get; } = new HashSet<(int Season, int Number)>();
            /// <summary>Episodes a file could be, but which cannot be told apart from another candidate.</summary>
            public HashSet<(int Season, int Number)> Ambiguous { get; } = new HashSet<(int Season, int Number)>();
            public HashSet<LocalEpisode> Used { get; } = new HashSet<LocalEpisode>();
            public List<LocalEpisode> Unmatched { get; } = new List<LocalEpisode>();
        }

        /// <summary>
        /// Matches files whose numbers the source does not list. A file is matched only when exactly one open episode
        /// fits it: by original air date (confirmed by title when several aired that day), otherwise by title alone.
        /// Unambiguous files are matched first, which may settle others; whatever stays ambiguous is left unverified.
        /// </summary>
        private static Matching MatchLeftovers(Dictionary<(int Season, int Number), ExpectedEpisode> open,
            List<LocalEpisode> leftovers)
        {
            var matching = new Matching();
            var pending = leftovers.ToList();
            bool progress;
            do
            {
                progress = false;
                foreach (var file in pending.ToList())
                {
                    var byDate = DateCandidates(open, file);
                    var byTitle = open.Where(p => SameTitle(p.Value.Title, file.Title)).Select(p => p.Key).ToList();
                    var both = byDate.Intersect(byTitle).ToList();
                    (int Season, int Number)? chosen = null;
                    var viaTitle = false;
                    if (both.Count == 1) chosen = both[0];
                    else if (byDate.Count == 1 && byTitle.All(k => k == byDate[0])) chosen = byDate[0];
                    else if (byDate.Count == 0 && byTitle.Count == 1) { chosen = byTitle[0]; viaTitle = true; }
                    if (!chosen.HasValue) continue;

                    // Two different files fitting the same episode are left for the final pass, unless they are copies.
                    var rivals = pending.Where(other => other != file && !SameFile(other, file) &&
                        Fits(open, other, chosen.Value)).ToList();
                    if (rivals.Count > 0) continue;

                    (viaTitle ? matching.ByTitle : matching.ByDate).Add(chosen.Value);
                    open.Remove(chosen.Value);
                    foreach (var copy in pending.Where(other => other == file || SameFile(other, file)).ToList())
                    {
                        matching.Used.Add(copy);
                        pending.Remove(copy);
                    }
                    progress = true;
                }
            } while (progress && pending.Count > 0 && open.Count > 0);

            foreach (var file in pending)
            {
                var byDate = DateCandidates(open, file);
                var byTitle = open.Where(p => SameTitle(p.Value.Title, file.Title)).Select(p => p.Key).ToList();
                foreach (var key in byDate.Count > 0 ? byDate.Concat(byTitle) : byTitle)
                    matching.Ambiguous.Add(key);
                matching.Unmatched.Add(file);
            }
            return matching;
        }

        private static bool Fits(Dictionary<(int Season, int Number), ExpectedEpisode> open, LocalEpisode file,
            (int Season, int Number) key) =>
            DateCandidates(open, file).Contains(key) || SameTitle(open[key].Title, file.Title);

        // Library copies of one episode (merged series) are the same file for matching purposes.
        private static bool SameFile(LocalEpisode a, LocalEpisode b) =>
            a.Season == b.Season && a.Number == b.Number && a.NumberEnd == b.NumberEnd &&
            Day(a.PremiereDate) == Day(b.PremiereDate) && Normalize(a.Title) == Normalize(b.Title);

        /// <summary>Open episodes that aired on the file's original air date; the day either side only if none did.</summary>
        private static List<(int Season, int Number)> DateCandidates(Dictionary<(int Season, int Number), ExpectedEpisode> open,
            LocalEpisode file)
        {
            var day = Day(file.PremiereDate);
            if (!day.HasValue) return new List<(int Season, int Number)>();
            var exact = open.Where(p => ExpectedDay(p.Value) == day).Select(p => p.Key).ToList();
            if (exact.Count > 0) return exact;
            return open.Where(p => ExpectedDay(p.Value).HasValue &&
                Math.Abs((ExpectedDay(p.Value).Value - day.Value).TotalDays) <= 1).Select(p => p.Key).ToList();
        }

        private static DateTime? Day(DateTimeOffset? value) => value?.UtcDateTime.Date;

        // The broadcaster's local date when the source has one; Emby stores premiere dates as that date at midnight UTC.
        internal static DateTime? ExpectedDay(ExpectedEpisode episode) => episode.AirDate?.Date ?? episode.AirTime?.UtcDateTime.Date;

        private static readonly System.Text.RegularExpressions.Regex Placeholder =
            new System.Text.RegularExpressions.Regex("^(episode|ep|tba|tbd|untitled)[0-9]*$");

        /// <summary>Titles match when they are equal apart from punctuation and case, and are not placeholders.</summary>
        internal static bool SameTitle(string a, string b)
        {
            var left = Normalize(a);
            if (left.Length < 4 || left.All(char.IsDigit) || Placeholder.IsMatch(left)) return false;
            return left == Normalize(b);
        }

        // Names each season and episode that keeps a series from being confirmed.
        private static string Reasons(SeriesResult result, string source, Dictionary<int, List<int>> unverified,
            Dictionary<int, List<int?>> undated, int unmatchedSpecials, Dictionary<int, List<int>> ambiguous)
        {
            var reasons = new List<string>();
            foreach (var season in result.Seasons)
            {
                var name = season.Number == 0 ? "Specials" : "Season " + season.Number;
                if (ambiguous.TryGetValue(season.Number, out var unsure))
                    reasons.Add(Label(name, unsure) + " not confirmed missing: an Emby file could be " +
                        (unsure.Count == 1 ? "it or another episode" : "any of them") +
                        " (same air date or title), and its number does not say which.");
                if (unverified.TryGetValue(season.Number, out var gaps))
                    reasons.Add(Label(name, gaps) + " not confirmed missing. " + season.Note);
                if (season.Number == 0 && unmatchedSpecials > 0)
                    reasons.Add("Specials: " + unmatchedSpecials +
                        " aired without an episode number and not matched by title.");
                if (season.State == CompletionState.NotAired || !undated.TryGetValue(season.Number, out var list))
                    continue;
                var numbers = list.Where(n => n.HasValue).Select(n => n.Value).ToList();
                var label = numbers.Count == list.Count ? Label(name, numbers) : name + ": " + list.Count + " episode(s)";
                reasons.Add(label + (list.Count == 1 ? " has" : " have") + " no air date in " + (source ?? "the source") +
                    " and " + (list.Count == 1 ? "is" : "are") + " not in Emby.");
            }
            if (reasons.Count > 0) return string.Join(" ", reasons);
            return result.Seasons.Sum(s => s.Aired) == 0
                ? "No episode has aired yet and none is scheduled."
                : "Some episodes could not be verified.";
        }

        // "Season 1 E2, E11-E34"
        private static string Label(string season, IEnumerable<int> numbers)
        {
            var ranges = new List<(int First, int Last)>();
            foreach (var n in numbers.OrderBy(n => n))
                if (ranges.Count > 0 && n == ranges[ranges.Count - 1].Last + 1)
                    ranges[ranges.Count - 1] = (ranges[ranges.Count - 1].First, n);
                else ranges.Add((n, n));
            return season + " " + string.Join(", ",
                ranges.Select(r => r.First == r.Last ? "E" + r.First : "E" + r.First + "-E" + r.Last));
        }

        private static bool IsSpecial(ExpectedEpisode episode) => episode.IsSpecial || episode.Season == 0;

        /// <summary>
        /// A TVmaze episode ID identifies the same episode in every list. Without one, the key includes the source
        /// and list, so switching to another numbering never silently accepts a different episode.
        /// </summary>
        internal static EpisodeRef Reference(ExpectedEpisode episode, int season, int number, string source, string listScope) =>
            new EpisodeRef
            {
                Key = episode.SourceId.HasValue
                    ? "tvmaze:" + episode.SourceId.Value
                    : (source ?? "source").ToLowerInvariant() + ":" + (listScope ?? "aired") + ":s" + season + "e" + number,
                Season = season,
                Number = number,
                Title = episode.Title
            };

        private static void Count(SeasonResult season, AirState air, bool available, int? number)
        {
            // A file in the library means the episode is out, whatever the source says about its date.
            if (available) { season.Aired++; season.Available++; }
            else if (air == AirState.Aired)
            {
                season.Aired++;
                season.Missing++;
                if (number.HasValue) season.MissingEpisodes.Add(number.Value);
            }
            else if (air == AirState.Upcoming) season.Upcoming++;
            else season.UnknownDate++;
        }

        private static AirState GetAirState(ExpectedEpisode episode, DateTimeOffset now)
        {
            if (episode.AirTime.HasValue) return episode.AirTime.Value <= now ? AirState.Aired : AirState.Upcoming;
            // A date without a time is only treated as aired once that whole day has passed.
            if (episode.AirDate.HasValue)
                return episode.AirDate.Value.Date < now.UtcDateTime.Date ? AirState.Aired : AirState.Upcoming;
            return AirState.Unknown;
        }

        private static bool SameSpecial(ExpectedEpisode expected, LocalEpisode local)
        {
            if (Normalize(expected.Title).Length == 0 || Normalize(expected.Title) != Normalize(local.Title)) return false;
            var date = expected.AirDate ?? expected.AirTime?.UtcDateTime;
            return !date.HasValue || !local.PremiereDate.HasValue ||
                Math.Abs((local.PremiereDate.Value.UtcDateTime.Date - date.Value.Date).TotalDays) <= 1;
        }

        private static string Normalize(string title) =>
            new string((title ?? "").Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

        private static CompletionState SeasonState(SeasonResult season, AiringStatus airing, bool latest)
        {
            if (season.Missing > 0) return CompletionState.Missing;
            if (season.Unverified > 0 || season.UnknownDate > 0) return CompletionState.Unknown;
            if (season.Aired == 0) return season.Upcoming > 0 ? CompletionState.NotAired : CompletionState.Unknown;
            if (season.Available == 0 && season.Upcoming == 0) return CompletionState.Skipped;
            if (season.Upcoming > 0 || (latest && airing != AiringStatus.Ended)) return CompletionState.UpToDate;
            return CompletionState.Complete;
        }

        private static CompletionState SeriesState(SeriesResult result, int expectedCount, int extras)
        {
            if (result.Missing > 0) return CompletionState.Missing;
            if (expectedCount == 0 || result.Unverified > 0 ||
                result.Seasons.Any(s => s.UnknownDate > 0 && s.State != CompletionState.NotAired))
                return CompletionState.Unknown;
            var aired = result.Seasons.Sum(s => s.Aired);
            if (aired == 0) return result.Upcoming > 0 ? CompletionState.NotAired : CompletionState.Unknown;
            if (result.Upcoming == 0 && result.Seasons.All(s => s.Available == 0)) return CompletionState.Skipped;
            if (result.Upcoming > 0 || result.Airing != AiringStatus.Ended) return CompletionState.UpToDate;
            // Complete needs at least one season the library has in full; accepted gaps alone only make it up to date.
            if (!result.Seasons.Any(s => s.State == CompletionState.Complete && s.Accepted == 0)) return CompletionState.UpToDate;
            // Unlisted Emby episodes mean the source may be incomplete or numbered differently.
            return extras > 0 ? CompletionState.UpToDate : CompletionState.Complete;
        }
    }
}
