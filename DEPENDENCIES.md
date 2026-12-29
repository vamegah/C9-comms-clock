# Dependency Register — C9 CommsClock

The project targets C# / .NET 8, JSON fixtures, SQLite, and the approved Avalonia/MVVM UI stack.

## Runtime direct dependencies

| Package | Version | License | Purpose |
|---|---:|---|---|
| `Microsoft.Extensions.Hosting` | 8.0.1 | MIT | Generic host, DI and host lifecycle. |
| `Microsoft.Extensions.Configuration.Json` | 8.0.1 | MIT | Load the approved `appsettings.json` file. |
| `Microsoft.Extensions.Options` | 8.0.2 | MIT | Strongly typed options and startup validation. |
| `Serilog` | 4.0.2 | Apache-2.0 | Structured logging core. |
| `Serilog.Extensions.Hosting` | 8.0.0 | Apache-2.0 | Register Serilog with the generic host. |
| `Serilog.Sinks.File` | 6.0.0 | Apache-2.0 | Date-rolling file log sink. |
| `Serilog.Formatting.Compact` | 3.0.0 | Apache-2.0 | Approved compact JSON formatting package; the Foundation formatter maps the required field names. |
| `Microsoft.Data.Sqlite` | 8.0.34 | MIT | SQLite access for migrations and dataset-load audit rows. |
| `CommunityToolkit.Mvvm` | 8.3.2 | MIT | Observable view models and UI commands. |
| `Avalonia` | 11.1.5 | MIT | Cross-platform UI controls and application foundation. |
| `Avalonia.Desktop` | 11.1.5 | MIT | Desktop platform and classic desktop application lifetime. |
| `Avalonia.Themes.Fluent` | 11.1.5 | MIT | Fluent controls theme for the desktop view. |
| `Tmds.DBus.Protocol` | 0.21.3 | MIT | Patched protocol override for Avalonia.FreeDesktop's vulnerable 0.16.0 minimum; the official `GHSA-xrw6-gwf8-vvr9` advisory identifies 0.21.3 as a fixed backport. |

## Runtime transitive dependencies

Versions below are the restored graph from `dotnet list C9-CommsClock.csproj package --include-transitive`; build-only tooling is identified separately.

| Package(s) | Resolved version(s) | License | Purpose |
|---|---|---|---|
| `Avalonia.FreeDesktop`, `Avalonia.Native`, `Avalonia.Remote.Protocol`, `Avalonia.Skia`, `Avalonia.Win32`, `Avalonia.X11` | 11.1.5 each | MIT | Platform-specific application lifetime, rendering and desktop backend components. |
| `Avalonia.Angle.Windows.Natives` | 2.1.22045.20230930 | BSD-3-Clause | Native ANGLE graphics libraries for the Windows backend. |
| `HarfBuzzSharp`, `HarfBuzzSharp.NativeAssets.Linux`, `HarfBuzzSharp.NativeAssets.macOS`, `HarfBuzzSharp.NativeAssets.WebAssembly`, `HarfBuzzSharp.NativeAssets.Win32` | 7.3.0.2 each | MIT wrapper license; package `THIRD-PARTY-NOTICES.txt` includes upstream component licenses | OpenType text shaping and platform-native assets. |
| `MicroCom.Runtime` | 0.11.0 | MIT | Cross-platform interop support used by Avalonia. |
| `Microsoft.Data.Sqlite.Core` | 8.0.34 | MIT | SQLite ADO.NET provider implementation. |
| `Microsoft.Extensions.Configuration`, `Microsoft.Extensions.Configuration.Abstractions`, `Microsoft.Extensions.Configuration.Binder`, `Microsoft.Extensions.Configuration.CommandLine`, `Microsoft.Extensions.Configuration.EnvironmentVariables`, `Microsoft.Extensions.Configuration.FileExtensions`, `Microsoft.Extensions.Configuration.UserSecrets` | 8.0.0, 8.0.0, 8.0.2, 8.0.0, 8.0.0, 8.0.1, 8.0.1 | MIT | Configuration composition, binding and file/environment providers. |
| `Microsoft.Extensions.DependencyInjection`, `Microsoft.Extensions.DependencyInjection.Abstractions` | 8.0.1, 8.0.2 | MIT | Dependency injection. |
| `Microsoft.Extensions.Diagnostics`, `Microsoft.Extensions.Diagnostics.Abstractions` | 8.0.1, 8.0.1 | MIT | Host diagnostics. |
| `Microsoft.Extensions.FileProviders.Abstractions`, `Microsoft.Extensions.FileProviders.Physical`, `Microsoft.Extensions.FileSystemGlobbing` | 8.0.0, 8.0.0, 8.0.0 | MIT | Configuration file providers and globbing. |
| `Microsoft.Extensions.Hosting.Abstractions` | 8.0.1 | MIT | Generic-host abstractions. |
| `Microsoft.Extensions.Logging`, `Microsoft.Extensions.Logging.Abstractions`, `Microsoft.Extensions.Logging.Configuration`, `Microsoft.Extensions.Logging.Console`, `Microsoft.Extensions.Logging.Debug`, `Microsoft.Extensions.Logging.EventLog`, `Microsoft.Extensions.Logging.EventSource` | 8.0.1, 8.0.2, 8.0.1, 8.0.1, 8.0.1, 8.0.1, 8.0.1 | MIT | Host logging abstractions and providers. |
| `Microsoft.Extensions.Options.ConfigurationExtensions` | 8.0.0 | MIT | Bind configuration to options. |
| `Microsoft.Extensions.Primitives` | 8.0.0 | MIT | Configuration change-token primitives. |
| `Serilog.Extensions.Logging` | 8.0.0 | Apache-2.0 | Microsoft logging bridge for Serilog. |
| `SQLitePCLRaw.bundle_e_sqlite3`, `SQLitePCLRaw.core`, `SQLitePCLRaw.lib.e_sqlite3`, `SQLitePCLRaw.provider.e_sqlite3` | 2.1.13 each | Apache-2.0 | Native SQLite provider and bundled SQLite library. |
| `System.Diagnostics.EventLog` | 8.0.1 | MIT | Transitive host logging support. |
| `System.IO.Pipelines` | 8.0.0 | MIT | Byte-pipeline support for the patched D-Bus protocol dependency. |
| `System.Memory` | 4.5.3 | MIT | Memory primitives used by SQLitePCLRaw. |
| `System.Numerics.Vectors` | 4.5.0 | MIT | Numeric vector types used by the Windows graphics backend. |
| `SkiaSharp`, `SkiaSharp.NativeAssets.Linux`, `SkiaSharp.NativeAssets.macOS`, `SkiaSharp.NativeAssets.WebAssembly`, `SkiaSharp.NativeAssets.Win32` | 2.88.8 each | MIT wrapper license; package `THIRD-PARTY-NOTICES.txt` includes upstream component licenses | 2D rendering engine and platform-native assets. |

