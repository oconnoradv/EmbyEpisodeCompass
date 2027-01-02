using System;
using System.IO;
using EpisodeCompass.Providers;
using EpisodeCompass.Server;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Drawing;
using MediaBrowser.Model.Logging;
using MediaBrowser.Model.Plugins;
using System.Collections.Generic;

namespace EpisodeCompass
{
    public sealed class Plugin : BasePlugin, IHasWebPages, IHasThumbImage, IDisposable
    {
        public Plugin(IApplicationPaths paths, ILibraryManager libraryManager, ILogManager logManager)
        {
            var folder = Path.Combine(paths.PluginConfigurationsPath, "EpisodeCompass");
            Logger = logManager.GetLogger(Name);
            Settings = new SettingsStore(Path.Combine(folder, "settings.json"),
                Path.Combine(paths.DataPath, "episodecompass.key"));
            Results = new ResultStore(Path.Combine(folder, "results.json"));
            BadgeOverrides = new BadgeOverrides(Path.Combine(folder, "badge-overrides.json"));
            TvMazeIds = new TvMazeIds(Path.Combine(folder, "tvmaze-ids.json"));
            Ignored = new IgnoreList(Path.Combine(folder, "ignored.json"));
            EpisodeLists = new EpisodeListPins(Path.Combine(folder, "episode-lists.json"));
            AcceptedGaps = new AcceptedGaps(Path.Combine(folder, "accepted-gaps.json"));
            SeriesSources = new SeriesSources(Path.Combine(folder, "series-sources.json"));
            Notifications = new NotificationLog(Path.Combine(folder, "notifications.json"));
            BadgeWords = new Badges.BadgeWordStore(Path.Combine(folder, "badge-words.json"));
            Library = new EmbyLibrary(libraryManager);
            TvMaze = new TvMazeClient();
            Scans = new ScanService(Library, Settings, Results, TvMaze,
                s => new SonarrClient(s.SonarrUrl, s.SonarrApiKey), () => DateTimeOffset.UtcNow,
                message => { Logger.Warn(message); Diagnostics.Add("WARN", message); },
                message => Diagnostics.Add("INFO", message), TvMazeIds, Ignored, EpisodeLists, AcceptedGaps, SeriesSources);
            Instance = this;
        }

        public static Plugin Instance { get; private set; }

        public override Guid Id => new Guid("6f0b9a4e-3c5a-4a36-9a87-2d7c1e5f8b21");
        public override string Name => "EpisodeCompass";
        public override string Description => "Shows which aired TV episodes are missing from your library and what is coming next.";

        internal ILogger Logger { get; }
        internal Core.DiagnosticLog Diagnostics { get; } = new Core.DiagnosticLog();
        internal SettingsStore Settings { get; }
        internal SettingsLock SettingsLock { get; } = new SettingsLock();
        internal ResultStore Results { get; }
        internal BadgeOverrides BadgeOverrides { get; }
        internal TvMazeIds TvMazeIds { get; }
        internal IgnoreList Ignored { get; }
        internal EpisodeListPins EpisodeLists { get; }
        internal AcceptedGaps AcceptedGaps { get; }
        internal SeriesSources SeriesSources { get; }
        internal NotificationLog Notifications { get; }
        internal Badges.BadgeWordStore BadgeWords { get; }
        internal TvMazeClient TvMaze { get; }
        internal ILocalLibrary Library { get; }
        internal ScanService Scans { get; }

        public ImageFormat ThumbImageFormat => ImageFormat.Gif;

        public Stream GetThumbImage() => GetType().Assembly.GetManifestResourceStream("EpisodeCompass.Resources.thumb.gif");

        public IEnumerable<PluginPageInfo> GetPages()
        {
            return new[]
            {
                new PluginPageInfo
                {
                    Name = "EpisodeCompass",
                    DisplayName = "Episode Compass",
                    EmbeddedResourcePath = "EpisodeCompass.Configuration.configPage.html",
                    IsMainConfigPage = true,
                    EnableInMainMenu = true,
                    MenuIcon = ReadMenuIcon()
                },
                new PluginPageInfo
                {
                    Name = "EpisodeCompassJs",
                    EmbeddedResourcePath = "EpisodeCompass.Configuration.configPage.js"
                },
                new PluginPageInfo
                {
                    Name = "EpisodeCompassLocalizationJs",
                    EmbeddedResourcePath = "EpisodeCompass.Configuration.Localization.localization.js"
                },
                new PluginPageInfo
                {
                    Name = "EpisodeCompassDeJs",
                    EmbeddedResourcePath = "EpisodeCompass.Configuration.Catalogs.de.js"
                },
                new PluginPageInfo
                {
                    Name = "EpisodeCompassJaJs",
                    EmbeddedResourcePath = "EpisodeCompass.Configuration.Catalogs.ja.js"
                }
            };
        }

        public void Dispose() => Scans.Dispose();

        private string ReadMenuIcon()
        {
            using (var reader = new StreamReader(GetType().Assembly.GetManifestResourceStream("EpisodeCompass.Resources.menuicon.svg")))
                return reader.ReadToEnd().Trim().Replace("<svg ", "<svg width=\"1em\" height=\"1em\" aria-hidden=\"true\" ");
        }
    }
}
