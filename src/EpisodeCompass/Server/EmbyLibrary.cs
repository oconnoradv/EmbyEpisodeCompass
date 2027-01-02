using System;
using System.Collections.Generic;
using System.Linq;
using EpisodeCompass.Badges;
using EpisodeCompass.Core;
using EpisodeCompass.Providers;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;

namespace EpisodeCompass.Server
{
    internal sealed class EmbyLibrary : ILocalLibrary
    {
        private readonly ILibraryManager libraryManager;

        public EmbyLibrary(ILibraryManager libraryManager) { this.libraryManager = libraryManager; }

        public IReadOnlyList<LocalSeries> GetSeries()
        {
            var items = libraryManager.GetItemList(new InternalItemsQuery
            {
                IncludeItemTypes = new[] { nameof(Series) },
                Recursive = true
            }).OfType<Series>();

            var series = items.Select(item => new LocalSeries
            {
                ItemId = Id(item),
                ItemIds = new List<string> { Id(item) },
                Name = item.Name,
                Ids = new ExternalIds(item.GetProviderId(MetadataProviders.Tvdb), item.GetProviderId(MetadataProviders.Imdb)),
                Folder = SonarrClient.FolderName(item.Path),
                Year = item.ProductionYear,
                DisplayOrder = Order(item.DisplayOrder)
            });
            return Merge(series);
        }

        private static EpisodeOrder Order(SeriesDisplayOrder order)
        {
            switch (order)
            {
                case SeriesDisplayOrder.Dvd: return EpisodeOrder.Dvd;
                case SeriesDisplayOrder.Absolute: return EpisodeOrder.Absolute;
                default: return EpisodeOrder.Aired;
            }
        }

