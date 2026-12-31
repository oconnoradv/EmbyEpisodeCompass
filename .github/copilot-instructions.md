# Repository instructions

- This repository is public. Never commit secrets, private server names or addresses, or private handoff content.
- Cross-workstation session handoffs are kept in the private repository `oconnoradv/copilot-handoffs`. Follow that
  repository's README; if you cannot access it, say so instead of recreating notes here.
- Build and test: `dotnet test tests\EpisodeCompass.Tests\EpisodeCompass.Tests.csproj -c Release`.
- Tests must run on both .NET 8 (Emby's bundled runtime) and .NET 10.
- Only `EpisodeCompass.dll` is deployed; all package references are supplied by Emby Server at runtime.
- Never report a series or season as missing or complete when the data cannot establish it.
