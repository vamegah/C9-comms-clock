using System.Collections;
using System.Text.Json;
using Avalonia;
using C9CommsClock.Configuration;
using C9CommsClock.Data;
using C9CommsClock.Service;
using C9CommsClock.UI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace C9CommsClock;

public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        var healthRequested = args.Contains("--health", StringComparer.OrdinalIgnoreCase);
        IHost? host = null;
        ILogger? logger = null;
        AppOptions? options = null;
        HealthReportBuilder? health = null;
        DatasetLoadResult? dataset = null;
        SessionLease? sessionLease = null;
        PlayerViewModel? playerViewModel = null;
        var codeVersion = CodeVersion.Current;
        var dataDirectory = ResolveDataDirectory("data", AppContext.BaseDirectory);

        try
        {
            var commandLine = ParseArguments(args);
            var hostBuilder = CreateHostBuilder(args, AppContext.BaseDirectory);
            host = hostBuilder.Build();
            logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(Program));
            WarnIfLegacyYamlExists(logger, AppContext.BaseDirectory);
            await host.StartAsync();

            options = host.Services.GetRequiredService<IOptions<AppOptions>>().Value;
            dataDirectory = ResolveDataDirectory(options.DataDir, AppContext.BaseDirectory);
            sessionLease = host.Services.GetRequiredService<SessionRecovery>().Acquire(dataDirectory);

            if (commandLine.Smoke)
            {
                await RunSmokeAsync(logger, host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping);
                await host.StopAsync();
                return 0;
            }

            health = new HealthReportBuilder();

            var migrationRunner = host.Services.GetRequiredService<MigrationRunner>();
            await migrationRunner.RunAsync(dataDirectory, host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping);
            health.SetCheck("sqlite_migrations", "pass");

            var datasetLoader = host.Services.GetRequiredService<DatasetLoader>();
            dataset = datasetLoader.Load(dataDirectory, health.SetCheck);

            var auditWriter = host.Services.GetRequiredService<AuditWriter>();
            await auditWriter.AppendDatasetLoadAsync(
                dataDirectory,
                dataset.DatasetId,
                dataset.ModelSha256,
                host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping);

            if (!dataset.ModelConfigured)
            {
                const string reason = "C9-MODEL-001 Model data is missing; design parameters are not configured.";
                health.AddReason(reason);
                logger.LogWarning("{event} {Message}", "C9-MODEL-001", reason);
            }

            if (healthRequested)
            {
                await WriteHealthAsync(dataDirectory, health.Build(options, codeVersion, dataset));
                await host.StopAsync();
                return health.Build(options, codeVersion, dataset).Status == "unready" ? 1 : 0;
            }

            var strings = EnglishStrings.Load(Path.Combine(AppContext.BaseDirectory, "locales", "en.json"));
            var uiViewModel = ActivatorUtilities.CreateInstance<PlayerViewModel>(host.Services, dataset, options, strings);
            playerViewModel = uiViewModel;
            var uiExitCode = AppBuilder.Configure(() => new App(uiViewModel))
                .UsePlatformDetect()
                .LogToTrace()
                .StartWithClassicDesktopLifetime([]);
            await uiViewModel.StopAsync();
            playerViewModel = null;
            await host.StopAsync();
            return uiExitCode;
        }
        catch (CommandLineException exception)
        {
            Console.Error.WriteLine(exception.Message);
            return 2;
        }
        catch (OptionsValidationException exception)
        {
            var message = string.Join("; ", exception.Failures);
            return await HandleConfigurationFailureAsync(healthRequested, "C9-CONFIG-006", message, logger, options, health, dataset, codeVersion);
        }
        catch (Exception exception) when (IsConfigurationFileException(exception))
        {
            var message = exception is JsonException or FormatException
                ? "ConfigPath: JSON configuration could not be loaded."
                : "ConfigPath: configuration file is unreadable or missing.";
            return await HandleConfigurationFailureAsync(healthRequested, "C9-CONFIG-001", message, logger, options, health, dataset, codeVersion);
        }
        catch (FoundationException exception)
        {
            logger?.LogError("{event} {Code} {Message}", exception.Code, exception.Code, exception.Message);
            Console.Error.WriteLine($"{exception.Code} {exception.Message}");

            if (healthRequested)
            {
                health ??= new HealthReportBuilder();
                health.Fail(exception);
                try
                {
                    await WriteHealthAsync(dataDirectory, health.Build(options ?? new AppOptions(), codeVersion, dataset));
                }
                catch (Exception writeException) when (writeException is IOException or UnauthorizedAccessException)
                {
                    Console.Error.WriteLine("C9-IO-001 Health status file could not be written.");
                    return 3;
                }
            }

            return exception.ExitCode;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger?.LogError("{event} {Message}", "C9-IO-001", "A required file operation failed.");
            Console.Error.WriteLine("C9-IO-001 A required file operation failed.");
            if (healthRequested)
            {
                health ??= new HealthReportBuilder();
                health.Fail(new FoundationException("C9-IO-001", 3, "sqlite_migrations", "A required file operation failed."));
                try
                {
                    await WriteHealthAsync(dataDirectory, health.Build(options ?? new AppOptions(), codeVersion, dataset));
                }
                catch (Exception writeException) when (writeException is IOException or UnauthorizedAccessException)
                {
                    Console.Error.WriteLine("C9-IO-001 Health status file could not be written.");
                }
            }

            return 3;
        }
        finally
        {
            if (playerViewModel is not null)
            {
                await playerViewModel.StopAsync();
            }

            sessionLease?.Dispose();
            host?.Dispose();
        }
    }

    public static HostApplicationBuilder CreateHostBuilder(string[] args, string baseDirectory)
    {
        var commandLine = ParseArguments(args);
        var fullBaseDirectory = Path.GetFullPath(baseDirectory);
        var environmentSettings = GetEnvironmentSettings();
        var bootstrapPath = commandLine.Settings.TryGetValue(nameof(AppOptions.ConfigPath), out var cliPath)
            ? cliPath ?? "src/appsettings.json"
            : environmentSettings.TryGetValue(nameof(AppOptions.ConfigPath), out var environmentPath)
                ? environmentPath ?? "src/appsettings.json"
                : "src/appsettings.json";
        var configPath = ResolveConfigPath(bootstrapPath, fullBaseDirectory);

        var builder = new HostApplicationBuilder(new HostApplicationBuilderSettings
        {
            ApplicationName = typeof(Program).Assembly.GetName().Name,
            Args = [],
            ContentRootPath = fullBaseDirectory,
            DisableDefaults = true
        });

        builder.Configuration.Sources.Clear();
        builder.Configuration.AddJsonFile(configPath, optional: false, reloadOnChange: false);
        builder.Configuration.AddInMemoryCollection(environmentSettings);
        builder.Configuration.AddInMemoryCollection(commandLine.Settings);

        builder.Logging.ClearProviders();
        var dataDirectory = ResolveDataDirectory(builder.Configuration[nameof(AppOptions.DataDir)] ?? "data", fullBaseDirectory);
        StructuredLogging.Register(
            builder.Services,
            builder.Configuration[nameof(AppOptions.LogLevel)] ?? "Information",
            dataDirectory);

        builder.Services.AddSingleton<IValidateOptions<AppOptions>, AppOptionsValidator>();
        builder.Services.AddOptions<AppOptions>().Bind(builder.Configuration).ValidateOnStart();
        builder.Services.AddSingleton<MigrationRunner>();
        builder.Services.AddSingleton<DatasetLoader>();
        builder.Services.AddSingleton<AuditWriter>();
        builder.Services.AddSingleton<SessionRecovery>();
        builder.Services.AddSingleton<IRoundTimer, SystemRoundTimer>();
        builder.Services.AddSingleton<RoundController>();
        return builder;
    }

    private static Dictionary<string, string?> GetEnvironmentSettings()
    {
        var settings = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            if (entry.Key is not string key || entry.Value is not string value)
            {
                continue;
            }

            var optionName = key.ToUpperInvariant() switch
            {
                "C9_CONFIG_PATH" => nameof(AppOptions.ConfigPath),
                "C9_DATA_DIR" => nameof(AppOptions.DataDir),
                "C9_LOG_LEVEL" => nameof(AppOptions.LogLevel),
                "C9_KIOSK" => nameof(AppOptions.Kiosk),
                "C9_IPC_ENDPOINT" => nameof(AppOptions.IpcEndpoint),
                "C9_SESSION_IDLE_SEC" => nameof(AppOptions.SessionIdleSec),
                _ => null
            };

            if (optionName is not null)
            {
                settings[optionName] = value;
            }
        }

        return settings;
    }

    private static CommandLineOptions ParseArguments(string[] args)
    {
        var settings = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        var health = false;
        var smoke = false;

        for (var index = 0; index < args.Length; index++)
        {
            var argument = args[index];
            if (string.Equals(argument, "--health", StringComparison.OrdinalIgnoreCase))
            {
                health = true;
                continue;
            }

            if (string.Equals(argument, "--smoke", StringComparison.OrdinalIgnoreCase))
            {
                smoke = true;
                continue;
            }

            if (string.Equals(argument, "--offline", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!argument.StartsWith("--", StringComparison.Ordinal))
            {
                throw new CommandLineException("Usage: C9-CommsClock [--health] [--smoke] [--offline] [--config-path PATH] [--data-dir PATH] [--log-level LEVEL] [--kiosk [BOOL]] [--ipc-endpoint VALUE] [--session-idle-sec SECONDS]");
            }

            var switchValue = argument[2..];
            var separator = switchValue.IndexOf('=');
            var switchName = separator >= 0 ? switchValue[..separator] : switchValue;
            var optionName = switchName.ToLowerInvariant() switch
            {
                "config-path" => nameof(AppOptions.ConfigPath),
                "data-dir" => nameof(AppOptions.DataDir),
                "log-level" => nameof(AppOptions.LogLevel),
                "kiosk" => nameof(AppOptions.Kiosk),
                "ipc-endpoint" => nameof(AppOptions.IpcEndpoint),
                "session-idle-sec" => nameof(AppOptions.SessionIdleSec),
                _ => null
            };
            if (optionName is null)
            {
                throw new CommandLineException($"Usage error: unsupported switch '--{switchName}'.");
            }

            var value = separator >= 0 ? switchValue[(separator + 1)..] : null;
            if (optionName == nameof(AppOptions.Kiosk)
                && value is null
                && (index + 1 >= args.Length || args[index + 1].StartsWith("--", StringComparison.Ordinal)))
            {
                settings[optionName] = bool.TrueString;
                continue;
            }

            if (value is null)
            {
                if (index + 1 >= args.Length || args[index + 1].StartsWith("--", StringComparison.Ordinal))
                {
                    throw new CommandLineException($"Usage error: a value is required for '--{switchName}'.");
                }

                value = args[++index];
            }

            if (string.IsNullOrWhiteSpace(value))
            {
                throw new CommandLineException($"Usage error: a non-empty value is required for '--{switchName}'.");
            }

            settings[optionName] = value;
        }

        return new CommandLineOptions(settings, health, smoke);
    }

    private static string ResolveConfigPath(string configPath, string baseDirectory)
    {
        return Path.GetFullPath(Path.IsPathRooted(configPath) ? configPath : Path.Combine(baseDirectory, configPath));
    }

    private static string ResolveDataDirectory(string dataDirectory, string baseDirectory)
    {
        return Path.GetFullPath(Path.IsPathRooted(dataDirectory) ? dataDirectory : Path.Combine(baseDirectory, dataDirectory));
    }

    private static void WarnIfLegacyYamlExists(ILogger logger, string baseDirectory)
    {
        var candidates = new[]
        {
            Path.Combine(baseDirectory, "config", "app.yaml"),
            Path.Combine(Environment.CurrentDirectory, "config", "app.yaml")
        };

        foreach (var path in candidates.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (File.Exists(path))
            {
                logger.LogWarning("{event} {ConfigPath}", "CONFIG_IGNORED", Path.GetRelativePath(baseDirectory, path));
            }
        }
    }

    private static async Task RunSmokeAsync(ILogger logger, CancellationToken cancellationToken)
    {
        foreach (var state in new[] { "Idle", "ShowState", "Decision", "Reveal", "Idle" })
        {
            logger.LogInformation("{event} {state}", "SMOKE_STATE", state);
            if (state == "Decision")
            {
                await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
            }
        }

        logger.LogInformation("{event}", "SMOKE_COMPLETE");
    }

    private static async Task WriteHealthAsync(string dataDirectory, HealthDocument report)
    {
        Directory.CreateDirectory(dataDirectory);
        var json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(Path.Combine(dataDirectory, "health.json"), json);
    }

    private static bool IsConfigurationFileException(Exception exception)
    {
        return exception is IOException or UnauthorizedAccessException or JsonException or FormatException or InvalidDataException or ArgumentException;
    }

    private static async Task<int> HandleConfigurationFailureAsync(
        bool healthRequested,
        string code,
        string message,
        ILogger? logger,
        AppOptions? options,
        HealthReportBuilder? health,
        DatasetLoadResult? dataset,
        string codeVersion)
    {
        logger?.LogError("{event} {Message}", code, message);
        Console.Error.WriteLine($"{code} {message}");
        if (!healthRequested)
        {
            return 4;
        }

        health ??= new HealthReportBuilder();
        health.FailConfiguration(code, message);
        var fallbackOptions = options ?? new AppOptions();
        var dataDirectory = ResolveDataDirectory(fallbackOptions.DataDir, AppContext.BaseDirectory);
        try
        {
            await WriteHealthAsync(dataDirectory, health.Build(fallbackOptions, codeVersion, dataset, configLoaded: false));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("C9-IO-001 Health status file could not be written.");
            return 3;
        }

        return 4;
    }

    private sealed record CommandLineOptions(
        Dictionary<string, string?> Settings,
        bool Health,
        bool Smoke);

    private sealed class CommandLineException(string message) : Exception(message);
}