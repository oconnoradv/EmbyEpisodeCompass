# Security policy

## Supported versions

Only the latest version on the `main` branch is supported.

## Reporting a vulnerability

Report privately through GitHub: open the repository's **Security** tab and choose **Report a vulnerability**. Do not
open a public issue, and do not include real API keys, server addresses or library contents.

This is a volunteer project; expect a first response within about two weeks.

## Scope notes

- All plugin API endpoints require an Emby administrator.
- The Sonarr API key is stored unencrypted in the Emby data folder and is never returned to the browser. A saved key is
  only reused for the URL it was saved with.
- Sonarr requests do not follow redirects.
- The in-plugin problem report only builds a draft GitHub issue; the administrator reviews and submits it. Redaction of
  addresses, paths, keys and series names is pattern based and not a guarantee.
- Emby Server and the libraries it supplies (such as SkiaSharp and its native dependencies) are updated by updating
  Emby Server, not this plugin.
