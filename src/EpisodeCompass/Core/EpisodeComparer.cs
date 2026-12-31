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
            bool includeSpecials, DateTimeOffset now)
        {
            result.Source = expected.Source;
            result.SourceUrl = expected.SourceUrl;
            result.SonarrSlug = expected.SonarrSlug;
            result.Airing = expected.Status;
            result.Seasons = new List<SeasonResult>();
            result.Message = null;

            var wanted = expected.Episodes.Where(e => includeSpecials || !IsSpecial(e)).ToList();
            var numbered = wanted.Where(e => e.Number.HasValue)
                .GroupBy(e => (e.Season, Number: e.Number.Value))
                .ToDictionary(g => g.Key, g => g.OrderBy(e => e.AirTime ?? DateTimeOffset.MaxValue).First());
            var unnumberedExpected = wanted.Where(e => !e.Number.HasValue).ToList();

            var localKeys = new HashSet<(int Season, int Number)>();
            var unnumberedLocal = 0;
            foreach (var episode in local)
            {
                if (!episode.Season.HasValue || !episode.Number.HasValue)
                {
                    if (episode.Season != 0) unnumberedLocal++;
                    continue;
                }
                var end = episode.NumberEnd ?? episode.Number.Value;
                if (end < episode.Number.Value || end - episode.Number.Value > MaxMultiEpisodeSpan) end = episode.Number.Value;
                for (var n = episode.Number.Value; n <= end; n++) localKeys.Add((episode.Season.Value, n));
            }

            // Specials numbering differs widely between sources, so only regular seasons signal numbering conflicts.
            var extras = localKeys.Where(k => k.Season > 0 && !numbered.ContainsKey(k)).ToList();
            var seasons = new SortedDictionary<int, SeasonResult>();
            SeasonResult Season(int number) =>
                seasons.TryGetValue(number, out var s) ? s : seasons[number] = new SeasonResult { Number = number };

            foreach (var pair in numbered.OrderBy(p => p.Key.Season).ThenBy(p => p.Key.Number))
            {
                var season = Season(pair.Key.Season);
                var available = localKeys.Contains(pair.Key);
                Count(season, GetAirState(pair.Value, now), available, pair.Key.Number);
            }

            var localSpecials = local.Where(e => e.Season == 0).ToList();
            foreach (var special in unnumberedExpected)
            {
                var number = IsSpecial(special) ? 0 : special.Season;
                var season = Season(number);
                var available = number == 0 && localSpecials.Any(l => SameSpecial(special, l));
                var air = GetAirState(special, now);
                if (air == AirState.Aired && !available) { season.Aired++; season.Unverified++; }
                else Count(season, air, available, null);
            }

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
                if (reason == null) continue;
                season.Unverified += season.Missing;
                season.Missing = 0;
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
                var latestStarted = seasons.Values.Where(s => s.Aired > 0 || s.Available > 0).Max(s => s.Number);
                foreach (var season in seasons.Values)
                    if (season.Number > latestStarted && season.UnknownDate > 0)
                        season.State = CompletionState.NotAired;
            }

            result.Seasons = seasons.Values.ToList();
            result.Missing = result.Seasons.Sum(s => s.Missing);
            result.Upcoming = result.Seasons.Sum(s => s.Upcoming);
            result.UnknownDate = result.Seasons.Sum(s => s.UnknownDate);
            result.Unverified = result.Seasons.Sum(s => s.Unverified);
            result.State = SeriesState(result, wanted.Count, extras.Count);
            if (wanted.Count == 0) result.Message = "The source lists no episodes.";
            else if (result.Seasons.Any(s => s.Unverified > 0))
                result.Message = "Some episodes could not be verified.";
            else if (result.State == CompletionState.Unknown)
                result.Message = result.UnknownDate > 0
                    ? "Some episodes have no air date, so it cannot be told whether they are missing."
                    : "No episode has aired yet and none is scheduled.";
        }

        private static bool IsSpecial(ExpectedEpisode episode) => episode.IsSpecial || episode.Season == 0;

        private static void Count(SeasonResult season, AirState air, bool available, int? number)
        {
            if (air == AirState.Aired)
            {
                season.Aired++;
                if (available) season.Available++;
                else
                {
                    season.Missing++;
                    if (number.HasValue) season.MissingEpisodes.Add(number.Value);
                }
            }
            // An available episode is never counted as upcoming or undated: the file exists.
            else if (available) season.Available++;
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
            if (result.Upcoming > 0 || result.Airing != AiringStatus.Ended) return CompletionState.UpToDate;
            // Unlisted Emby episodes mean the source may be incomplete or numbered differently.
            return extras > 0 ? CompletionState.UpToDate : CompletionState.Complete;
        }
    }
}
