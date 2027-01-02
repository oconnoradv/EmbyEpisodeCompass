<p align="center">
  <img src="docs/images/banner.svg" alt="Episode Compass" width="100%">
</p>

# EpisodeCompass for Emby

**Try it in your browser:** [interactive demo](https://www.oconnoradv.com/episode-compass-for-emby-plugin-demonstration/) (simulation with sample data; nothing to install).<br>
More demos: [My Open-Source Software Demonstrations](https://www.oconnoradv.com/open-source-software-demonstrations/)

A small Emby Server plugin that shows which TV episodes you are missing. It compares the episodes Emby can actually
play with the episodes a source expects, and marks series and seasons on their posters. TV series only.

EpisodeCompass is an independent project. It is not affiliated with Emby, Sonarr or TVmaze.

## What it does

- Lists every series with its status: **Missing**, **Up to date**, **Complete**, **Not aired**, **Skipped** (every
  episode accepted as a known gap, none in Emby) or **Unknown**, plus
  whether the show is continuing or ended.
- Shows missing aired episodes and upcoming episodes separately, per series and per season.
- Uses [Sonarr](https://sonarr.tv) (optional), [TVmaze](https://www.tvmaze.com) or, when you turn it on, Emby's own
  TheTVDB/TheMovieDb metadata for the expected episode list, in an order you choose and per series if needed.
- Adds missing/upcoming badges, and optional Continuing/Ended badges, to series and season posters. Original artwork
  is not changed.
- Lists series that need attention (unmatched or unverified) and suggests TVDB/IMDb IDs on request.
- Matches files by episode number, then by original air date, then by title, and explains on the series card when a
  match was not by number.
- Reads each series' Emby display order and, for TVmaze, picks a DVD or other alternate episode list when the evidence
  clearly supports it.
- Lets you ignore a series entirely.
- Control panel in English, German and Japanese (Japanese is AI-drafted); poster badges in the language you choose.
- Scans daily on a schedule, on demand for everything or for one series, and about two minutes after episode files are
  added or removed (including for newly added series, once a full scan has completed).
- Resumes an interrupted full scan: one started within 6 hours skips series that were already checked, unless the
  Sonarr URL, specials setting or source order has changed. Failed and unmatched series are always retried.
- Optionally sends scan results through Emby's notification services (see [Notifications](#notifications)).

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

On first install the settings are unlocked. Sonarr is optional; TVmaze is used by default. The settings are grouped
into **Episode sources**, **Poster badges** and **Notifications**. Select a heading to show or hide a group; a closed
group shows a one-line summary. Groups with new or invalid settings open by themselves.

| Setting | Notes |
|---|---|
| Source order | Which sources are used, and in which order. Default: Sonarr (when set up), then TVmaze; Emby metadata is off. See [Episode sources](#episode-sources). |
| Sonarr URL | The address you open Sonarr with, for example `http://sonarr.example:8989`, including any URL base. Sonarr v3 API or later. Used only while Sonarr is on in Source order. |
| Sonarr API key | From Sonarr under **Settings > General**. Stored on the server and never sent back to the browser. |
| Include specials | Off by default, because specials are often numbered differently between sources. |
| Missing / upcoming badges | Both on by default. Shown as a banner along the bottom of series and season posters and thumbs. |
| Current season only | Off by default: a series poster counts every season. When on, it counts only the latest regular season that has started airing, plus upcoming episodes of later seasons. Older seasons and specials are left out. Season posters and the plugin page are unaffected. |
| Continuing badge | On by default. Shown on series posters only, when the source says the show is continuing. |
| Ended badge | Off by default. Shown on series posters only, when the source says the show has ended. |
| Badge language | The language of the words on poster badges, for every user. See below. |
| Notify for full scans | On by default, but nothing is sent until you add the events in Emby. See [Notifications](#notifications). |
| Notify for single-series scans | Off by default. Also covers the automatic refresh after episode files change. |

Saving locks the settings; use the **Settings** switch to unlock them. **Save** while locked changes nothing and says
so. Messages such as this, save results and errors appear in a highlighted box beside the switch. Starting a scan also
locks them. When a saved
change needs a new scan (Sonarr URL, specials, source order, or a replaced Sonarr key after failures), the **Scan**
section opens and
turns orange until a full scan finishes.

### Episode sources

Each series is checked against the first source in **Source order** that has it. A series moves to the next source
only when a source has nothing for it (for example Sonarr does not have the series, or Emby has no placeholders for
it), never after a failure: if Sonarr cannot be reached, the scan fails and says so. The card lists the sources that
were skipped and why. Turn a source off to skip it; with only one source on, every series uses that source.

- **Sonarr**: your Sonarr server. Skipped until a Sonarr URL is set.
- **TVmaze**: the public TVmaze service, including DVD and other alternate episode lists.
- **Emby metadata**: the missing-episode placeholders Emby creates from TheTVDB or TheMovieDb. It needs no network
  access, but it is only as current as Emby's last metadata refresh of the series, and only in the series' display
  order (there are no alternate lists). A series without placeholders is passed to the next source, never reported as
  complete, because Emby's metadata then cannot show whether anything is missing. It is **off by default** while Emby's
  placeholders are checked on more Emby Server versions; to use it, turn it on and move it up.

The **Episode source** choice on a series card makes that series use one source only; it then stays
**Unknown** when that source has nothing for it. **Automatic (source order)** undoes this. A series matched by hand to
a TVmaze show always uses TVmaze, and a series with a pinned TVmaze episode list skips Emby metadata.

Upgrading keeps the previous behaviour (Sonarr, then TVmaze) and does not ask for a new scan. Changing the order does.

### Notifications

Episode Compass can report the end of a scan through the notification services set up in Emby under
**Settings > Notifications** (email, Pushover, the Emby apps and so on). Nothing is sent until you add one or more
Episode Compass events there and choose who receives them:

| Event | Sent when |
|---|---|
| Scan completed | Every series was checked. Includes the number with missing aired episodes. |
| Scan needs attention | The scan finished, but some series could not be refreshed, matched or checked. |
| Scan failed | The scan stopped with an error, for example Sonarr could not be reached. |
| Scan cancelled | The scan was cancelled. |
| Scan interrupted | A full scan did not finish because Emby Server restarted. Sent after the restart. |

In the plugin settings, choose whether full scans (scheduled, or started on the page) and single-series scans
(including the automatic refresh after episode files change) send notifications. Each scan sends at most one message,
with counts only: no series names, addresses or keys. A failed scheduled scan also fails Emby's scheduled task, so
Emby's own task-failure notification still applies.

### Control panel language

The plugin page follows the administrator's Emby display language: German for `de`, Japanese for `ja`, English
otherwise, with a note in your language that the page is shown in English. The Japanese text is AI-drafted and says so,
with a link to report corrections. Server messages are translated where the page knows them and otherwise shown in
English.

### Badge language

Badges are drawn into the shared poster images, so everyone sees the same language; Emby gives image enhancers no
user. The setting lists every Emby display language. English and German use the plugin's own stroke lettering. All
other languages ship only as AI-drafted text (marked **AI-drafted**, with a link to report corrections): when you save,
the plugin page draws the four words (Missing, Upcoming, Continuing, Ended) with your browser's fonts and sends them to
the server as small raw grayscale pixel maps. No font data is bundled, and the server never decodes an uploaded image.
Until a language has been drawn and saved, badges stay in English. If your browser has no font for a script, the page
says so and keeps the previous badges; save again from a browser or device that shows the words.

On a new install the setting suggests your Emby display language (English if it has no badge words) and stays
highlighted until saved. After an upgrade it stays English and is highlighted once. The saved value is used from then
on; if your display language differs, the page only notes it. The preview shows the four badges exactly as the server
draws them, with the count on the right for right-to-left languages. Under **Your own words** you can replace any of the
four words; an empty field uses the bundled word, and a saved word that cannot be used falls back to the bundled word
with an explanation. Posters refresh without a new scan, but some apps keep showing cached artwork for a while.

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
  rejects the key, the scan fails and says so; it does not silently switch to TVmaze. The order of sources can be
  changed, and Emby's own metadata added; see [Episode sources](#episode-sources).
- Only episodes Emby has in its library count. Run an Emby library scan after adding files.
- Multi-episode files (for example `S01E02-E03`) count for every episode they cover.
- Files are matched by season and episode number first. Files whose numbers the source does not list are then matched
  by original air date and finally by title. Unambiguous matches are made first; when a file could be one of several
  episodes (for example two that aired the same day), those episodes are reported as unverified, never as missing or
  complete. Episodes matched by date or title are listed on the card under **Needs attention**.
- The plugin reads each series' Emby display order (Aired, DVD or Absolute). When it differs from the source's order,
  the card says so. Sonarr has no DVD order, and TVmaze has no Absolute list; absolute-order series rely on air-date and
  title matching or your review.
- For TVmaze series whose Emby display order is DVD, or whose numbering conflicts, the plugin checks TVmaze's alternate
  episode lists (DVD release, verbatim order, premieres). It tries the list matching Emby's order first and scores each
  list and the aired order by how many of your files have their number confirmed by title or original air date. It
  switches only with enough evidence and a clear margin, never by the smallest missing count; otherwise it keeps the
  aired order and offers the better list as a one-click suggestion. Episodes an incomplete list leaves out are checked
  against the aired list or reported as unverified. The card shows the choice, for example *TVmaze DVD release
  (Network), automatic, 12 of 12 files confirmed by title or air date*. **Episode list** pins a list, or the aired
  order, for that series; unpinned choices are re-evaluated on every scan and a change is noted on the card. A Sonarr
  series that needs an alternate list uses TVmaze for it, and the card says so.
- When Emby and the source appear to number a season differently, the gap is reported as unverified, not missing.
  An episode you have a file for counts as aired. Episodes you do not have that lack an air date are reported as
  unknown, except in a later season of a continuing series that has not
  started yet: with earlier episodes in your library, that season shows as not aired and needs no attention.
- A failed refresh keeps the previous result and shows the error. Badges based on results that failed or are more than
  seven days old are marked stale. Unknown status never gets a badge.

## Series that need attention

Series cards are outlined red when an ended series is missing episodes, purple when the state is **Unknown** (not matched or could not be checked), orange when there
are unverified episodes or other reasons to review the series (files matched by date or title, or differing episode
orders), blue when the series is continuing or has upcoming episodes and green when complete, in that
order of priority (purple first). Notes about which episode lists were checked, for example that TVmaze does not have the show, are shown on the card for information and do not make it orange. A legend above the series list shows each colour. Ignored series have a dashed outline in the colour of their last result. Other series keep a plain outline. The state labels and the Continuing poster badge use the same blue and green.

Choose **Needs attention** under **Show** to list scanned series that are unknown, have unverified episodes or have
other reasons to review, each with the reason. For a series that could not be matched or is **Unknown**, **Suggest an ID**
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

## Ignoring a series

**Ignore** on a series card (settings unlocked) leaves the series out of scans and removes its poster badges. The
ignore list is stored by Emby item ID and by TVDB and IMDb ID, so it survives a library re-import and also covers
copies of the series in other libraries that share its TVDB or IMDb ID. Choose **Ignored** under **Show** to see
ignored series and **Restore** them; a restored series is scanned again. The list changes only after it has been saved.

## Accepting known gaps

When a series will never be complete (for example a lost or unreleased episode), open **Accept these gaps** on its card
(settings unlocked) and accept all listed missing episodes or only the ones you select. Accepted episodes no longer count
as missing or appear in badges. A season whose only gaps are accepted shows as complete, with the number accepted. An
ended series shows as **Complete** only if at least one season is in Emby in full, without accepted gaps; otherwise it
shows as **Up to date**. A season (or series) with none of its episodes in Emby, all of them accepted and none upcoming,
shows as **Skipped** instead. The series is
still scanned, and any other missing episode, including one that airs later, is still reported. The card shows how many
gaps are accepted and lists them; **Undo** removes one and **Undo all** removes them all. Acceptance is stored per
episode, by TVmaze episode ID (the same in TVmaze's alternate lists) or otherwise by source, episode list and
season/episode number, under the same series keys as the ignore list, so it survives a library re-import and restarts.
A change of source therefore never silently accepts a different episode. An accepted episode that later appears in Emby
is dropped from the list. Only episodes reported as missing can be accepted, not unverified ones.

## Artwork without badges

Badges are drawn only on JPEG and PNG images, because the WebP decoder in some Emby Server versions has a known
vulnerability (CVE-2023-4863). Each scan checks the poster (Primary) and thumb of the series and its seasons by reading
the first bytes of each local image file, not its extension, and never decodes it. **Show > Artwork without badges**
lists series with an image in another format (for example WebP, AVIF or GIF); the card names each image and its
format, with a **View in Emby** link. To show badges, open the item in Emby, choose **Edit images**, replace the image
with a JPEG or PNG image, then scan the series; the entry clears after that scan. The plugin never changes artwork
itself. Images Emby has not saved locally are not checked.

## Privacy

Scanning sends TVDB or IMDb IDs, or a TVmaze ID you chose, to TVmaze (and requests to your Sonarr server, if
configured). For series with a numbering mismatch it also asks TVmaze for that show's alternate episode lists, using the
same rate limiting and cache. **Suggest an ID** also sends that series' title to TVmaze, only when you select it. Your browser then loads
the suggested posters directly from TVmaze, or from the image host Sonarr links to. There is no telemetry.
Emby metadata, when turned on, is read from Emby's own library; the plugin sends nothing for it. Notifications contain
counts only and are delivered by the Emby notification services you configure.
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
  WebP decoder in some Emby Server versions has a known vulnerability. Such artwork is listed under **Artwork without
  badges** (see below).
- Posters in Emby clients that cache artwork may update late.
- Home rows that show a series backdrop or an episode still (for example Continue Watching for a series with no Thumb
  image) have no badge.
- Badges rely on Emby's server-side image enhancement. They were verified through the server image API and web app;
  the owner reports they work on iOS and Apple TV (manual check, not automated). Android, Android TV and other TV
  clients are untested.
- Badge words other than English and German, and the Japanese control panel, are AI-drafted and have not been reviewed
  by native speakers. Please report corrections through **Support**.
- Emby metadata as a source and the scan notifications have not yet been checked on a real Emby Server. Whether Emby
  keeps missing-episode placeholders depends on its library settings and version; without them the source is skipped.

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
