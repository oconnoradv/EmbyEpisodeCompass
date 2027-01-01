# Security policy

## Supported versions

Only the latest version on the `main` branch is supported.

## Reporting a vulnerability

Report privately through GitHub: open the repository's **Security** tab and choose **Report a vulnerability**. Do not
open a public issue, and do not include real API keys, server addresses or library contents.

This is a volunteer project; expect a first response within about two weeks.

## Scope notes

- All plugin API endpoints require an Emby administrator.
- The Sonarr API key is encrypted on disk and is never returned to the browser. The encryption key is a separate file in
  Emby's `data` folder, so someone who can read the whole program data folder can still recover the API key. A saved key
  is only reused for the URL it was saved with.
- Sonarr requests do not follow redirects.
- The in-plugin problem report only builds a draft GitHub issue; the administrator reviews and submits it. Redaction of
  addresses, paths, keys and series names is pattern based and not a guarantee.
- Emby Server and the libraries it supplies (such as SkiaSharp and its native dependencies) are updated by updating
  Emby Server, not this plugin.
- Badge words drawn by the plugin page (badge languages other than English and German, and administrator words) are sent
  as raw 8-bit grayscale pixels, not as an image file, so the server never decodes an uploaded image. Each word is
  exactly 64 pixels high and at most 640 wide, with at most 40 characters of text; anything else is rejected and the
  bundled word is kept. The words are stored in `badge-words.json` and are drawn only into JPEG and PNG artwork.
- No font files are bundled. English and German badges use the plugin's own stroke lettering.
- The ignore list, accepted gaps and per-series episode-list choices are stored in the plugin's configuration folder and change only
  through administrator-only endpoints: the ignore list and accepted gaps while the settings are unlocked, an episode-list choice while no
  scan is running.
- Alternate episode lists are requested from TVmaze only for series with a numbering mismatch, through the same rate
  limit and cache as other TVmaze requests.
