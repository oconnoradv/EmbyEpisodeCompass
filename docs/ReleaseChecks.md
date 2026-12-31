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

The owner's human review of the AI-written code is complete (recorded 2026-12-31).

- API endpoints stay administrator-only, and the Sonarr key is never returned or logged.
- The admin page inserts library and source text as text, not markup.
- Check the Emby Server version under test and the libraries it ships for advisories.
- On a real server: install, scan, check series and season badges, and check the page in light and dark themes.

## Current evidence (0.1.0)

Verified on Emby Server 4.11.0.28 (Windows) with small test media:

- Plugin loads; settings, lock, full and single-series scans, automatic refresh after a library change.
- TVmaze results, and Sonarr results with TVmaze fallback for series not in Sonarr.
- Series poster badges through the server image API.
- Admin page in the light and dark web themes: no horizontal overflow at 320px, no unnamed controls.
- Upgrade, removal and rollback by swapping the DLL; saved settings are unchanged.

The maintainer reports testing the other plugin functions on Windows 10 and 11 (2026-12-31).

Known contrast finding: Emby's own theme colours for its primary button and, in the light theme, link buttons are below
WCAG 2.2 AA. The plugin keeps the host styles.

Still to be done:

- Additional client testing, including TV and mobile clients.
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