## Build-only transitive dependency

| Package | Version | License metadata | Purpose |
|---|---:|---|---|
| `Avalonia.BuildServices` | 0.0.29 | No license expression in its NuGet manifest; this package contains `build`, `buildTransitive` and `tools` assets, not runtime assets. | Avalonia XAML/build support. |

## Test-only dependencies

These packages are confined to `tests/integration/C9-CommsClock.IntegrationTests.csproj`.

| Package | Version | License | Purpose |
|---|---:|---|---|
| `Microsoft.NET.Test.Sdk` | 17.11.2 | MIT | .NET test host and test execution. |
| `xunit` | 2.9.3 | Apache-2.0 | Integration assertions. |
| `xunit.runner.visualstudio` | 2.8.2 | Apache-2.0 | Discover and run xUnit tests. |
| `FsCheck` | 2.16.6 | BSD-3-Clause | Test-only property checking for FR-8 outcome invariants. |
| `FsCheck.Xunit` | 2.16.6 | BSD-3-Clause | xUnit integration for the FR-8 FsCheck properties. |
| `FSharp.Core` | 8.0.403 | MIT | Test-only override of FsCheck's old FSharp.Core dependency; prevents its vulnerable legacy .NET package graph. |
| `Avalonia.Headless.XUnit` | 11.1.5 | MIT | Test-only headless application lifecycle and view assertions for FR-2 and FR-11. |
| `Avalonia.Headless` | 11.1.5 | MIT | Test-only headless platform backend resolved by Avalonia.Headless.XUnit. |

Test-only transitives: `Microsoft.CodeCoverage`, `Microsoft.TestPlatform.ObjectModel`, `Microsoft.TestPlatform.TestHost` 17.11.2 (MIT); `Newtonsoft.Json` 13.0.1 and `System.Reflection.Metadata` 1.6.0 (MIT); `xunit.abstractions` 2.0.3, `xunit.analyzers` 1.18.0, `xunit.assert`, `xunit.core`, `xunit.extensibility.core`, and `xunit.extensibility.execution` 2.9.3 (Apache-2.0). The test project also resolves the runtime graph above.

## Fixture-generator dependency

| Package | Version | License | Purpose |
|---|---:|---|---|
| `numpy` | 2.5.5 | BSD-3-Clause AND 0BSD AND MIT AND Zlib AND CC0-1.0 | Build-time `PCG64` RNG for deterministic fixture generation; pinned in `requirements-fixture.txt`, not used by the application runtime. |

## Vulnerability audit

On 2026-12-25, after the `Tmds.DBus.Protocol` 0.21.3 override, the application, integration-test, IPC-peer, and unit-test NuGet scans reported no vulnerable packages:
- `dotnet list C9-CommsClock.csproj package --vulnerable --include-transitive`
- `dotnet list tests\integration\C9-CommsClock.IntegrationTests.csproj package --vulnerable --include-transitive`
- `dotnet list tests\integration\IpcPeer\C9-CommsClock.IpcPeer.csproj package --vulnerable --include-transitive`
- `dotnet list tests\unit\C9-CommsClock.UnitTests.csproj package --vulnerable --include-transitive`

The initial F3 graph reported High `GHSA-xrw6-gwf8-vvr9` in `Tmds.DBus.Protocol` 0.16.0 via `Avalonia.FreeDesktop` 11.1.5. The official advisory identifies 0.21.3 as a fixed backport; NuGet metadata for 0.21.3 declares MIT and supports .NET 8. The direct override was approved and the final scans resolved 0.21.3 with no vulnerabilities. Advisory: `https://github.com/advisories/GHSA-xrw6-gwf8-vvr9`.

`python -m pip_audit --requirement requirements-fixture.txt` reported `No known vulnerabilities found` on 2026-12-24; F5 added no Python package. These scans are point-in-time results and must be repeated when dependencies change.

## License discrepancy

NuGet package metadata for `Serilog` 4.0.2, `Serilog.Extensions.Hosting` 8.0.0, `Serilog.Sinks.File` 6.0.0, and `Serilog.Formatting.Compact` 3.0.0 declares Apache-2.0. `docs/requirements/03-commsclock.md` §11 lists MIT for those packages. This register records the publisher metadata; the requirements-document discrepancy remains visible for review.
