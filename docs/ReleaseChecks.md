# Release checks

## Automated

| Check | Where |
|---|---|
| .NET SDK and target framework support | `automation\dotnet-support.ps1` |
| NuGet audit of direct and transitive packages | `automation\dotnet-audit.ps1` |
| Guard tests for both scripts | `automation\tests` |
| Build (warnings are errors) and tests | `.github\workflows\dotnet-release-checks.yml` |
| Secret scan of history and files (gitleaks, pinned by checksum) | `.github\workflows\secret-scan.yml` |

The NuGet audit reports known advisories only. It does not cover the libraries Emby Server actually loads at runtime, or
the JavaScript and HTML in the admin page.

## Manual review before a release

- API endpoints stay administrator-only, and the Sonarr key is never returned or logged.
- The admin page inserts library and source text as text, not markup.
- Check the Emby Server version under test and the libraries it ships for advisories.
- On a real server: install, scan, check series and season badges, and check the page in light and dark themes.

## Current evidence (0.1.0)

Verified on Emby Server 4.11.0.28 (Windows) with small test media:

- Plugin loads; settings, lock, full and single-series scans, automatic refresh after a library change.
- TVmaze results, and Sonarr results with TVmaze fallback for series not in Sonarr.
- Series poster badges through the server image API.

Not verified:

- A large real library, or a Linux or Docker server.
- TV and mobile clients.
- The scheduled trigger actually firing.

Known host finding: Emby Server 4.11.0.28 ships SkiaSharp 2.88.3, which predates the bundled libwebp fix in 2.88.6
(CVE-2023-4863). A plugin cannot replace it; keep Emby Server up to date.
