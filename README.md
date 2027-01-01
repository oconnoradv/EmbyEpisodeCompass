<p align="center">
  <img src="docs/images/banner.gif" alt="EpisodeCompass for Emby" width="480">
</p>

# EpisodeCompass for Emby

**Try it in your browser:** [interactive demo](https://www.oconnoradv.com/episode-compass-for-emby-plugin-demonstration/) (simulation with sample data; nothing to install).<br>
More demos: [My Open-Source Software Demonstrations](https://www.oconnoradv.com/open-source-software-demonstrations/)

A small Emby Server plugin that shows which TV episodes you are missing. It compares the episodes Emby can actually
play with the episodes a source expects, and marks series and seasons on their posters. TV series only.

EpisodeCompass is an independent project. It is not affiliated with Emby, Sonarr or TVmaze.

## What it does

- Lists every series with its status: **Missing**, **Up to date**, **Complete**, **Not aired** or **Unknown**, plus
  whether the show is continuing or ended.
- Shows missing aired episodes and upcoming episodes separately, per series and per season.
- Uses [Sonarr](https://sonarr.tv) (optional) or [TVmaze](https://www.tvmaze.com) for the expected episode list.
- Adds missing/upcoming badges, and optional Continuing/Ended badges, to series and season posters. Original artwork
  is not changed.
- Lists series that need attention (unmatched or unverified) and suggests TVDB/IMDb IDs on request.
- Scans daily on a schedule, on demand for everything or for one series, and about two minutes after episode files are
  added or removed (including for newly added series, once a full scan has completed).
- Resumes an interrupted full scan: one started within 6 hours skips series that were already checked, unless the
  Sonarr URL or specials setting has changed. Failed and unmatched series are always retried.

## Install

Requires Emby Server 4.9 or later (tested on 4.11.0.28).

**Emby dependency: .NET 8.** The plugin runs inside Emby Server on the .NET runtime that Emby bundles (.NET 8.0.34 in
4.11.0.28). Microsoft support for .NET 8 ended on 2026-11-10. Only an Emby Server update can change that runtime;
you do not need to install .NET to use the plugin.

1. Get `EpisodeCompass.dll` from the [releases page](https://github.com/oconnoradv/EmbyEpisodeCompass/releases), or
   build it (below).
2. Copy it into Emby's `plugins` folder and restart Emby Server.
3. Open **Episode Compass** in the Emby menu (administrators only).

After upgrading, restart Emby Server and reload the browser. If the old plugin page still shows, clear the browser
cache.

## Set up

On first install the settings are unlocked. Sonarr is optional; TVmaze is used by default.

| Setting | Notes |
|---|---|
| Sonarr URL | The address you open Sonarr with, for example `http://sonarr.example:8989`, including any URL base. Sonarr v3 API or later. |
| Sonarr API key | From Sonarr under **Settings > General**. Stored on the server and never sent back to the browser. |
| Include specials | Off by default, because specials are often numbered differently between sources. |
| Missing / upcoming badges | Both on by default. Shown as a banner along the bottom of series and season posters and thumbs. |
| Current season only | Off by default: a series poster counts every season. When on, it counts only the latest regular season that has started airing, plus upcoming episodes of later seasons. Older seasons and specials are left out. Season posters and the plugin page are unaffected. |
| Continuing badge | On by default. Shown on series posters only, when the source says the show is continuing. |
| Ended badge | Off by default. Shown on series posters only, when the source says the show has ended. |

Saving locks the settings; use the **Settings** switch to unlock them. **Save** while locked changes nothing and says
so. Messages such as this, save results and errors appear in a highlighted box beside the switch. Starting a scan also
locks them. When a saved
change needs a new scan (Sonarr URL, specials, or a replaced Sonarr key after failures), the **Scan** section opens and
turns orange until a full scan finishes.

### Turning badges off for one series or season

In the **Series** section, clear **Series poster badge** or a season's **Poster badge** to hide the missing and upcoming
badges on that poster (the series choice also covers its Continue Watching thumbnail). Settings must be unlocked.
Hiding the series badge leaves season badges showing, which suits an ended show you are still watching. Continuing and
Ended badges are controlled only by their settings.

The cards on the page use colored borders:

| Card | Color | Meaning |
|---|---|---|
| Settings | Green | Saved and working. |
| Settings | Orange | Not saved yet, or a new optional setting needs a look. |
| Settings | Red | A required value is missing or Sonarr cannot be reached. |
| Scan | Green | A full scan finished in the last 24 hours. |
| Scan | Orange | No full scan in the last 24 hours, the last one failed, or a setting change needs one. |
| Scan | Red | No scheduled scan will run; the card says why. |

The schedule is the **Scan TV series availability** task under Emby's **Scheduled Tasks** (daily at 03:00 by default).

## How episodes are matched

- Series are matched by TVDB or IMDb ID only, never by name. A series without either ID is **Unknown**.
- When Sonarr is configured, series that Sonarr does not have are looked up in TVmaze. If Sonarr cannot be reached or
  rejects the key, the scan fails and says so; it does not silently switch to TVmaze.
- Only episodes Emby has in its library count. Run an Emby library scan after adding files.
- Multi-episode files (for example `S01E02-E03`) count for every episode they cover.
- When Emby and the source appear to number a season differently, the gap is reported as unverified, not missing.
  An episode you have a file for counts as aired. Episodes you do not have that lack an air date are reported as
  unknown, except in a later season of a continuing series that has not
  started yet: with earlier episodes in your library, that season shows as not aired and needs no attention.
- A failed refresh keeps the previous result and shows the error. Badges based on results that failed or are more than
  seven days old are marked stale. Unknown status never gets a badge.

## Series that need attention

Series cards are outlined red when the state is **Unknown** or an ended series is missing episodes, orange when there
are unverified episodes, blue when the series is continuing or has upcoming episodes and green when complete, in that
order of priority. Other series keep a plain outline. The state labels and the Continuing poster badge use the same blue and green.

Choose **Needs attention** under **Show** to list scanned series that are unknown or have unverified episodes, each with
the reason. For a series that could not be matched or is **Unknown**, **Suggest an ID**
looks for a Sonarr series in a folder of the same name, or otherwise searches TVmaze by title. It shows up to three
matches that would change the ID, each with its poster when the source has one.

Every series has a **View in Emby** link, plus **View in Sonarr** and **View in TVmaze** when those sources have it.
Suggested matches have the same Sonarr and TVmaze links. All open in a new window. After upgrading, scan once to get the
links for series already checked against Sonarr.

Check the picture and title, then select **Save … to Emby** (the button names the source and the IDs) and confirm. This
writes the TVDB or IMDb ID to the series in Emby (all merged copies) and scans it again. An old ID that conflicts with
the chosen match is removed. Nothing else is changed; use Emby's **Refresh metadata** to update the title and artwork.
You can also set the ID yourself with **Identify** or **Edit metadata**.

If no suggestion fits, enter a TVmaze show ID or its page address (`https://www.tvmaze.com/shows/…`), select
**Look up**, check the show and select **Match to TVmaze show …**. The plugin remembers this choice and compares the
series with that show, even when Sonarr is configured or the show has no TVDB or IMDb ID. Emby's metadata does not
change. **Remove TVmaze match** on the series card undoes it, as does saving a suggested ID to Emby.

## Privacy

Scanning sends TVDB or IMDb IDs, or a TVmaze ID you chose, to TVmaze (and requests to your Sonarr server, if
configured). **Suggest an ID** also sends that series' title to TVmaze, only when you select it. Your browser then loads
the suggested posters directly from TVmaze, or from the image host Sonarr links to. There is no telemetry.
Settings and results are stored in Emby's `plugins\configurations\EpisodeCompass` folder. The Sonarr API key is stored
there encrypted; the encryption key is `episodecompass.key` in Emby's `data` folder. This protects a copied or shared
settings file, but not against someone who can read both files (including a full server backup), so protect the Emby
program data folder. If the key file is lost, enter the API key again. Use HTTPS if Sonarr is reached over a network you
do not trust.

## Reporting problems

The **Support** card on the plugin page has **Report a problem** and **Request an enhancement**. The plugin prepares a
GitHub issue that you review and submit with your own account; nothing is sent automatically. Problem reports include
version numbers, scan counts and the plugin's recent log lines since the server started. Addresses, paths, keys and
series names are removed from the log lines; addresses, paths and keys are also removed from your description. Redaction
is pattern based, so read the text before submitting. Issues are public; report security problems
[privately](SECURITY.md).

## Limitations

- Badges are drawn on JPEG and PNG artwork only. WebP and other formats keep their original artwork, because the
  WebP decoder in some Emby Server versions has a known vulnerability.
- Posters in Emby clients that cache artwork may update late.
- Home rows that show a series backdrop or an episode still (for example Continue Watching for a series with no Thumb
  image) have no badge.
- Badges rely on Emby's server-side image enhancement; they were verified through the server image API and web app, not
  on TV or mobile clients.

## Build

Requires the .NET SDK 10, plus the .NET 8 runtime for the tests, which run on both .NET 8 and .NET 10.

```powershell
dotnet test tests\EpisodeCompass.Tests\EpisodeCompass.Tests.csproj -c Release
dotnet build src\EpisodeCompass\EpisodeCompass.csproj -c Release
```

The plugin is `src\EpisodeCompass\bin\Release\netstandard2.0\EpisodeCompass.dll`. See
[release checks](docs/ReleaseChecks.md) and the [security policy](SECURITY.md).

## Data attribution

TV data from [TVmaze](https://www.tvmaze.com) is used under the
[Creative Commons Attribution-ShareAlike 4.0](https://creativecommons.org/licenses/by-sa/4.0/) license
([API terms](https://www.tvmaze.com/api#licensing)). The plugin page links to the TVmaze entry for each show it used.

The EpisodeCompass artwork is released under [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/).

## License

The code is released under the [MIT License](LICENSE).

## Support

If this plugin is useful, you can [sponsor the author](https://github.com/sponsors/oconnoradv).
