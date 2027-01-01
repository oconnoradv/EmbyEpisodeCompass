using System;
using System.Collections.Generic;
using System.Linq;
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

        private static void Set(BaseItem item, MetadataProviders provider, string value)
        {
            if (value == null) item.ProviderIds.Remove(provider.ToString());
            else item.SetProviderId(provider, value);
        }

        public static string Id(BaseItem item) => item.InternalId.ToString();
    }
}
