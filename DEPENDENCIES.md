# Dependency Register — C9 CommsClock

Fixed stack: C# / .NET 8, Avalonia + MVVM, JSON files + SQLite; xUnit, FsCheck, Avalonia.Headless.

## Application runtime — FR-1

Direct dependency: `Microsoft.Extensions.Hosting` 8.0.1 (MIT), for the .NET generic host, configuration, dependency injection, logging and options validation. This version was approved for the FR-1 slice.

The following resolved transitive packages are part of that hosting/configuration graph. All are MIT-licensed and support host lifecycle, configuration providers and binding, dependency injection, logging, or options validation required by FR-1:

| Package | Version |
|---|---:|
| `Microsoft.Extensions.Configuration` | 8.0.0 |
| `Microsoft.Extensions.Configuration.Abstractions` | 8.0.0 |
| `Microsoft.Extensions.Configuration.Binder` | 8.0.2 |
| `Microsoft.Extensions.Configuration.CommandLine` | 8.0.0 |
| `Microsoft.Extensions.Configuration.EnvironmentVariables` | 8.0.0 |
| `Microsoft.Extensions.Configuration.FileExtensions` | 8.0.1 |
| `Microsoft.Extensions.Configuration.Json` | 8.0.1 |
| `Microsoft.Extensions.Configuration.UserSecrets` | 8.0.1 |
| `Microsoft.Extensions.DependencyInjection` | 8.0.1 |
| `Microsoft.Extensions.DependencyInjection.Abstractions` | 8.0.2 |
| `Microsoft.Extensions.Diagnostics` | 8.0.1 |
| `Microsoft.Extensions.Diagnostics.Abstractions` | 8.0.1 |
| `Microsoft.Extensions.FileProviders.Abstractions` | 8.0.0 |
| `Microsoft.Extensions.FileProviders.Physical` | 8.0.0 |
| `Microsoft.Extensions.FileSystemGlobbing` | 8.0.0 |
| `Microsoft.Extensions.Hosting.Abstractions` | 8.0.1 |
| `Microsoft.Extensions.Logging` | 8.0.1 |
| `Microsoft.Extensions.Logging.Abstractions` | 8.0.2 |
| `Microsoft.Extensions.Logging.Configuration` | 8.0.1 |
| `Microsoft.Extensions.Logging.Console` | 8.0.1 |
| `Microsoft.Extensions.Logging.Debug` | 8.0.1 |
| `Microsoft.Extensions.Logging.EventLog` | 8.0.1 |
| `Microsoft.Extensions.Logging.EventSource` | 8.0.1 |
| `Microsoft.Extensions.Options` | 8.0.2 |
| `Microsoft.Extensions.Options.ConfigurationExtensions` | 8.0.0 |
| `Microsoft.Extensions.Primitives` | 8.0.0 |
| `System.Diagnostics.EventLog` | 8.0.1 |

## Test-only dependencies

The following approved packages are used only by `tests/integration/C9-CommsClock.IntegrationTests.csproj`, not by the application runtime:

| Package | Version | License | Purpose |
|---|---:|---|---|
| `Microsoft.NET.Test.Sdk` | 18.13.0 | MIT | Run xUnit integration tests with `dotnet test`. |
| `xunit` | 2.9.3 | Apache-2.0 | FR-1 integration assertions. |
| `xunit.runner.visualstudio` | 3.1.5 | Apache-2.0 | Discover and run xUnit tests with the .NET test platform. |

Resolved test-only transitive packages:
- MIT: `Microsoft.CodeCoverage` 18.13.0, `Microsoft.TestPlatform.ObjectModel` 18.13.0, `Microsoft.TestPlatform.TestHost` 18.13.0.
- Apache-2.0: `xunit.abstractions` 2.0.3, `xunit.analyzers` 1.18.0, `xunit.assert` 2.9.3, `xunit.core` 2.9.3, `xunit.extensibility.core` 2.9.3, `xunit.extensibility.execution` 2.9.3.

## Vulnerability audit

Scanned 2026-12-23 against the configured NuGet source `https://api.nuget.org/v3/index.json`; both commands reported no vulnerable packages, including transitive dependencies:
- `dotnet list C9-CommsClock.csproj package --vulnerable --include-transitive`
- `dotnet list tests/integration/C9-CommsClock.IntegrationTests.csproj package --vulnerable --include-transitive`

Package versions, resolved graphs and license expressions were checked from the restored projects and NuGet package metadata. Re-run the audit when package versions change; this result is not a guarantee against future advisories.
