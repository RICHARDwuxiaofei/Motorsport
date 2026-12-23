# Third-party inventory

This project is licensed under [MIT + NO CLAUDE License (MITNC-1.0)](../LICENSE). This page records third-party dependency provenance. Keep upstream notices when distributing builds. No commercial plugin SDK or game binary is included.

## Runtime and build

| Package | License | Use |
| --- | --- | --- |
| [.NET SDK and ASP.NET Core](https://github.com/dotnet/aspnetcore) | MIT, bundled third-party notices | Windows service, SDK pinned in global.json |
| [Microsoft.Data.Sqlite and Core](https://github.com/dotnet/efcore) | MIT | Local WAL database |
| [SQLitePCLRaw](https://github.com/ericsink/SQLitePCL.raw) core, provider, bundle and native package | Apache-2.0, SQLite engine public domain | SQLite distribution |
| [Parquet.Net](https://www.nuget.org/packages/Parquet.Net/6.1.0) | MIT | Columnar export |
| [CommunityToolkit.HighPerformance](https://github.com/CommunityToolkit/dotnet), [RecyclableMemoryStream](https://github.com/microsoft/Microsoft.IO.RecyclableMemoryStream) | MIT | Parquet buffers |
| [K4os LZ4](https://github.com/MiloszKrajewski/K4os.Compression.LZ4/blob/master/LICENSE), [ZstdSharp.Port](https://github.com/oleg-st/ZstdSharp) | MIT | Parquet codecs |
| [Snappier](https://github.com/brantburnett/Snappier) | BSD-3-Clause | Parquet codec |
| [React, React DOM, Scheduler](https://github.com/facebook/react), [GridStack](https://github.com/gridstack/gridstack.js), [uPlot](https://github.com/leeoniya/uPlot) | MIT | View, layout and charts |
| [JetBrains Mono](https://github.com/JetBrains/JetBrainsMono), [Barlow Condensed](https://github.com/jpt/barlow) via Fontsource | OFL-1.1 | Self-hosted UI fonts, unmodified |
| [Lucide React](https://github.com/lucide-icons/lucide) | ISC and MIT for inherited glyphs | UI icons |

The web build collects the original copyright and license notices from installed runtime packages into wwwroot/web-notices.txt. It is available at the local /notices endpoint. No font CDN or remote script is used.

The authoritative resolved versions and integrity values are the per-project packages.lock.json files and the web package-lock.json. The Vite build graph includes MIT, Apache-2.0, ISC, BSD-3-Clause and MPL-2.0 packages. Lightning CSS and platform packages are unmodified build tools under MPL-2.0. Playwright and TypeScript are Apache-2.0 development tools. Gitleaks is an external MIT tool. These tools do not ship as client dependencies.

## Interoperability

SimHub and the games remain third-party, separately installed software. Build any optional bridge against the user's local references. Never package vendor libraries, installation files or sample projects. See the [source assessment](research/telemetry-sources.md) for implementation references and excluded code.