        /// <summary>Combines library copies of the same show so their episodes count together.</summary>
        internal static IReadOnlyList<LocalSeries> Merge(IEnumerable<LocalSeries> series)
        {
            var merged = new List<LocalSeries>();
            foreach (var group in series.GroupBy(s => s.Ids.Any ? s.Ids.Tvdb?.ToString() ?? s.Ids.Imdb : "item:" + s.ItemId))
            {
                var copies = group.OrderBy(s => long.TryParse(s.ItemId, out var id) ? id : long.MaxValue).ToList();
                var first = copies[0];
                if (copies.Any(c => c.Ids.Conflicts(first.Ids) || copies.Any(d => c.Ids.Conflicts(d.Ids))))
                {
                    merged.AddRange(copies);
                    continue;
                }
                first.ItemIds = copies.SelectMany(c => c.ItemIds).ToList();
                if (copies.Any(c => c.DisplayOrder != first.DisplayOrder)) first.DisplayOrder = EpisodeOrder.Other;
                first.Ids = new ExternalIds(copies.Select(c => c.Ids.Tvdb).FirstOrDefault(v => v.HasValue)?.ToString(),
                    copies.Select(c => c.Ids.Imdb).FirstOrDefault(v => v != null));
                merged.Add(first);
            }
            return merged.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        public IReadOnlyList<LocalEpisode> GetEpisodes(LocalSeries series)
        {
            var items = libraryManager.GetItemList(new InternalItemsQuery
            {
                IncludeItemTypes = new[] { nameof(Episode) },
                Recursive = true,
                IsVirtualItem = false,
                AncestorIds = series.ItemIds.Select(long.Parse).ToArray()
            }).OfType<Episode>();

            return items.Where(e => !e.IsVirtualItem && e.LocationType != LocationType.Virtual && !string.IsNullOrEmpty(e.Path))
                .Select(e => new LocalEpisode
                {
                    Season = e.ParentIndexNumber,
                    Number = e.IndexNumber,
                    NumberEnd = e.IndexNumberEnd,
                    PremiereDate = e.PremiereDate,
                    Title = e.Name
                }).ToList();
        }

        public EmbyMetadata GetMetadata(LocalSeries series)
        {
            var ancestors = series.ItemIds.Select(long.Parse).ToArray();
            var copies = ancestors.Select(id => libraryManager.GetItemById(id)).OfType<Series>().ToList();
            var placeholders = libraryManager.GetItemList(new InternalItemsQuery
            {
                IncludeItemTypes = new[] { nameof(Episode) },
                Recursive = true,
                IsVirtualItem = true,
                AncestorIds = ancestors
            }).OfType<Episode>()
                .Where(e => (e.IsVirtualItem || e.LocationType == LocationType.Virtual) && e.ParentIndexNumber.HasValue && e.IndexNumber.HasValue)
                .Select(e => new ExpectedEpisode
                {
                    Season = e.ParentIndexNumber.Value,
                    Number = e.IndexNumber,
                    // Emby keeps the premiere date without a reliable time, so it counts as aired once that day has passed.
                    AirDate = e.PremiereDate?.UtcDateTime.Date,
                    Title = e.Name,
                    IsSpecial = e.ParentIndexNumber == 0
                }).ToList();

            var statuses = copies.Select(c => c.Status).Where(s => s.HasValue).Select(s => s.Value).Distinct().ToList();
            var refreshed = copies.Select(c => c.DateLastRefreshed).Where(d => d > DateTimeOffset.MinValue).ToList();
            return new EmbyMetadata
            {
                Placeholders = placeholders,
                Status = statuses.Count != 1 ? AiringStatus.Unknown
                    : statuses[0] == SeriesStatus.Ended ? AiringStatus.Ended : AiringStatus.Continuing,
                Provider = copies.Any(c => !string.IsNullOrEmpty(c.GetProviderId(MetadataProviders.Tvdb))) ? "TheTVDB"
                    : copies.Any(c => !string.IsNullOrEmpty(c.GetProviderId(MetadataProviders.Tmdb))) ? "TheMovieDb" : null,
                Refreshed = refreshed.Count == 0 ? (DateTimeOffset?)null : refreshed.Min()
            };
        }

        public void SetProviderIds(IReadOnlyCollection<string> itemIds, ExternalIds ids)
        {
            foreach (var itemId in itemIds)
            {
                var item = libraryManager.GetItemById(long.Parse(itemId)) as Series;
                if (item == null) continue;
                Set(item, MetadataProviders.Tvdb, ids.Tvdb?.ToString());
                Set(item, MetadataProviders.Imdb, ids.Imdb);
                item.UpdateToRepository(ItemUpdateType.MetadataEdit);
            }
        }

        private static readonly ImageType[] BadgedTypes = { ImageType.Primary, ImageType.Thumb };

        public IReadOnlyList<ArtworkIssue> GetUnbadgeableArtwork(LocalSeries series)
        {
            var ancestors = series.ItemIds.Select(long.Parse).ToArray();
            var items = ancestors.Select(id => libraryManager.GetItemById(id)).OfType<Series>().Cast<BaseItem>()
                .Concat(libraryManager.GetItemList(new InternalItemsQuery
                {
                    IncludeItemTypes = new[] { nameof(Season) },
                    Recursive = true,
                    AncestorIds = ancestors
                }).OfType<Season>());

            var issues = new List<ArtworkIssue>();
            foreach (var item in items)
            {
                var season = (item as Season)?.IndexNumber;
                if (item is Season && !season.HasValue) continue;
                foreach (var type in BadgedTypes)
                {
                    var image = item.GetImageInfo(type, 0);
                    // Remote images have no local file; Emby downloads them before they are shown.
                    var format = image == null ? null : ArtworkFormat.Detect(image.Path);
                    if (format == null || ArtworkFormat.CanBadge(format)) continue;
                    issues.Add(new ArtworkIssue { ItemId = Id(item), Season = season, ImageType = type.ToString(), Format = format });
                }
            }
            return issues.OrderBy(i => i.Season ?? -1).ThenBy(i => i.ImageType, StringComparer.Ordinal).ToList();
        }

        private static void Set(BaseItem item, MetadataProviders provider, string value)
        {
            if (value == null) item.ProviderIds.Remove(provider.ToString());
            else item.SetProviderId(provider, value);
        }

        public static string Id(BaseItem item) => item.InternalId.ToString();
    }
}
