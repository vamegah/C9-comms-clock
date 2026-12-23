using System.Text.Json;
using System.Text.Json.Serialization;
using C9CommsClock.Configuration;
using C9CommsClock.Core;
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
        var healthRequested = args.Contains("--health", StringComparer.Ordinal);
        IHost? host = null;

        try
        {
            var builder = CreateHostBuilder(args, AppContext.BaseDirectory);
            host = builder.Build();
            var logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(Program));
            WarnIfLegacyYamlExists(logger, AppContext.BaseDirectory);
            await host.StartAsync();

            if (healthRequested)
            {
                var options = host.Services.GetRequiredService<IOptions<AppOptions>>().Value;
                await WriteStatusAsync(ResolveDataDirectory(options.DataDirectory), "ok", null, []);
            }

            await host.StopAsync();
            return 0;
        }
        catch (Exception exception) when (IsConfigurationException(exception))
        {
            var message = GetConfigurationMessage(exception);
            Console.Error.WriteLine($"{ConfigError.ErrorCode} {message}");

            if (healthRequested)
            {
                try
                {
                    await WriteStatusAsync(
                        ResolveDataDirectory("data"),
                        "error",
                        ConfigError.ErrorCode,
                        [message]);
                }
                catch (Exception statusException) when (statusException is IOException or UnauthorizedAccessException)
                {
                    Console.Error.WriteLine($"Unable to write the health status file: {statusException.Message}");
                }
            }

            return 1;
        }
        finally
        {
            host?.Dispose();
        }
    }

    public static HostApplicationBuilder CreateHostBuilder(string[] args, string baseDirectory)
    {
        var configArguments = GetConfigurationArguments(args);
        var fullBaseDirectory = Path.GetFullPath(baseDirectory);
        var builder = new HostApplicationBuilder(new HostApplicationBuilderSettings
        {
            ApplicationName = typeof(Program).Assembly.GetName().Name,
            Args = [],
            ContentRootPath = fullBaseDirectory,
            DisableDefaults = true
        });

        builder.Configuration.Sources.Clear();
        builder.Configuration.AddJsonFile(
            Path.Combine(fullBaseDirectory, "appsettings.json"),
            optional: true,
            reloadOnChange: false);
        builder.Configuration.AddEnvironmentVariables("C9_");
        builder.Configuration.AddCommandLine(configArguments);

        builder.Logging.ClearProviders();
        builder.Logging.AddConsole();

        builder.Services.AddSingleton<IValidateOptions<AppOptions>, AppOptionsValidator>();
        builder.Services
            .AddOptions<AppOptions>()
            .Bind(builder.Configuration)
            .ValidateOnStart();

        return builder;
    }

    private static string[] GetConfigurationArguments(string[] args)
    {
        var configurationArguments = new List<string>();

        for (var index = 0; index < args.Length; index++)
        {
            var argument = args[index];
            if (argument == "--health")
            {
                continue;
            }

            if (!argument.StartsWith("--", StringComparison.Ordinal))
            {
                throw new FormatException($"CommandLine: unexpected argument '{argument}'.");
            }

            var switchValue = argument[2..];
            var separator = switchValue.IndexOf('=');
            var name = separator >= 0 ? switchValue[..separator] : switchValue;
            if (!string.Equals(name, "DataDirectory", StringComparison.OrdinalIgnoreCase))
            {
                throw new FormatException($"CommandLine: unsupported switch '--{name}'.");
            }

            configurationArguments.Add(argument);
            if (separator >= 0)
            {
                continue;
            }

            if (index + 1 >= args.Length || args[index + 1].StartsWith("--", StringComparison.Ordinal))
            {
                throw new FormatException("DataDirectory: a value is required after '--DataDirectory'.");
            }

            configurationArguments.Add(args[++index]);
        }

        return configurationArguments.ToArray();
    }

    private static bool IsConfigurationException(Exception exception)
    {
        return exception is OptionsValidationException or FormatException or JsonException or InvalidDataException or ArgumentException;
    }

    private static string GetConfigurationMessage(Exception exception)
    {
        return exception is OptionsValidationException validationException
            ? string.Join("; ", validationException.Failures)
            : exception.Message;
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
                logger.LogWarning("Legacy configuration file {ConfigPath} is ignored.", path);
            }
        }
    }

    private static string ResolveDataDirectory(string dataDirectory)
    {
        return Path.GetFullPath(
            Path.IsPathRooted(dataDirectory)
                ? dataDirectory
                : Path.Combine(AppContext.BaseDirectory, dataDirectory));
    }

    private static async Task WriteStatusAsync(string dataDirectory, string status, string? code, string[] errors)
    {
        Directory.CreateDirectory(dataDirectory);
        var document = new HealthStatus(status, code, errors, DateTimeOffset.UtcNow);
        var json = JsonSerializer.Serialize(document);
        await File.WriteAllTextAsync(Path.Combine(dataDirectory, "status.json"), json);
    }

    private sealed record HealthStatus(
        [property: JsonPropertyName("status")] string Status,
        [property: JsonPropertyName("code")] string? Code,
        [property: JsonPropertyName("errors")] string[] Errors,
        [property: JsonPropertyName("generated_at")] DateTimeOffset GeneratedAt);
}