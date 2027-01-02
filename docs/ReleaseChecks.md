# Release checks

## Automated

| Check | Where |
|---|---|
| .NET SDK and target framework support | `automation\dotnet-support.ps1` |
| NuGet audit of direct and transitive packages | `automation\dotnet-audit.ps1` |
| Guard tests for both scripts | `automation\tests` |
| Build (warnings are errors) and tests on .NET 8 and .NET 10 | `.github\workflows\dotnet-release-checks.yml` |
| Secret scan of history and files (gitleaks, pinned by checksum) | `.github\workflows\secret-scan.yml` |

The NuGet audit reports known advisories only. It does not cover the libraries Emby Server actually loads at runtime, or
the JavaScript and HTML in the admin page.

## Manual review before a release

The owner's human review of the AI-written code: **ONGOING** (as of 2026-12-31).

- API endpoints stay administrator-only, and the Sonarr key is never returned or logged.
- The admin page inserts library and source text as text, not markup.
- Check the Emby Server version under test and the libraries it ships for advisories.
- On a real server: install, scan, check series and season badges, and check the page in light and dark themes.
- Check the page in English, German and Japanese (set the administrator's Emby display language), and the notice for
  another language. Check badge words for English, German, one right-to-left language and one CJK language, and an
  administrator word, in the preview and on a poster.
- Check a series shown in DVD order and one with files matched by air date or title: the card reason, the episode list
  choice and pinning.
- Ignore and restore a series, including a copy in a second library.
- Accept all and selected gaps of a series, undo one and all, and check the card, state and badges after each rescan.
- Give a series and one of its seasons a WebP poster: after a scan both appear under Artwork without badges, with links
  that open the right items. Replace them with JPEG in Emby, rescan, and check the entries clear and the badges appear.
- Episode sources, on Emby Server 4.9 and 4.11: with missing-episode placeholders shown in Emby, put Emby metadata first
  and check a series with a known gap is **Missing** with source *Emby (TheTVDB)* or *Emby (TheMovieDb)*, and that a
  series without placeholders falls through to the next source with a note. Set one series to each single source and
  back to Automatic. Check that upgrading from an earlier version keeps Sonarr then TVmaze and does not ask for a scan.
  Only then consider turning Emby metadata on by default.
- Notifications: check that the five Episode Compass events appear under Emby's **Settings > Notifications** (and the
  category name renders), and that completed, needs-attention, failed and cancelled scans each send one message. Restart
  Emby during a full scan and check for one interrupted message. Check the two plugin settings switch delivery.
- Settings groups: open and close each group, check the summaries, that a new or invalid field opens its group, and the
  source order controls with keyboard and screen reader.

## Current evidence (0.2.0-beta.5)

Automated only so far: build and tests on .NET 8 and .NET 10 (148 tests), including the control-panel localization
module and catalogs run in a JavaScript engine (Jint, test-only). Not yet checked on a real server: the new matching,
alternate episode lists (live TVmaze data), display-order reasons, ignore list, the translated page, badge words drawn
in a browser, and, new in Beta 5, the source order, Emby metadata as a source, per-series sources, scan notifications
and the grouped settings. The German badge lettering has not been visually reviewed.

## Evidence for 0.1.0

Verified on Emby Server 4.11.0.28 (Windows) with small test media:

- Plugin loads; settings, lock, full and single-series scans, automatic refresh after a library change.
- TVmaze results, and Sonarr results with TVmaze fallback for series not in Sonarr.
- Series poster badges through the server image API.
- Admin page in the light and dark web themes: no horizontal overflow at 320px, no unnamed controls.
- Upgrade, removal and rollback by swapping the DLL; saved settings are unchanged.

The maintainer reports testing the other plugin functions on Windows 10 and 11 (2026-12-31). The owner also reports
that poster badges work on iOS and Apple TV (manual check, not automated).

Known contrast finding: Emby's own theme colours for its primary button and, in the light theme, link buttons are below
WCAG 2.2 AA. The plugin keeps the host styles.

Still to be done:

- Additional client testing: Android, Android TV and other TV clients (iOS and Apple TV are owner-reported as working).
- Button and screen reader usability ([#2](https://github.com/oconnoradv/EmbyEpisodeCompass/issues/2)).

Not verified:

- A large real library, or a Linux or Docker server.
- Emby Server 4.10.3.0 (current stable); 4.11.0.28 is a beta.
- The scheduled trigger actually firing.

Known host findings (Emby Server 4.11.0.28), which a plugin cannot fix; keep Emby Server up to date:

- It ships SkiaSharp 2.88.3, which predates the bundled libwebp fix in 2.88.6 (CVE-2023-4863). The plugin passes only
  JPEG and PNG files to it; Emby's own image handling is unaffected by this.
- It bundles .NET 8.0.34. .NET 8 reached end of support on 2026-11-10. The tests also run on .NET 8 to match it, and
  the support check allows that one out-of-support target (`-HostRuntimeChannel 8.0`).
