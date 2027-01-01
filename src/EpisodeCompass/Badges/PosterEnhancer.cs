using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using EpisodeCompass.Core;
using EpisodeCompass.Server;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Drawing;
using MediaBrowser.Model.Entities;

namespace EpisodeCompass.Badges
{
    public sealed class BadgeSpec
    {
        private static readonly TimeSpan StaleAfter = TimeSpan.FromDays(7);

        public const string Continuing = "CONTINUING";
        public const string Ended = "ENDED";

        public int Missing { get; set; }
        public int Upcoming { get; set; }
        public bool Stale { get; set; }
        /// <summary><see cref="Continuing"/> or <see cref="Ended"/> on series posters when enabled; otherwise null.</summary>
        public string Airing { get; set; }
        /// <summary>The words to draw; null draws the built-in English lettering.</summary>
        public BadgeWordSet Words { get; set; }

        public bool IsEmpty => Missing == 0 && Upcoming == 0 && Airing == null;
        // Bump the prefix when the badge layout changes so Emby re-renders cached posters.
        public string CacheKey => "ec5|m=" + Missing + "|u=" + Upcoming + "|s=" + (Stale ? 1 : 0) +
            (Airing == null ? "" : "|a=" + Airing) + "|" + (Words?.CacheKey ?? "l=en");

        /// <summary>
        /// Returns null when there is nothing to show; unknown status never gets a badge.
        /// <paramref name="hideCounts"/> turns off the missing and upcoming badges for this poster.
        /// </summary>
        public static BadgeSpec For(SeriesResult result, int? season, Settings settings, DateTimeOffset now,
            bool hideCounts = false, BadgeWordSet words = null)
        {
            if (result == null) return null;
            var missing = result.Missing;
            var upcoming = result.Upcoming;
            if (season.HasValue)
            {
                var match = result.Seasons.FirstOrDefault(s => s.Number == season.Value);
                if (match == null) return null;
                missing = match.Missing;
                upcoming = match.Upcoming;
            }
            else if (settings.SeriesBadgeCurrentSeasonOnly)
            {
                // The current season is the latest one that has started airing. Later, unaired seasons
                // can only add upcoming episodes.
                var current = result.Seasons.Where(s => s.Number > 0 && s.Aired > 0)
                    .Select(s => s.Number).DefaultIfEmpty(1).Max();
                var counted = result.Seasons.Where(s => s.Number >= current).ToList();
                missing = counted.Sum(s => s.Missing);
                upcoming = counted.Sum(s => s.Upcoming);
            }
            var spec = new BadgeSpec
            {
                Missing = settings.ShowMissingBadges && !hideCounts ? missing : 0,
                Upcoming = settings.ShowUpcomingBadges && !hideCounts ? upcoming : 0,
                Airing = season.HasValue ? null
                    : result.Airing == AiringStatus.Continuing && settings.ShowContinuingBadge ? Continuing
                    : result.Airing == AiringStatus.Ended && settings.ShowEndedBadge ? Ended
                    : null,
                Words = words,
                Stale = result.Error != null || !result.LastSuccess.HasValue || now - result.LastSuccess.Value > StaleAfter
            };
            return spec.IsEmpty ? null : spec;
        }
    }

    /// <summary>
    /// Adds badges to a cached copy of series and season posters and thumbs. Original artwork is never modified.
    /// Backdrops are left alone because Emby also shows them as page backgrounds.
    /// </summary>
    public class PosterEnhancer : IImageEnhancer
    {
        public MetadataProviderPriority Priority => MetadataProviderPriority.Last;

        public bool Supports(BaseItem item, ImageType imageType) =>
            (imageType == ImageType.Primary || imageType == ImageType.Thumb) && SpecFor(item) != null;

        public string GetConfigurationCacheKey(BaseItem item, ImageType imageType) => SpecFor(item)?.CacheKey ?? "";

        public ImageSize GetEnhancedImageSize(BaseItem item, ImageType imageType, int imageIndex, ImageSize originalImageSize) =>
            originalImageSize;

        public EnhancedImageInfo GetEnhancedImageInfo(BaseItem item, string inputFile, ImageType imageType, int imageIndex) =>
            new EnhancedImageInfo { RequiresTransparency = false };

        public Task EnhanceImageAsync(BaseItem item, string inputFile, string outputFile, ImageType imageType, int imageIndex)
        {
            var spec = SpecFor(item);
            if (spec == null) File.Copy(inputFile, outputFile, true);
            else BadgeRenderer.Render(inputFile, outputFile, spec);
            return Task.CompletedTask;
        }

        private static BadgeSpec SpecFor(BaseItem item)
        {
            var plugin = Plugin.Instance;
            if (plugin == null) return null;
            try
            {
                if (item is Series) return SpecFor(plugin, EmbyLibrary.Id(item), null);
                if (item is Season season && season.IndexNumber.HasValue)
                    return SpecFor(plugin, season.SeriesId.ToString(), season.IndexNumber);
                return null;
            }
            catch (InvalidDataException) { return null; }
        }

        private static BadgeSpec SpecFor(Plugin plugin, string seriesId, int? season)
        {
            var result = plugin.Results.Find(seriesId);
            if (result == null || plugin.Ignored.ContainsIds(result.ItemIds.Concat(new[] { seriesId }))) return null;
            var settings = plugin.Settings.Read();
            return BadgeSpec.For(result, season, settings, DateTimeOffset.UtcNow,
                plugin.BadgeOverrides.IsHidden(result.ItemIds, season), plugin.BadgeWords.For(settings.BadgeLanguage));
        }
    }
}
